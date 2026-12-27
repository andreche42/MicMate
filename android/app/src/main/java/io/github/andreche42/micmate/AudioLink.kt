package io.github.andreche42.micmate

import android.Manifest
import android.media.AudioFormat
import android.media.AudioRecord
import android.media.MediaRecorder
import android.media.audiofx.AcousticEchoCanceler
import android.media.audiofx.AutomaticGainControl
import android.media.audiofx.NoiseSuppressor
import android.os.Process
import androidx.annotation.RequiresPermission
import java.io.DataInputStream
import java.io.DataOutputStream
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import kotlin.concurrent.thread
import kotlin.math.abs

/**
 * Sends the microphone over any pair of streams, in the format described in docs/protocol.md.
 * It knows nothing about USB, so a Wi-Fi connection can reuse it as it is.
 */
class AudioLink(private val deviceName: String, private val seedColor: Int) {

    class MicUnavailable : IOException("The microphone could not be opened")

    /** Runs until the PC goes away, which ends it with an [IOException]. */
    @RequiresPermission(Manifest.permission.RECORD_AUDIO)
    fun run(input: InputStream, output: OutputStream, onLive: () -> Unit) {
        Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_AUDIO)
        val recorder = openRecorder()
        try {
            recorder.startRecording()
            if (recorder.recordingState != AudioRecord.RECORDSTATE_RECORDING) throw MicUnavailable()

            val out = DataOutputStream(output)
            val name = deviceName.toByteArray()
            out.write(MAGIC)
            out.writeInt(SAMPLE_RATE)
            out.writeInt(seedColor)
            out.writeShort(name.size)
            out.write(name)
            out.flush()
            onLive()
            thread(name = "micmate-commands", isDaemon = true) { readCommands(input) }
            stream(recorder, out)
        } finally {
            recorder.release()
            MicState.level = 0f
        }
    }

    @RequiresPermission(Manifest.permission.RECORD_AUDIO)
    private fun openRecorder(): AudioRecord {
        val minimum = AudioRecord.getMinBufferSize(
            SAMPLE_RATE, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT,
        )
        // Room for 80 ms, so a busy phone doesn't lose audio. It is read every 10 ms regardless.
        val recorder = AudioRecord(
            MediaRecorder.AudioSource.MIC, SAMPLE_RATE, AudioFormat.CHANNEL_IN_MONO,
            AudioFormat.ENCODING_PCM_16BIT, maxOf(minimum, FRAME_BYTES * 8),
        )
        if (recorder.state != AudioRecord.STATE_INITIALIZED) {
            recorder.release()
            throw MicUnavailable()
        }
        return recorder
    }

    private fun stream(recorder: AudioRecord, out: DataOutputStream) {
        val effects = Effects(recorder.audioSessionId)
        try {
            val packet = ByteArray(3 + FRAME_BYTES)
            var sentMuted = false
            var options: MicOptions? = null
            var mics: List<Mic>? = null
            while (true) {
                val read = recorder.read(packet, 3, FRAME_BYTES)
                if (read <= 0) throw MicUnavailable()

                val newOptions = MicSettings.options.value
                val newMics = MicSettings.mics.value
                if (newOptions !== options || newMics !== mics) {
                    val mic = MicSettings.selected(newOptions, newMics)
                    if (recorder.preferredDevice?.id != mic.device?.id) recorder.preferredDevice = mic.device
                    effects.apply(newOptions)
                    out.writePacket(TYPE_SETTINGS, MicSettings.toJson(newOptions, newMics))
                    options = newOptions
                    mics = newMics
                }

                val muted = MicState.muted.value
                // While muted, silence keeps flowing: that is how the PC knows the phone is there.
                if (muted) packet.fill(0, 3, 3 + read) else amplify(packet, 3, read, newOptions.volume)
                MicState.level = peak(packet, 3, read)

                if (muted != sentMuted) {
                    out.writePacket(TYPE_MUTED, byteArrayOf(if (muted) 1 else 0))
                    sentMuted = muted
                }
                packet[0] = TYPE_AUDIO
                packet[1] = (read shr 8).toByte()
                packet[2] = read.toByte()
                out.write(packet, 0, 3 + read)
            }
        } finally {
            effects.release()
        }
    }

    private fun DataOutputStream.writePacket(type: Byte, content: ByteArray) {
        // One write, so a small packet is never split in two on its way through the cable.
        write(byteArrayOf(type, (content.size shr 8).toByte(), content.size.toByte()) + content)
    }

    private fun readCommands(input: InputStream) {
        val commands = DataInputStream(input)
        try {
            while (true) {
                val command = commands.readByte().toInt()
                val value = commands.readInt()
                when (command) {
                    1 -> MicState.muted.value = value == 1
                    2 -> MicSettings.mics.value.find { it.id == value }?.let { mic ->
                        MicSettings.change { it.copy(mic = mic.key) }
                    }
                    3 -> MicSettings.change { it.copy(reduceNoise = value == 1) }
                    4 -> MicSettings.change { it.copy(autoVolume = value == 1) }
                    5 -> MicSettings.change { it.copy(cancelEcho = value == 1) }
                    6 -> MicSettings.change { it.copy(volume = value) }
                }
            }
        } catch (_: IOException) {
            // The PC went away; the audio loop notices too and ends the connection.
        }
    }

    /** The phone's own voice processing, where it has any. */
    private class Effects(session: Int) {
        private val noise = if (NoiseSuppressor.isAvailable()) NoiseSuppressor.create(session) else null
        private val echo = if (AcousticEchoCanceler.isAvailable()) AcousticEchoCanceler.create(session) else null
        private val volume = if (AutomaticGainControl.isAvailable()) AutomaticGainControl.create(session) else null

        fun apply(options: MicOptions) {
            noise?.enabled = options.reduceNoise
            echo?.enabled = options.cancelEcho
            volume?.enabled = options.autoVolume
        }

        fun release() = listOfNotNull(noise, echo, volume).forEach { it.release() }
    }

    companion object {
        const val SAMPLE_RATE = 48_000
        const val FRAME_BYTES = SAMPLE_RATE / 100 * 2 // 10 ms
        val MAGIC = "MICMATE1".toByteArray()
        const val TYPE_AUDIO: Byte = 1
        const val TYPE_MUTED: Byte = 2
        const val TYPE_SETTINGS: Byte = 3

        fun amplify(bytes: ByteArray, offset: Int, length: Int, percent: Int) {
            if (percent == 100) return
            for (i in offset until offset + length - 1 step 2) {
                val sample = (bytes[i + 1].toInt() shl 8) or (bytes[i].toInt() and 0xFF)
                val louder = (sample * percent / 100).coerceIn(-32768, 32767)
                bytes[i] = louder.toByte()
                bytes[i + 1] = (louder shr 8).toByte()
            }
        }

        fun peak(bytes: ByteArray, offset: Int, length: Int): Float {
            var peak = 0
            for (i in offset until offset + length - 1 step 2) {
                val sample = (bytes[i + 1].toInt() shl 8) or (bytes[i].toInt() and 0xFF)
                peak = maxOf(peak, abs(sample))
            }
            return peak / 32768f
        }
    }
}
