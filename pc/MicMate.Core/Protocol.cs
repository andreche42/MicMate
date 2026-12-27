using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace MicMate.Core;

/// <summary>The app on the phone has moved on to a protocol that this version does not know.</summary>
public sealed class NewerPhoneException() : IOException("The app on the phone is newer than this one.");

/// <summary>What the phone says about itself when a connection opens.</summary>
/// <param name="SeedColor">ARGB wallpaper color of the phone, or 0 when the phone has none.</param>
public sealed record Hello(int SampleRate, uint SeedColor, string DeviceName);

public enum PacketType : byte
{
    /// <summary>Mono, signed 16-bit, little-endian samples.</summary>
    Audio = 1,

    /// <summary>One byte: 1 when the phone is muted, 0 when it is live.</summary>
    Muted = 2,

    /// <summary>JSON: the phone's microphones and how it is using them.</summary>
    Settings = 3,
}

/// <summary>What the PC can ask of the phone.</summary>
public enum Command : byte
{
    Mute = 1,
    UseMic = 2,
    ReduceNoise = 3,
    AutoVolume = 4,
    CancelEcho = 5,

    /// <summary>In percent, up to <see cref="PhoneSettings.MaxVolume"/>.</summary>
    Volume = 6,
}

/// <param name="Kind">auto, bottom, back, builtin, wired or usb.</param>
/// <param name="Name">The product name of a plugged-in microphone, otherwise empty.</param>
public sealed record PhoneMic(int Id, string Kind, string Name);

/// <summary>
/// The phone keeps these, whichever side they were changed from. The three switches are null
/// when the phone has no such feature.
/// </summary>
/// <param name="Volume">In percent.</param>
public sealed record PhoneSettings(
    IReadOnlyList<PhoneMic> Mics, int Mic, int Volume, bool? ReduceNoise, bool? CancelEcho, bool? AutoVolume)
{
    public const int MaxVolume = 300;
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
        if (head.AsSpan(0, 7).SequenceEqual(Magic[..7]) && head[7] > Magic[7]) throw new NewerPhoneException();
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

    public static PhoneSettings ReadSettings(ReadOnlySpan<byte> json) =>
        JsonSerializer.Deserialize<PhoneSettings>(json, JsonSerializerOptions.Web) is { Mics: not null } settings
            ? settings
            : throw new InvalidDataException("Empty settings.");

    public static byte[] Write(Command command, int value)
    {
        var bytes = new byte[5];
        bytes[0] = (byte)command;
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(1), value);
        return bytes;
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
