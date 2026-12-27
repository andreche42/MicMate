using System.Buffers.Binary;
using System.Runtime.Versioning;
using MicMate.App;
using MicMate.Core;
using NAudio.CoreAudioApi;
using Xunit;

namespace MicMate.Tests;

/// <summary>
/// Plays a tone into the real virtual microphone and records it the way Discord would.
/// Runs only on a Windows with VB-CABLE, when MICMATE_VBCABLE is set.
/// </summary>
[SupportedOSPlatform("windows")]
public class VirtualMicTests
{
    [Fact]
    public async Task OtherProgramsHearThePhone()
    {
        if (Environment.GetEnvironmentVariable("MICMATE_VBCABLE") is null) return;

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

        var packet = new byte[960];
        var phase = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (var block = 0; block < 400; block++)
        {
            for (var i = 0; i < 480; i++, phase++)
                BinaryPrimitives.WriteInt16LittleEndian(packet.AsSpan(i * 2),
                    (short)(16000 * Math.Sin(2 * Math.PI * 440 * phase / 48000)));
            buffer.Write(packet);
            var wait = (block + 1) * 10 - clock.ElapsedMilliseconds;
            if (wait > 0) await Task.Delay((int)wait);
        }
        capture.StopRecording();
        Assert.False(sink.HasFailed);

        var second = heard.TakeLast(format.SampleRate * 2).Take(format.SampleRate).ToArray();
        var crossings = second.Zip(second.Skip(1)).Count(p => p.First < 0 && p.Second >= 0);
        Assert.InRange(crossings, 430, 450);
        Assert.InRange(second.Max(), 0.3f, 0.7f);
    }
}
