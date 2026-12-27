using System.ComponentModel;
using System.Net.Sockets;
using System.Text.Json;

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
    PcOutdated,
    AdbFailed,
}

/// <summary>Somewhere the phone's audio is played: the virtual microphone, or the user's headphones.</summary>
public interface IAudioSink : IDisposable
{
    int SampleRate { get; }

    /// <summary>True once the device is gone, for example because it was unplugged.</summary>
    bool HasFailed { get; }

    void Start(AudioBuffer buffer);
}

/// <summary>
/// Takes the phone from "just plugged in" to "streaming" with no help from the user where
/// possible: finds it, installs the app, opens it, connects, and starts over if it is unplugged.
/// </summary>
public sealed class PhoneSession(
    IAdb adb, string apkPath, int apkVersion, Func<IReadOnlyList<IAudioSink>> openSinks)
{
    private static readonly TimeSpan SilenceLimit = TimeSpan.FromSeconds(4);

    private Stream? _stream;
    private string? _preparedSerial;
    private int? _port;
    private int? _launchedVersion;
    private volatile bool _relaunch;
    private volatile bool _reopenOutputs;
    private List<Output> _outputs = [];

    private readonly record struct Output(IAudioSink Sink, AudioBuffer Buffer);

    /// <summary>Raised from a background thread, like <see cref="PhoneSettingsChanged"/>.</summary>
    public event Action<Stage>? StageChanged;

    public event Action? PhoneSettingsChanged;

    public Stage Stage { get; private set; } = Stage.Starting;
    public Hello? Phone { get; private set; }
    public bool Muted { get; private set; }

    /// <summary>Peak of the latest audio packet, 0 to 1.</summary>
    public float Level { get; private set; }

    /// <summary>Null until the phone has sent them.</summary>
    public PhoneSettings? PhoneSettings { get; private set; }

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1.5);

    /// <summary>Opens the app on the phone again and retries a failed install.</summary>
    public void Retry()
    {
        _preparedSerial = null;
        _relaunch = true;
    }

    /// <summary>Asks for the outputs again, after the user picked another or installed the driver.</summary>
    public void ReopenOutputs() => _reopenOutputs = true;

    public async Task SendAsync(Command command, int value)
    {
        if (_stream is not { } stream) return;
        try
        {
            await stream.WriteAsync(Protocol.Write(command, value));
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
        else if (Stage == Stage.WaitingForApp &&
                 await adb.InstalledVersionAsync(phone.Serial, ct) is { } version && version != _launchedVersion)
        {
            // The app has just updated itself, which closed it. Android won't let it reopen alone.
            _launchedVersion = version;
            await adb.LaunchAsync(phone.Serial, ct);
        }

        _port ??= await adb.ForwardAsync(phone.Serial, ct);
        await StreamAsync(_port.Value, ct);
    }

    private async Task<bool> PrepareAsync(string serial, CancellationToken ct)
    {
        // A phone that is already newer is left alone: it can update itself, and older never replaces newer.
        _launchedVersion = await adb.InstalledVersionAsync(serial, ct);
        if (_launchedVersion is not { } version || version < apkVersion)
        {
            SetStage(Stage.Installing);
            var (result, _) = await adb.InstallAsync(serial, apkPath, ct);
            if (result != InstallResult.Ok)
            {
                SetStage(result == InstallResult.BlockedByPhone ? Stage.InstallBlocked : Stage.InstallFailed);
                return false;
            }
            _launchedVersion = apkVersion;
        }
        await adb.LaunchAsync(serial, ct);
        return true;
    }

    private async Task StreamAsync(int port, CancellationToken ct)
    {
        using var client = new TcpClient { NoDelay = true };
        using var silence = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            silence.CancelAfter(SilenceLimit);
            await client.ConnectAsync("127.0.0.1", port, silence.Token);
            var stream = client.GetStream();
            var hello = await Protocol.ReadHelloAsync(stream, silence.Token);

            OpenOutputs(hello.SampleRate);
            var openedAt = Environment.TickCount64;
            Phone = hello;
            Muted = false;
            PhoneSettings = null;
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
                        foreach (var output in _outputs) output.Buffer.Write(packet.AsSpan(0, length));
                        Level = Peak(packet.AsSpan(0, length));
                        break;
                    case PacketType.Muted when length == 1:
                        Muted = packet[0] == 1;
                        break;
                    case PacketType.Settings:
                        PhoneSettings = Protocol.ReadSettings(packet.AsSpan(0, length));
                        PhoneSettingsChanged?.Invoke();
                        break;
                }

                // A lost device is retried once a second, in case it comes back.
                var now = Environment.TickCount64;
                if (_reopenOutputs || now - openedAt > 1000 && _outputs.Exists(o => o.Sink.HasFailed))
                {
                    OpenOutputs(hello.SampleRate);
                    openedAt = now;
                }
            }
        }
        catch (NewerPhoneException)
        {
            SetStage(Stage.PcOutdated);
        }
        catch (Exception e) when (!ct.IsCancellationRequested &&
                                  e is (IOException or SocketException or InvalidDataException or JsonException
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
            Level = 0;
            CloseOutputs();
        }
    }

    private void OpenOutputs(int phoneRate)
    {
        _reopenOutputs = false;
        CloseOutputs();
        var outputs = openSinks()
            .Select(sink => new Output(sink, new AudioBuffer(phoneRate, sink.SampleRate)))
            .ToList();
        foreach (var output in outputs) output.Sink.Start(output.Buffer);
        _outputs = outputs;
    }

    private void CloseOutputs()
    {
        var outputs = _outputs;
        _outputs = [];
        foreach (var output in outputs) output.Sink.Dispose();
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
