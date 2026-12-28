package io.github.andreche42.micmate

import android.content.Context
import android.util.Log
import androidx.core.content.edit
import java.io.File
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import kotlin.concurrent.thread
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import org.json.JSONException
import org.json.JSONObject

/**
 * Looks for a newer MicMate on GitHub and says so. This is all the app uses the internet for.
 *
 * It doesn't install anything: the PC app does that through the cable, or the owner with the browser.
 * Google Play Protect blocked 0.1.2, which could install its own updates, as harmful.
 */
object Updater {
    /** Where the browser gets the newest app. */
    const val DOWNLOAD = "https://github.com/andreche42/MicMate/releases/latest/download/MicMate.apk"

    private const val TAG = "MicMateUpdate"
    private const val LATEST = "https://api.github.com/repos/andreche42/MicMate/releases/latest"
    private const val KEY_AUTOMATIC = "auto_update"
    private const val PAUSE_MS = 6 * 60 * 60 * 1000L

    private val mutableAvailable = MutableStateFlow<String?>(null)

    /** The newer version there is, if any. */
    val available = mutableAvailable.asStateFlow()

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
        if (!isAutomatic(context) || checking || available.value != null || now - checkedAt < PAUSE_MS) return
        checking = true
        val app = context.applicationContext
        thread(name = "micmate-update") {
            try {
                mutableAvailable.value = fetch(app)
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

    private fun fetch(context: Context): String? {
        File(context.cacheDir, "update").deleteRecursively() // left by 0.1.1 and 0.1.2, which downloaded here
        val connection = URL(LATEST).openConnection() as HttpURLConnection
        try {
            connection.connectTimeout = 15_000
            connection.readTimeout = 30_000
            connection.setRequestProperty("User-Agent", "MicMate")
            if (connection.responseCode != 200) throw IOException("GitHub answered ${connection.responseCode}")
            val release = JSONObject(connection.inputStream.bufferedReader().readText())
            val version = release.getString("tag_name").removePrefix("v")
            return version.takeIf { isNewer(it, News.version(context)) }
        } finally {
            connection.disconnect()
        }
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

    private fun preferences(context: Context) = context.getSharedPreferences("settings", Context.MODE_PRIVATE)
}
