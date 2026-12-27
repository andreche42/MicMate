using System.Buffers.Binary;
using MicMate.Core;
using Xunit;

namespace MicMate.Tests;

public class AudioBufferTests
{
    private const int Rate = 48000;

    private static byte[] Tone(int samples, double frequency = 440, int offset = 0, int rate = Rate)
    {
        var bytes = new byte[samples * 2];
        for (var i = 0; i < samples; i++)
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(i * 2),
                (short)(16000 * Math.Sin(2 * Math.PI * frequency * (i + offset) / rate)));
        return bytes;
    }

    [Fact]
    public void StaysSilentUntilEnoughIsQueued()
    {
        var buffer = new AudioBuffer(Rate, Rate);
        var output = new float[480];
        buffer.Write(Tone(480));
        buffer.Read(output);
        Assert.All(output, s => Assert.Equal(0, s));
        Assert.Equal(480, buffer.BufferedSamples);
    }

    [Fact]
    public void SkipsOldAudioAfterABurst()
    {
        var buffer = new AudioBuffer(Rate, Rate);
        buffer.Write(Tone(Rate / 2));
        Assert.True(buffer.BufferedSamples <= Rate * AudioBuffer.MaxMs / 1000);
    }

    [Theory]
    [InlineData(1.0005)] // phone clock 500 ppm fast, far worse than real hardware
    [InlineData(0.9995)]
    public void DelayStaysBoundedWhenClocksDisagree(double phoneSpeed)
    {
        var buffer = new AudioBuffer(Rate, Rate);
        var output = new float[480];
        double owed = Rate * AudioBuffer.TargetMs / 1000;
        var sent = 0;
        var silentBlocks = 0;
        for (var block = 0; block < 100 * 60 * 10; block++) // ten minutes
        {
            owed += 480 * phoneSpeed;
            var n = (int)owed;
            owed -= n;
            buffer.Write(Tone(n, offset: sent));
            sent += n;
            buffer.Read(output);
            if (output.All(s => s == 0)) silentBlocks++;
        }
        Assert.Equal(0, silentBlocks);
        Assert.InRange(buffer.BufferedSamples, Rate * 20 / 1000, Rate * 100 / 1000);
    }

    [Theory]
    [InlineData(48000, 44100)]
    [InlineData(16000, 48000)]
    public void KeepsThePitchAcrossSampleRates(int inputRate, int outputRate)
    {
        var buffer = new AudioBuffer(inputRate, outputRate);
        var heard = new List<float>();
        var output = new float[outputRate / 100];
        for (var block = 0; block < 200; block++)
        {
            buffer.Write(Tone(inputRate / 100, 440, block * inputRate / 100, inputRate));
            buffer.Read(output);
            heard.AddRange(output);
        }
        var second = heard.TakeLast(outputRate).ToArray();
        var crossings = second.Zip(second.Skip(1)).Count(p => p.First < 0 && p.Second >= 0);
        Assert.InRange(crossings, 437, 443);
    }

    [Fact]
    public void GainNeverExceedsFullScale()
    {
        var buffer = new AudioBuffer(Rate, Rate) { Gain = 4 };
        var output = new float[1000];
        buffer.Write(Tone(4800));
        buffer.Read(output);
        Assert.InRange(output.Max(), 0.99f, 1f);
    }
}
