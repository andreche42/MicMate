using System.ComponentModel;
using System.Net.Sockets;

namespace MicMate.Core;

public enum Stage
{
    Starting,
    NoPhone,
    Unauthorized,
    Installing,
    InstallBlocked,
    InstallFailed,
    WaitingForApp,
    Connected,
    AdbFailed,
}

/// <summary>Where the phone's audio goes. On Windows that is the virtual microphone.</summary>
public interface IAudioSink : IDisposable
{
    int SampleRate { get; }
    void Start(AudioBuffer buffer);
}

/// <summary>
/// Takes the phone from "just plugged in" to "streaming" with no help from the user where
/// possible: finds it, installs the app, opens it, connects, and starts over if it is unplugged.
/// </summary>
public sealed class PhoneSession(
    IAdb adb, string apkPath, int apkVersion, Func<IAudioSink?> openSink)
{
    private static readonly TimeSpan SilenceLimit = TimeSpan.FromSeconds(4);

    private Stream? _stream;
    private string? _preparedSerial;
    private int? _port;
    private volatile bool _relaunch;
    private float _gain = 1;
    private AudioBuffer? _buffer;

    /// <summary>Raised from a background thread.</summary>
    public event Action<Stage>? StageChanged;

    public Stage Stage { get; private set; } = Stage.Starting;
    public Hello? Phone { get; private set; }
    public bool Muted { get; private set; }

    /// <summary>Peak of the latest audio packet, 0 to 1.</summary>
    public float Level { get; private set; }

    /// <summary>False while connected if the virtual microphone could not be opened.</summary>
    public bool HasOutput { get; private set; }

    public float Gain
    {
        get => _gain;
        set
        {
            _gain = value;
            if (_buffer is { } buffer) buffer.Gain = value;
        }
    }

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1.5);

    /// <summary>Opens the app on the phone again and retries a failed install.</summary>
    public void Retry()
    {
        _preparedSerial = null;
        _relaunch = true;
    }

    /// <summary>Drops the connection so the next one picks up a newly installed virtual microphone.</summary>
    public void Reconnect() => _stream?.Dispose();

    public async Task SetMutedAsync(bool muted)
    {
        if (_stream is not { } stream) return;
        try
        {
            await stream.WriteAsync(new[] { (byte)(muted ? 1 : 0) });
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            // The cable was just pulled; the main loop reports it.
        }
    }

    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await StepAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e) when (e is IOException or Win32Exception or SocketException
                                          or TimeoutException or InvalidDataException)
            {
                SetStage(Stage.AdbFailed);
            }

            try
            {
                await Task.Delay(PollInterval, ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task StepAsync(CancellationToken ct)
    {
        var phone = await adb.FindPhoneAsync(ct);
        if (phone.State != PhoneState.Ready)
        {
            _preparedSerial = null;
            SetStage(phone.State == PhoneState.Unauthorized ? Stage.Unauthorized : Stage.NoPhone);
            return;
        }

        if (_preparedSerial != phone.Serial)
        {
            // A refused install stays on screen until the user retries, or it would ask for ever.
            if (Stage is (Stage.InstallBlocked or Stage.InstallFailed) && !_relaunch) return;
            _relaunch = false;
            if (!await PrepareAsync(phone.Serial, ct)) return;
            _preparedSerial = phone.Serial;
            _port = null;
        }

        _port ??= await adb.ForwardAsync(phone.Serial, ct);
        await StreamAsync(_port.Value, ct);
    }

    private async Task<bool> PrepareAsync(string serial, CancellationToken ct)
    {
        if (await adb.InstalledVersionAsync(serial, ct) is not { } version || version < apkVersion)
        {
            SetStage(Stage.Installing);
            var (result, _) = await adb.InstallAsync(serial, apkPath, ct);
            if (result != InstallResult.Ok)
            {
                SetStage(result == InstallResult.BlockedByPhone ? Stage.InstallBlocked : Stage.InstallFailed);
                return false;
            }
        }
        await adb.LaunchAsync(serial, ct);
        return true;
    }

    private async Task StreamAsync(int port, CancellationToken ct)
    {
        using var client = new TcpClient { NoDelay = true };
        using var silence = CancellationTokenSource.CreateLinkedTokenSource(ct);
        IAudioSink? sink = null;
        try
        {
            silence.CancelAfter(SilenceLimit);
            await client.ConnectAsync("127.0.0.1", port, silence.Token);
            var stream = client.GetStream();
            var hello = await Protocol.ReadHelloAsync(stream, silence.Token);

            sink = openSink();
            var buffer = new AudioBuffer(hello.SampleRate, sink?.SampleRate ?? hello.SampleRate) { Gain = _gain };
            _buffer = buffer;
            sink?.Start(buffer);
            HasOutput = sink is not null;
            Phone = hello;
            Muted = false;
            _stream = stream;
            SetStage(Stage.Connected);

            var packet = new byte[ushort.MaxValue];
            while (true)
            {
                silence.CancelAfter(SilenceLimit);
                var (type, length) = await Protocol.ReadPacketAsync(stream, packet, silence.Token);
                switch (type)
                {
                    case PacketType.Audio:
                        buffer.Write(packet.AsSpan(0, length));
                        Level = Peak(packet.AsSpan(0, length));
                        break;
                    case PacketType.Muted when length == 1:
                        Muted = packet[0] == 1;
                        break;
                }
            }
        }
        catch (Exception e) when (!ct.IsCancellationRequested &&
                                  e is (IOException or SocketException or InvalidDataException or ObjectDisposedException
                                      or OperationCanceledException))
        {
            // adb accepts the connection even when the app is not listening, then closes it.
            // Landing here is normal until the app is open and allowed to use the microphone.
            // A refused connection instead means adb dropped the port, as it does on a quick replug.
            if (e is SocketException) _port = null;
            SetStage(Stage.WaitingForApp);
        }
        finally
        {
            _stream = null;
            _buffer = null;
            Level = 0;
            sink?.Dispose();
        }
    }

    private static float Peak(ReadOnlySpan<byte> pcm16)
    {
        var peak = 0;
        for (var i = 0; i + 1 < pcm16.Length; i += 2)
            peak = Math.Max(peak, Math.Abs((int)(short)(pcm16[i] | pcm16[i + 1] << 8)));
        return peak / 32768f;
    }

    private void SetStage(Stage stage)
    {
        if (Stage == stage) return;
        Stage = stage;
        StageChanged?.Invoke(stage);
    }
}
