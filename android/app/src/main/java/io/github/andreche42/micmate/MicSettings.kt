package io.github.andreche42.micmate

import android.content.Context
import android.media.AudioDeviceCallback
import android.media.AudioDeviceInfo
import android.media.AudioManager
import android.media.audiofx.AcousticEchoCanceler
import android.media.audiofx.AutomaticGainControl
import android.media.audiofx.NoiseSuppressor
import androidx.core.content.edit
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import org.json.JSONArray
import org.json.JSONObject

/** @param mic the [Mic.key] to use; [Mic.AUTO] leaves the choice to Android. */
data class MicOptions(
    val mic: String = Mic.AUTO,
    val volume: Int = 100,
    val reduceNoise: Boolean = false,
    val cancelEcho: Boolean = false,
    val autoVolume: Boolean = false,
)

data class Mic(val id: Int, val kind: String, val name: String, val key: String, val device: AudioDeviceInfo?) {
    companion object {
        const val AUTO = "auto"
        val automatic = Mic(0, AUTO, "", AUTO, null)
    }
}

/** How the microphone is used. The phone keeps it, whichever side it was changed from. */
object MicSettings {
    const val MAX_VOLUME = 300

    private val mutableOptions = MutableStateFlow(MicOptions())
    val options = mutableOptions.asStateFlow()

    private val mutableMics = MutableStateFlow(listOf(Mic.automatic))
    val mics: StateFlow<List<Mic>> = mutableMics.asStateFlow()

    private var loaded = false

    /** Reads the saved choices and starts following the microphones as they come and go. */
    fun load(context: Context) {
        if (loaded) return
        loaded = true
        val saved = context.applicationContext.getSharedPreferences("settings", Context.MODE_PRIVATE)
        mutableOptions.value = MicOptions(
            mic = saved.getString("mic", null) ?: Mic.AUTO,
            volume = saved.getInt("volume", 100),
            reduceNoise = saved.getBoolean("reduce_noise", false),
            cancelEcho = saved.getBoolean("cancel_echo", false),
            autoVolume = saved.getBoolean("auto_volume", false),
        )
        save = { options ->
            saved.edit {
                putString("mic", options.mic)
                putInt("volume", options.volume)
                putBoolean("reduce_noise", options.reduceNoise)
                putBoolean("cancel_echo", options.cancelEcho)
                putBoolean("auto_volume", options.autoVolume)
            }
        }
        val audio = context.applicationContext.getSystemService(AudioManager::class.java)
        audio.registerAudioDeviceCallback(
            object : AudioDeviceCallback() {
                override fun onAudioDevicesAdded(added: Array<AudioDeviceInfo>) = list(audio)
                override fun onAudioDevicesRemoved(removed: Array<AudioDeviceInfo>) = list(audio)
            },
            null,
        )
        list(audio)
    }

    private var save: (MicOptions) -> Unit = {}

    fun change(transform: (MicOptions) -> MicOptions) {
        mutableOptions.update { old -> transform(old).let { it.copy(volume = it.volume.coerceIn(0, MAX_VOLUME)) } }
        save(mutableOptions.value)
    }

    /** The microphone in use: an unplugged one is remembered, but gives way to the automatic one. */
    fun selected(options: MicOptions, mics: List<Mic>): Mic = mics.find { it.key == options.mic } ?: Mic.automatic

    private fun list(audio: AudioManager) {
        val found = audio.getDevices(AudioManager.GET_DEVICES_INPUTS).mapNotNull { device ->
            val address = if (android.os.Build.VERSION.SDK_INT >= 28) device.address else ""
            val kind = when (device.type) {
                AudioDeviceInfo.TYPE_BUILTIN_MIC -> if (address == "bottom" || address == "back") address else "builtin"
                AudioDeviceInfo.TYPE_WIRED_HEADSET -> "wired"
                AudioDeviceInfo.TYPE_USB_DEVICE, AudioDeviceInfo.TYPE_USB_HEADSET -> "usb"
                else -> return@mapNotNull null
            }
            val name = if (kind == "usb") device.productName.toString() else ""
            Mic(device.id, kind, name, "$kind:$address", device)
        }
        mutableMics.value = listOf(Mic.automatic) + found.distinctBy { it.key }
    }

    /** What the PC shows in its own settings; see docs/protocol.md. */
    fun toJson(options: MicOptions, mics: List<Mic>): ByteArray = JSONObject()
        .put("mics", JSONArray(mics.map { JSONObject().put("id", it.id).put("kind", it.kind).put("name", it.name) }))
        .put("mic", selected(options, mics).id)
        .put("volume", options.volume)
        .put("reduceNoise", if (NoiseSuppressor.isAvailable()) options.reduceNoise else JSONObject.NULL)
        .put("cancelEcho", if (AcousticEchoCanceler.isAvailable()) options.cancelEcho else JSONObject.NULL)
        .put("autoVolume", if (AutomaticGainControl.isAvailable()) options.autoVolume else JSONObject.NULL)
        .toString().toByteArray()
}
