using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace MicMate.Core;

public enum PhoneState { None, Unauthorized, Offline, Ready }

public sealed record Phone(PhoneState State, string Serial)
{
    public static readonly Phone None = new(PhoneState.None, "");
}

public enum InstallResult { Ok, BlockedByPhone, Failed }

public interface IAdb
{
    Task<Phone> FindPhoneAsync(CancellationToken ct);
    Task<int?> InstalledVersionAsync(string serial, CancellationToken ct);
    Task<(InstallResult Result, string Output)> InstallAsync(string serial, string apk, CancellationToken ct);
    Task LaunchAsync(string serial, CancellationToken ct);
    Task<int> ForwardAsync(string serial, CancellationToken ct);
}

/// <summary>Drives Google's adb tool, which carries everything over the USB cable.</summary>
public sealed partial class Adb(string adbPath) : IAdb, IDisposable
{
    public const string Package = "io.github.andreche42.micmate";

    // Another program (Android Studio, scrcpy) may already be using adb. Leave it running then.
    private readonly bool _ownsServer = !ServerIsRunning();

    public async Task<Phone> FindPhoneAsync(CancellationToken ct)
    {
        if (!ServerIsRunning()) await StartServerAsync(ct);
        return ParseDevices((await RunAsync(ct, "devices")).Output);
    }

    public async Task<int?> InstalledVersionAsync(string serial, CancellationToken ct)
    {
        var (_, output) = await RunAsync(ct, "-s", serial, "shell", "dumpsys", "package", Package);
        return ParseVersion(output);
    }

    public async Task<(InstallResult, string)> InstallAsync(string serial, string apk, CancellationToken ct)
    {
        var (code, output) = await RunAsync(ct, "-s", serial, "install", "-r", apk);
        if (output.Contains("INSTALL_FAILED_UPDATE_INCOMPATIBLE"))
        {
            // Signed by a different build. The app stores nothing, so replacing it is safe.
            await RunAsync(ct, "-s", serial, "uninstall", Package);
            (code, output) = await RunAsync(ct, "-s", serial, "install", apk);
        }
        return (Classify(code, output), output);
    }

    public Task LaunchAsync(string serial, CancellationToken ct) =>
        RunAsync(ct, "-s", serial, "shell", "am", "start", "-n", $"{Package}/.MainActivity", "--ez", "start", "true");

    public async Task<int> ForwardAsync(string serial, CancellationToken ct)
    {
        var (code, output) = await RunAsync(
            ct, "-s", serial, "forward", "tcp:0", $"localabstract:{Protocol.SocketName}");
        return code == 0 && int.TryParse(output.Trim(), CultureInfo.InvariantCulture, out var port)
            ? port
            : throw new IOException($"adb forward failed: {output.Trim()}");
    }

    public static Phone ParseDevices(string output)
    {
        var phones = output.Split('\n')
            .Select(line => line.Trim().Split('\t'))
            .Where(parts => parts.Length == 2)
            .Select(parts => new Phone(parts[1] switch
            {
                "device" => PhoneState.Ready,
                "unauthorized" or "authorizing" => PhoneState.Unauthorized,
                _ => PhoneState.Offline,
            }, parts[0]))
            .ToList();
        return phones.OrderByDescending(p => p.State).FirstOrDefault() ?? Phone.None;
    }

    public static int? ParseVersion(string dumpsys)
    {
        var match = VersionCode().Match(dumpsys);
        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    public static InstallResult Classify(int exitCode, string output) =>
        output.Contains("USER_RESTRICTED") || output.Contains("INSTALL_FAILED_ABORTED") ||
        output.Contains("INSTALL_FAILED_VERIFICATION_FAILURE") ? InstallResult.BlockedByPhone
        : exitCode == 0 && !output.Contains("Failure [") ? InstallResult.Ok
        : InstallResult.Failed;

    private async Task<(int Code, string Output)> RunAsync(CancellationToken ct, params string[] args)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(args.Contains("install") ? 3 : 1));

        var info = new ProcessStartInfo(adbPath, args)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var process = Process.Start(info) ?? throw new IOException("adb did not start.");
        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            return (process.ExitCode, await stdout + await stderr);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            ct.ThrowIfCancellationRequested();
            throw new IOException("adb did not answer.");
        }
    }

    // The server outlives this call and would keep redirected pipes open, so none are used here.
    private async Task StartServerAsync(CancellationToken ct)
    {
        using var process = Process.Start(new ProcessStartInfo(adbPath, "start-server")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        }) ?? throw new IOException("adb did not start.");
        await process.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromSeconds(30), ct);
    }

    private static bool ServerIsRunning()
    {
        try
        {
            using var client = new TcpClient();
            return client.ConnectAsync("127.0.0.1", 5037).Wait(300);
        }
        catch (AggregateException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (!_ownsServer) return;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(adbPath, "kill-server")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            process?.WaitForExit(2000);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
        }
    }

    [GeneratedRegex(@"versionCode=(\d+)")]
    private static partial Regex VersionCode();
}
