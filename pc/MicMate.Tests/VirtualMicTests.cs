using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.Versioning;
using MicMate.App;
using MicMate.Core;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Xunit;
using Xunit.Abstractions;

namespace MicMate.Tests;

/// <summary>
/// Plays a tone into the real virtual microphone and records it the way Discord would.
/// Runs only on a Windows with VB-CABLE, when MICMATE_VBCABLE is set.
/// </summary>
[SupportedOSPlatform("windows")]
public class VirtualMicTests(ITestOutputHelper log)
{
    private static bool HasCable => Environment.GetEnvironmentVariable("MICMATE_VBCABLE") is not null;

    [Fact]
    public async Task OtherProgramsHearThePhoneOnlyAsAMicrophone()
    {
        if (!HasCable) return;

        var settings = new Settings(Path.Combine(Path.GetTempPath(), $"micmate-{Guid.NewGuid():N}.json"));
        using var sink = WindowsOutput.Open(settings).Single();
        var buffer = new AudioBuffer(48000, sink.SampleRate);
        sink.Start(buffer);

        using var devices = new MMDeviceEnumerator();
        var cable = devices.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)
            .Single(d => d.FriendlyName.StartsWith("CABLE Output"));
        using var capture = new WasapiCapture(cable);
        var format = capture.WaveFormat;
        Assert.Equal(32, format.BitsPerSample);
        var heard = new List<float>();
        capture.DataAvailable += (_, e) =>
        {
            for (var i = 0; i + format.BlockAlign <= e.BytesRecorded; i += format.BlockAlign)
                heard.Add(BitConverter.ToSingle(e.Buffer, i));
        };
        capture.StartRecording();
        using var other = StartOtherProgram();
        using var stream = await StreamCapture.StartAsync(other.Id);

        await PlayToneAsync(buffer);
        capture.StopRecording();
        other.Kill();
        Assert.False(sink.HasFailed);

        var second = heard.TakeLast(format.SampleRate * 2).Take(format.SampleRate).ToArray();
        var pairs = second.Zip(second.Skip(1)).ToArray();
        var crossings = pairs.Count(p => p.First < 0 && p.Second >= 0);
        var steepest = pairs.Max(p => Math.Abs(p.First - p.Second));
        log.WriteLine($"Microphone: {crossings} Hz, peak {second.Max()}, steepest step {steepest}. Stream: peak {stream.Peak}.");
        Assert.InRange(crossings, 430, 450);
        Assert.InRange(second.Max(), 0.3f, 0.7f);

        // The voice must not also be in the sound of a shared screen, where muting can't stop it.
        Assert.InRange(stream.Peak, 0f, 0.001f);
    }

    /// <summary>Without this, the silence checked above could just mean that the recording is broken.</summary>
    [Fact]
    public async Task ASharedScreenCarriesWhatOtherProgramsPlay()
    {
        if (!HasCable) return;

        using var player = new WasapiOut(VirtualMic.FindInput()!, AudioClientShareMode.Shared, useEventSync: true, latency: 30);
        var source = new BufferedWaveProvider(new WaveFormat(48000, 16, 1)) { DiscardOnBufferOverflow = true };
        player.Init(source);
        player.Play();
        using var other = StartOtherProgram();
        using var stream = await StreamCapture.StartAsync(other.Id);

        for (var block = 0; block < 100; block++)
        {
            source.AddSamples(Tone(block), 0, 960);
            await Task.Delay(10);
        }
        other.Kill();
        log.WriteLine($"Stream: peak {stream.Peak}.");
        Assert.InRange(stream.Peak, 0.3f, 0.7f);
    }

    /// <summary>Stands in for Discord, whose own sound is left out of what it shares.</summary>
    private static Process StartOtherProgram() =>
        Process.Start(new ProcessStartInfo("ping", "-n 60 127.0.0.1") { CreateNoWindow = true, RedirectStandardOutput = true })!;

    /// <summary>Sends four seconds of tone at the pace of a phone.</summary>
    private static async Task PlayToneAsync(AudioBuffer buffer)
    {
        var clock = Stopwatch.StartNew();
        for (var block = 0; block < 400; block++)
        {
            buffer.Write(Tone(block));
            var wait = (block + 1) * 10 - clock.ElapsedMilliseconds;
            if (wait > 0) await Task.Delay((int)wait);
        }
    }

    /// <summary>10 ms of a 440 Hz tone at 48 kHz.</summary>
    private static byte[] Tone(int block)
    {
        var packet = new byte[960];
        for (var i = 0; i < 480; i++)
            BinaryPrimitives.WriteInt16LittleEndian(packet.AsSpan(i * 2),
                (short)(16000 * Math.Sin(2 * Math.PI * 440 * (block * 480 + i) / 48000)));
        return packet;
    }
}
