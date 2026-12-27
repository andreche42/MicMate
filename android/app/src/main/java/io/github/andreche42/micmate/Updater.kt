package io.github.andreche42.micmate

import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.pm.PackageInstaller
import android.os.Build
import android.util.Log
import androidx.core.content.IntentCompat
import androidx.core.content.edit
import java.io.File
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.security.MessageDigest
import kotlin.concurrent.thread
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import org.json.JSONException
import org.json.JSONObject

data class Update(val version: String, val apk: File, val failed: Boolean = false)

/**
 * Looks for a newer MicMate on GitHub, downloads it and hands it to Android to install. This is
 * all the app uses the internet for. Android itself refuses an APK signed with another key.
 */
object Updater {
    private const val TAG = "MicMateUpdate"
    private const val LATEST = "https://api.github.com/repos/andreche42/MicMate/releases/latest"
    private const val APK = "MicMate.apk"
    private const val KEY_AUTOMATIC = "auto_update"
    private const val PAUSE_MS = 6 * 60 * 60 * 1000L

    private val mutableReady = MutableStateFlow<Update?>(null)

    /** A version that has been downloaded and checked. */
    val ready = mutableReady.asStateFlow()

    private var checkedAt = 0L
    private var checking = false

    fun isAutomatic(context: Context): Boolean = preferences(context).getBoolean(KEY_AUTOMATIC, true)

    fun setAutomatic(context: Context, on: Boolean) {
        preferences(context).edit { putBoolean(KEY_AUTOMATIC, on) }
        if (on) check(context)
    }

    /** Called whenever the app comes on screen; looks at GitHub at most every few hours. */
    @Synchronized
    fun check(context: Context) {
        val now = System.currentTimeMillis()
        if (!isAutomatic(context) || checking || ready.value != null || now - checkedAt < PAUSE_MS) return
        checking = true
        val app = context.applicationContext
        thread(name = "micmate-update") {
            try {
                mutableReady.value = fetch(app)
                checkedAt = now
            } catch (e: IOException) {
                Log.i(TAG, "No update check now: ${e.message}") // offline; tried again next time
            } catch (e: JSONException) {
                Log.w(TAG, "Unexpected answer from GitHub", e)
            } finally {
                checking = false
            }
        }
    }

    private fun fetch(context: Context): Update? {
        val folder = File(context.cacheDir, "update")
        val release = open(LATEST) { JSONObject(it.inputStream.bufferedReader().readText()) }
        val version = release.getString("tag_name").removePrefix("v")
        val current = context.packageManager.getPackageInfo(context.packageName, 0).versionName.orEmpty()
        if (!isNewer(version, current)) {
            folder.deleteRecursively()
            return null
        }

        val assets = release.getJSONArray("assets")
        val asset = (0 until assets.length()).map(assets::getJSONObject).find { it.getString("name") == APK }
        val digest = asset?.optString("digest").orEmpty()
        if (asset == null || !digest.startsWith("sha256:")) return null

        val apk = File(folder, "MicMate-$version.apk")
        if (!apk.exists() || sha256(apk) != digest.removePrefix("sha256:")) {
            folder.deleteRecursively()
            folder.mkdirs()
            open(asset.getString("browser_download_url")) { connection ->
                apk.outputStream().use { connection.inputStream.copyTo(it) }
            }
            if (sha256(apk) != digest.removePrefix("sha256:")) {
                apk.delete()
                throw IOException("The downloaded update is damaged")
            }
        }
        return Update(version, apk)
    }

    private fun <T> open(address: String, read: (HttpURLConnection) -> T): T {
        val connection = URL(address).openConnection() as HttpURLConnection
        try {
            connection.connectTimeout = 15_000
            connection.readTimeout = 30_000
            connection.setRequestProperty("User-Agent", "MicMate")
            if (connection.responseCode != 200) throw IOException("GitHub answered ${connection.responseCode}")
            return read(connection)
        } finally {
            connection.disconnect()
        }
    }

    private fun sha256(file: File): String {
        val digest = MessageDigest.getInstance("SHA-256")
        file.inputStream().use { input ->
            val buffer = ByteArray(64 * 1024)
            while (true) {
                val read = input.read(buffer)
                if (read < 0) break
                digest.update(buffer, 0, read)
            }
        }
        return digest.digest().joinToString("") { "%02x".format(it) }
    }

    fun isNewer(version: String, current: String): Boolean {
        val new = version.split('.').map { it.toIntOrNull() ?: return false }
        val old = current.split('.').map { it.toIntOrNull() ?: 0 }
        for (i in 0 until maxOf(new.size, old.size)) {
            val difference = new.getOrElse(i) { 0 } - old.getOrElse(i) { 0 }
            if (difference != 0) return difference > 0
        }
        return false
    }

    /** Android asks the owner to confirm the first time, and closes the app while it replaces it. */
    fun install(context: Context) {
        val update = ready.value ?: return
        mutableReady.value = update.copy(failed = false)
        val app = context.applicationContext
        thread(name = "micmate-install") {
            try {
                val installer = app.packageManager.packageInstaller
                val params = PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL)
                params.setAppPackageName(app.packageName)
                if (Build.VERSION.SDK_INT >= 31) {
                    params.setRequireUserAction(PackageInstaller.SessionParams.USER_ACTION_NOT_REQUIRED)
                }
                installer.openSession(installer.createSession(params)).use { session ->
                    session.openWrite(APK, 0, update.apk.length()).use { out ->
                        update.apk.inputStream().use { it.copyTo(out) }
                        session.fsync(out)
                    }
                    val result = PendingIntent.getBroadcast(
                        app, 0, Intent(app, UpdateReceiver::class.java),
                        // Android writes the outcome into this intent, so it cannot be immutable.
                        PendingIntent.FLAG_UPDATE_CURRENT or
                            if (Build.VERSION.SDK_INT >= 31) PendingIntent.FLAG_MUTABLE else 0,
                    )
                    session.commit(result.intentSender)
                }
            } catch (e: IOException) {
                Log.w(TAG, "Cannot install the update", e)
                failed()
            }
        }
    }

    fun failed() {
        mutableReady.value = mutableReady.value?.copy(failed = true)
    }

    private fun preferences(context: Context) = context.getSharedPreferences("settings", Context.MODE_PRIVATE)
}

/** Hears from Android how the installation is going. */
class UpdateReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        when (intent.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE)) {
            PackageInstaller.STATUS_PENDING_USER_ACTION ->
                IntentCompat.getParcelableExtra(intent, Intent.EXTRA_INTENT, Intent::class.java)
                    ?.let { context.startActivity(it.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
            PackageInstaller.STATUS_SUCCESS, PackageInstaller.STATUS_FAILURE_ABORTED -> Unit
            else -> {
                Log.w("MicMateUpdate", "Refused: ${intent.getStringExtra(PackageInstaller.EXTRA_STATUS_MESSAGE)}")
                Updater.failed()
            }
        }
    }
}
