package io.github.andreche42.micmate

import android.Manifest
import android.annotation.SuppressLint
import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import android.os.Bundle
import android.os.PowerManager
import android.provider.Settings
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts.RequestMultiplePermissions
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.core.content.edit
import androidx.core.net.toUri
import androidx.lifecycle.compose.collectAsStateWithLifecycle

/** What the owner has allowed or turned on outside the app. */
data class PhoneSetup(
    val micAllowed: Boolean = false,
    val batteryExempt: Boolean = false,
    val developer: Boolean = false,
    val usbDebugging: Boolean = false,
)

class MainActivity : ComponentActivity() {
    private var setup by mutableStateOf(PhoneSetup())
    private var askedBefore = false

    private val askPermissions = registerForActivityResult(RequestMultiplePermissions()) {
        refresh()
        if (setup.micAllowed) MicService.start(this)
    }

    override fun attachBaseContext(newBase: Context) = super.attachBaseContext(Language.wrap(newBase))

    override fun onCreate(savedInstanceState: Bundle?) {
        enableEdgeToEdge()
        super.onCreate(savedInstanceState)
        MicSettings.load(this)
        refresh()
        val preferences = getSharedPreferences("settings", MODE_PRIVATE)
        val welcomed = preferences.getBoolean(KEY_WELCOMED, false)
        // Opening the app is all it takes, whether the owner does it or the PC through the cable.
        // The first time, the welcome pages explain the permission before asking for it.
        if (savedInstanceState == null && (welcomed || setup.micAllowed)) start()

        setContent {
            var welcome by rememberSaveable { mutableStateOf(!welcomed) }
            var settings by rememberSaveable { mutableStateOf(false) }
            var news by rememberSaveable { mutableStateOf(welcomed && News.isUnread(this)) }
            val language by Language.observe(this).collectAsStateWithLifecycle()
            MicMateTheme {
                when {
                    welcome -> WelcomeScreen(
                        setup = setup,
                        language = language,
                        onLanguage = ::changeLanguage,
                        onAllowMic = ::start,
                        onFixBattery = ::askToIgnoreBattery,
                        onOpenAbout = { open(Settings.ACTION_DEVICE_INFO_SETTINGS) },
                        onOpenDeveloper = { open(Settings.ACTION_APPLICATION_DEVELOPMENT_SETTINGS) },
                        onDone = {
                            preferences.edit { putBoolean(KEY_WELCOMED, true) }
                            News.markRead(this) // all of it is new to a new user
                            welcome = false
                        },
                    )
                    settings -> {
                        BackHandler { settings = false }
                        SettingsScreen(
                            batteryExempt = setup.batteryExempt,
                            language = language,
                            onLanguage = ::changeLanguage,
                            onFixBattery = ::askToIgnoreBattery,
                            onBack = { settings = false },
                        )
                    }
                    else -> HomeScreen(
                        setup = setup,
                        onStart = ::start,
                        onStop = { MicService.stop(this) },
                        onSettings = { settings = true },
                        onUpdate = { open(Intent.ACTION_VIEW, Updater.DOWNLOAD) },
                    )
                }
                if (news) {
                    NewsDialog(language ?: "en") {
                        News.markRead(this)
                        news = false
                    }
                }
            }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        if (intent.getBooleanExtra(EXTRA_START, false) && setup.micAllowed) start()
    }

    override fun onResume() {
        super.onResume()
        refresh()
        Updater.check(this)
    }

    private fun refresh() {
        fun isOn(setting: String) = Settings.Global.getInt(contentResolver, setting, 0) == 1
        setup = PhoneSetup(
            micAllowed = checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED,
            batteryExempt = getSystemService(PowerManager::class.java).isIgnoringBatteryOptimizations(packageName),
            developer = isOn(Settings.Global.DEVELOPMENT_SETTINGS_ENABLED),
            usbDebugging = isOn(Settings.Global.ADB_ENABLED),
        )
    }

    private fun changeLanguage(language: String) {
        Language.choose(this, language)
        recreate()
    }

    private fun start() {
        if (setup.micAllowed) {
            MicService.start(this)
            return
        }
        // After two refusals Android stops asking, and only its settings page can help.
        if (askedBefore && !shouldShowRequestPermissionRationale(Manifest.permission.RECORD_AUDIO)) {
            open(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, "package:$packageName")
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

    @SuppressLint("BatteryLife") // working with the screen off is the point of the app
    private fun askToIgnoreBattery() =
        open(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, "package:$packageName")

    private fun open(action: String, data: String? = null) {
        try {
            startActivity(Intent(action, data?.toUri()))
        } catch (_: ActivityNotFoundException) {
            // Some makers leave these pages out. The main settings always exist.
            startActivity(Intent(Settings.ACTION_SETTINGS))
        }
    }

    companion object {
        const val EXTRA_START = "start"
        private const val KEY_WELCOMED = "welcomed"
    }
}
