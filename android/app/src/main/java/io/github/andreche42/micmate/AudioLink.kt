package io.github.andreche42.micmate

import android.Manifest
import android.media.AudioFormat
import android.media.AudioRecord
import android.media.MediaRecorder
import android.os.Process
import androidx.annotation.RequiresPermission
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
        val packet = ByteArray(3 + FRAME_BYTES)
        var sentMuted = false
        while (true) {
            val read = recorder.read(packet, 3, FRAME_BYTES)
            if (read <= 0) throw MicUnavailable()

            val muted = MicState.muted.value
            // While muted, silence keeps flowing: that is how the PC knows the phone is there.
            if (muted) packet.fill(0, 3, 3 + read)
            MicState.level = peak(packet, 3, read)

            if (muted != sentMuted) {
                out.write(byteArrayOf(TYPE_MUTED, 0, 1, if (muted) 1 else 0))
                sentMuted = muted
            }
            packet[0] = TYPE_AUDIO
            packet[1] = (read shr 8).toByte()
            packet[2] = read.toByte()
            out.write(packet, 0, 3 + read)
        }
    }

    private fun readCommands(input: InputStream) {
        try {
            while (true) {
                when (input.read()) {
                    -1 -> return
                    0 -> MicState.muted.value = false
                    1 -> MicState.muted.value = true
                }
            }
        } catch (_: IOException) {
            // The PC went away; the audio loop notices too and ends the connection.
        }
    }

    companion object {
        const val SAMPLE_RATE = 48_000
        const val FRAME_BYTES = SAMPLE_RATE / 100 * 2 // 10 ms
        val MAGIC = "MICMATE1".toByteArray()
        const val TYPE_AUDIO: Byte = 1
        const val TYPE_MUTED: Byte = 2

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
