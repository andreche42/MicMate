package io.github.andreche42.micmate

import android.Manifest
import android.annotation.SuppressLint
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.content.pm.ServiceInfo
import android.net.LocalServerSocket
import android.net.LocalSocket
import android.os.Build
import android.os.IBinder
import android.os.PowerManager
import android.os.Process
import android.system.ErrnoException
import android.system.Os
import android.system.OsConstants
import android.util.Log
import androidx.core.app.NotificationCompat
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat
import java.io.IOException
import kotlin.concurrent.thread
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.launch

/**
 * Keeps the microphone available to the PC, also with the screen off or another app in front.
 *
 * It stays up between connections. Android only lets an app start using the microphone while it
 * is on screen, so stopping here would mean unlocking the phone after every unplugged cable.
 */
class MicService : Service() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)
    private lateinit var wakeLock: PowerManager.WakeLock

    @Volatile
    private var server: LocalServerSocket? = null

    @Volatile
    private var client: LocalSocket? = null

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onCreate() {
        super.onCreate()
        MicSettings.load(this)
        val manager = getSystemService(NotificationManager::class.java)
        manager.createNotificationChannel(
            NotificationChannel(CHANNEL, Language.wrap(this).getString(R.string.channel_name), NotificationManager.IMPORTANCE_LOW),
        )
        wakeLock = getSystemService(PowerManager::class.java)
            .newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "MicMate:streaming")
        scope.launch {
            combine(MicState.link, MicState.muted, Language.observe(this@MicService)) { link, muted, _ ->
                notification(link, muted)
            }
                .collect { if (server != null) manager.notify(NOTIFICATION, it) }
        }
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            ACTION_STOP -> {
                stopSelf()
                return START_NOT_STICKY
            }
            ACTION_TOGGLE_MUTE -> {
                MicState.muted.value = !MicState.muted.value
                return START_NOT_STICKY
            }
        }

        try {
            ServiceCompat.startForeground(
                this, NOTIFICATION, notification(MicState.link.value, MicState.muted.value),
                if (Build.VERSION.SDK_INT >= 30) ServiceInfo.FOREGROUND_SERVICE_TYPE_MICROPHONE else 0,
            )
        } catch (e: RuntimeException) {
            // Android refuses when the app is no longer on screen or the permission was taken away.
            Log.w(TAG, "Cannot use the microphone now", e)
            stopSelf()
            return START_NOT_STICKY
        }
        if (server == null) {
            try {
                val opened = LocalServerSocket(SOCKET)
                server = opened
                MicState.link.value = Link.Waiting
                thread(name = "micmate-audio") { serve(opened) }
            } catch (e: IOException) {
                Log.e(TAG, "Cannot open the socket", e)
                stopSelf()
            }
        }
        return START_NOT_STICKY
    }

    private fun serve(server: LocalServerSocket) {
        while (this.server === server) {
            val socket = try {
                server.accept()
            } catch (_: IOException) {
                return
            }
            client = socket
            try {
                socket.use(::talk)
            } catch (e: AudioLink.MicUnavailable) {
                Log.w(TAG, "Microphone unavailable", e)
                if (this.server === server) MicState.link.value = Link.MicError
                continue
            } catch (e: IOException) {
                Log.i(TAG, "PC disconnected: ${e.message}")
            } finally {
                client = null
                if (wakeLock.isHeld) wakeLock.release()
            }
            if (this.server === server) MicState.link.value = Link.Waiting
        }
    }

    @SuppressLint("WakelockTimeout") // held only while the PC is listening, for as long as it does
    private fun talk(socket: LocalSocket) {
        // Any app on the phone can reach this socket, and must not get to listen in.
        // Only adb, which carries the USB cable, runs as one of these two users.
        val uid = socket.peerCredentials.uid
        if (uid != Process.SHELL_UID && uid != Process.ROOT_UID) return
        if (checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
            throw AudioLink.MicUnavailable()
        }
        wakeLock.acquire()
        AudioLink(deviceName(this), wallpaperColor(this)).run(socket.inputStream, socket.outputStream) {
            MicState.link.value = Link.Live
        }
    }

    override fun onDestroy() {
        val opened = server
        server = null
        try {
            // Closing alone does not wake a thread that is waiting in accept().
            opened?.let { Os.shutdown(it.fileDescriptor, OsConstants.SHUT_RDWR) }
            opened?.close()
            client?.shutdownOutput()
            client?.close()
        } catch (_: ErrnoException) {
        } catch (_: IOException) {
        }
        scope.cancel()
        MicState.link.value = Link.Off
        MicState.muted.value = false
        super.onDestroy()
    }

    private fun notification(link: Link, muted: Boolean): Notification {
        val texts = Language.wrap(this)
        val (title, text) = when {
            link == Link.MicError -> R.string.mic_error_title to R.string.mic_error_detail
            link != Link.Live -> R.string.waiting_title to R.string.waiting_detail
            muted -> R.string.muted_title to R.string.live_detail
            else -> R.string.live_title to R.string.live_detail
        }
        val open = PendingIntent.getActivity(
            this, 0, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE,
        )
        return NotificationCompat.Builder(this, CHANNEL)
            .setSmallIcon(if (muted) R.drawable.ic_mic_off else R.drawable.ic_mic)
            .setContentTitle(texts.getString(title))
            .setContentText(texts.getString(text))
            .setContentIntent(open)
            .setOngoing(true)
            .setSilent(true)
            .setVisibility(NotificationCompat.VISIBILITY_PUBLIC)
            .setForegroundServiceBehavior(NotificationCompat.FOREGROUND_SERVICE_IMMEDIATE)
            .addAction(0, texts.getString(if (muted) R.string.unmute else R.string.mute), action(ACTION_TOGGLE_MUTE))
            .addAction(0, texts.getString(R.string.stop), action(ACTION_STOP))
            .build()
    }

    private fun action(name: String): PendingIntent = PendingIntent.getService(
        this, 0, Intent(this, MicService::class.java).setAction(name), PendingIntent.FLAG_IMMUTABLE,
    )

    companion object {
        private const val TAG = "MicMate"
        private const val CHANNEL = "mic"
        private const val NOTIFICATION = 1
        private const val SOCKET = "micmate"
        private const val ACTION_STOP = "stop"
        private const val ACTION_TOGGLE_MUTE = "toggle_mute"

        fun start(context: Context) =
            ContextCompat.startForegroundService(context, Intent(context, MicService::class.java))

        fun stop(context: Context) {
            context.stopService(Intent(context, MicService::class.java))
        }
    }
}
