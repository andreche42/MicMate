using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using MicMate.Core;

namespace MicMate.Tests;

/// <summary>Plays the part of both adb and the Android app, over a real local socket.</summary>
public sealed class FakePhone : IAdb, IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    public Phone Phone = new(PhoneState.Ready, "R58");
    public int? Version;
    public InstallResult InstallResult = InstallResult.Ok;
    public int Installs, Launches;
    public bool AppOpen = true;
    public byte ProtocolVersion = (byte)'1';
    public TcpClient? Client;
    public PhoneSettings Settings = new(
        [new(0, "auto", ""), new(7, "bottom", ""), new(8, "back", ""), new(21, "usb", "Blue Yeti")], 0, 100, false, false, null);

    public FakePhone()
    {
        _listener.Start();
        _ = AcceptAsync();
    }

    private async Task AcceptAsync()
    {
        while (true)
        {
            Client = await _listener.AcceptTcpClientAsync();
            if (!AppOpen) { Client.Close(); continue; }
            _ = ServeAsync(Client.GetStream());
        }
    }

    private async Task ServeAsync(NetworkStream stream)
    {
        try
        {
            var name = Encoding.UTF8.GetBytes("Ale's Pixel");
            var hello = new byte[18 + name.Length];
            Protocol.Magic.CopyTo(hello);
            hello[7] = ProtocolVersion;
            BinaryPrimitives.WriteInt32BigEndian(hello.AsSpan(8), 48000);
            BinaryPrimitives.WriteUInt32BigEndian(hello.AsSpan(12), 0xFF336699);
            BinaryPrimitives.WriteUInt16BigEndian(hello.AsSpan(16), (ushort)name.Length);
            name.CopyTo(hello, 18);
            await stream.WriteAsync(hello);
            await SendSettingsAsync(stream);
            _ = Task.Run(async () =>
            {
                var command = new byte[5];
                while (true)
                {
                    await stream.ReadExactlyAsync(command);
                    var value = BinaryPrimitives.ReadInt32BigEndian(command.AsSpan(1));
                    switch ((Command)command[0])
                    {
                        case Command.Mute: await stream.WriteAsync(new byte[] { 2, 0, 1, (byte)value }); break;
                        case Command.UseMic: Settings = Settings with { Mic = value }; break;
                        case Command.Volume: Settings = Settings with { Volume = value }; break;
                        case Command.ReduceNoise: Settings = Settings with { ReduceNoise = value == 1 }; break;
                    }
                    await SendSettingsAsync(stream);
                }
            });
            var audio = new byte[3 + 960];
            audio[0] = 1;
            BinaryPrimitives.WriteUInt16BigEndian(audio.AsSpan(1), 960);
            for (var i = 3; i < audio.Length; i += 2) audio[i + 1] = 0x40;
            while (true) { await stream.WriteAsync(audio); await Task.Delay(10); }
        }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
    }

    private async Task SendSettingsAsync(Stream stream)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(Settings, JsonSerializerOptions.Web);
        await stream.WriteAsync(new byte[] { 3, (byte)(json.Length >> 8), (byte)json.Length }.Concat(json).ToArray());
    }

    public Task<Phone> FindPhoneAsync(CancellationToken ct) => Task.FromResult(Phone);
    public Task<int?> InstalledVersionAsync(string serial, CancellationToken ct) => Task.FromResult(Version);
    public Task LaunchAsync(string serial, CancellationToken ct) { Launches++; return Task.CompletedTask; }
    public Task<int> ForwardAsync(string serial, CancellationToken ct) =>
        Task.FromResult(((IPEndPoint)_listener.LocalEndpoint).Port);
    public Task<(InstallResult, string)> InstallAsync(string serial, string apk, CancellationToken ct)
    {
        Installs++;
        if (InstallResult == InstallResult.Ok) Version = 1;
        return Task.FromResult((InstallResult, ""));
    }
    public void Dispose() => _listener.Stop();
}
