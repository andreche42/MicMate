using System.Buffers.Binary;
using System.Text;

namespace MicMate.Core;

/// <summary>What the phone says about itself when a connection opens.</summary>
/// <param name="SeedColor">ARGB wallpaper colour of the phone, or 0 when the phone has none.</param>
public sealed record Hello(int SampleRate, uint SeedColor, string DeviceName);

public enum PacketType : byte
{
    /// <summary>Mono, signed 16-bit, little-endian samples.</summary>
    Audio = 1,

    /// <summary>One byte: 1 when the phone is muted, 0 when it is live.</summary>
    Muted = 2,
}

/// <summary>
/// The wire format shared with the Android app (see docs/protocol.md). It only needs a
/// reliable byte stream, so it does not care whether that stream is USB or Wi-Fi.
/// </summary>
public static class Protocol
{
    public const string SocketName = "micmate";
    public static ReadOnlySpan<byte> Magic => "MICMATE1"u8;

    public static async Task<Hello> ReadHelloAsync(Stream stream, CancellationToken ct)
    {
        var head = new byte[8 + 4 + 4 + 2];
        await stream.ReadExactlyAsync(head, ct);
        if (!head.AsSpan(0, 8).SequenceEqual(Magic))
            throw new InvalidDataException("The phone did not answer with the MicMate protocol.");

        var rate = BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(8));
        if (rate is < 8000 or > 192000)
            throw new InvalidDataException($"Unsupported sample rate {rate}.");
        var seed = BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(12));
        var name = new byte[BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(16))];
        await stream.ReadExactlyAsync(name, ct);
        return new Hello(rate, seed, Encoding.UTF8.GetString(name));
    }

    /// <summary>Reads one packet into <paramref name="buffer"/> (at least 65535 bytes).</summary>
    public static async Task<(PacketType Type, int Length)> ReadPacketAsync(
        Stream stream, byte[] buffer, CancellationToken ct)
    {
        await stream.ReadExactlyAsync(buffer.AsMemory(0, 3), ct);
        var type = (PacketType)buffer[0];
        var length = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(1));
        await stream.ReadExactlyAsync(buffer.AsMemory(0, length), ct);
        return (type, length);
    }
}
