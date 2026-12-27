using System.Buffers.Binary;

namespace MicMate.Core;

/// <summary>
/// Sits between the phone, which delivers samples in bursts at its own clock, and the sound
/// card, which asks for them at a slightly different one. It keeps about
/// <see cref="TargetMs"/> of audio queued and changes the playback speed by at most 0.5% to
/// stay there, so a long call neither runs dry nor builds up delay.
/// </summary>
public sealed class AudioBuffer
{
    public const int TargetMs = 50;
    public const int MaxMs = 200;
    private const double MaxSpeedChange = 0.005;

    private readonly Lock _lock = new();
    private readonly int _outputRate;
    private readonly float[] _ring;
    private readonly int _target;
    private readonly int _max;
    private readonly double _baseStep;
    private int _start;
    private int _count;
    private double _fraction;
    private double _averageFill;
    private bool _playing;

    public AudioBuffer(int inputRate, int outputRate)
    {
        _outputRate = outputRate;
        _ring = new float[inputRate];
        _target = inputRate * TargetMs / 1000;
        _max = inputRate * MaxMs / 1000;
        _baseStep = (double)inputRate / outputRate;
    }

    /// <summary>Volume applied on output; 1 leaves the signal as it is.</summary>
    public float Gain { get; set; } = 1;

    public int BufferedSamples
    {
        get { lock (_lock) return _count; }
    }

    public void Write(ReadOnlySpan<byte> pcm16)
    {
        lock (_lock)
        {
            for (var i = 0; i + 1 < pcm16.Length; i += 2)
            {
                if (_count == _ring.Length) Drop(1);
                _ring[(_start + _count) % _ring.Length] =
                    BinaryPrimitives.ReadInt16LittleEndian(pcm16[i..]) / 32768f;
                _count++;
            }

            // After a hiccup on the cable, old audio arrives all at once: skip it.
            if (_count > _max)
            {
                Drop(_count - _target);
                _averageFill = _target;
            }
        }
    }

    /// <summary>Fills <paramref name="output"/> with mono samples, using silence when dry.</summary>
    public void Read(Span<float> output)
    {
        lock (_lock)
        {
            if (!_playing)
            {
                if (_count < _target)
                {
                    output.Clear();
                    return;
                }
                _playing = true;
                _averageFill = _count;
            }

            // Smooth over about a second, or the bursts themselves would bend the pitch.
            var weight = Math.Min(1, (double)output.Length / _outputRate);
            _averageFill += (_count - _averageFill) * weight;
            var error = (_averageFill - _target) / _target;
            var step = _baseStep * (1 + Math.Clamp(error * 0.01, -MaxSpeedChange, MaxSpeedChange));

            for (var i = 0; i < output.Length; i++)
            {
                if (_count < 2)
                {
                    output[i..].Clear();
                    _playing = false;
                    return;
                }
                var a = _ring[_start];
                var b = _ring[(_start + 1) % _ring.Length];
                output[i] = Math.Clamp((float)(a + (b - a) * _fraction) * Gain, -1f, 1f);

                _fraction += step;
                var whole = (int)_fraction;
                _fraction -= whole;
                Drop(Math.Min(whole, _count));
            }
        }
    }

    private void Drop(int samples)
    {
        _start = (_start + samples) % _ring.Length;
        _count -= samples;
    }
}
