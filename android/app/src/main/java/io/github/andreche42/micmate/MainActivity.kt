package io.github.andreche42.micmate

import android.Manifest
import android.annotation.SuppressLint
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import android.os.Bundle
import android.os.PowerManager
import android.provider.Settings
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts.RequestMultiplePermissions
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.core.net.toUri
import androidx.lifecycle.compose.collectAsStateWithLifecycle

class MainActivity : ComponentActivity() {
    private var micAllowed by mutableStateOf(false)
    private var batteryLimited by mutableStateOf(false)

    private val askPermissions = registerForActivityResult(RequestMultiplePermissions()) {
        refresh()
        if (micAllowed) MicService.start(this)
    }

    override fun attachBaseContext(newBase: Context) = super.attachBaseContext(Language.wrap(newBase))

    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge()
        super.onCreate(savedInstanceState)
        refresh()
        // Opening the app is all it takes, whether the owner does it or the PC through the cable.
        if (savedInstanceState == null) start()

        setContent {
            val link by MicState.link.collectAsStateWithLifecycle()
            val language by Language.observe(this).collectAsStateWithLifecycle()
            val muted by MicState.muted.collectAsStateWithLifecycle()
            MicMateTheme {
                MicMateScreen(
                    link = link,
                    muted = muted,
                    language = language,
                    micAllowed = micAllowed,
                    batteryLimited = batteryLimited,
                    onMicClick = { if (link == Link.Live) MicState.muted.value = !muted },
                    onStart = ::start,
                    onStop = { MicService.stop(this) },
                    onFixBattery = ::askToIgnoreBattery,
                    onLanguage = {
                        Language.choose(this, it)
                        recreate()
                    },
                )
            }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        if (intent.getBooleanExtra(EXTRA_START, false)) start()
    }

    override fun onResume() {
        super.onResume()
        refresh()
    }

    private fun refresh() {
        micAllowed = checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED
        batteryLimited = !getSystemService(PowerManager::class.java).isIgnoringBatteryOptimizations(packageName)
    }

    private fun start() {
        if (micAllowed) {
            MicService.start(this)
            return
        }
        // After two refusals Android stops asking, and only its settings page can help.
        if (askedBefore && !shouldShowRequestPermissionRationale(Manifest.permission.RECORD_AUDIO)) {
            startActivity(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, "package:$packageName".toUri()))
            return
        }
        askedBefore = true
        askPermissions.launch(
            if (Build.VERSION.SDK_INT >= 33) {
                arrayOf(Manifest.permission.RECORD_AUDIO, Manifest.permission.POST_NOTIFICATIONS)
            } else {
                arrayOf(Manifest.permission.RECORD_AUDIO)
            },
        )
    }

    private var askedBefore = false

    @SuppressLint("BatteryLife") // working with the screen off is the point of the app
    private fun askToIgnoreBattery() = startActivity(
        Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, "package:$packageName".toUri()),
    )

    companion object {
        const val EXTRA_START = "start"
    }
}
