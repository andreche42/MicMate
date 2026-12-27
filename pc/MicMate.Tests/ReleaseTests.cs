using System.Diagnostics;
using System.Runtime.CompilerServices;
using MicMate.Core;
using Xunit;

namespace MicMate.Tests;

public class ReleaseTests
{
    [Fact]
    public void PcAndAndroidAgreeOnTheAppVersion()
    {
        var gradle = File.ReadAllText(Path.Combine(RepoRoot(), "android", "app", "build.gradle.kts"));
        Assert.Contains($"versionCode = {App.App.ApkVersion}\n", gradle.ReplaceLineEndings("\n"));
    }

    private static string RepoRoot([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
}

/// <summary>
/// The real PC side against the real app on a connected Android, normally CI's emulator.
/// Runs only when MICMATE_ADB and MICMATE_APK say where to find adb and the APK.
/// </summary>
public class RealPhoneTests
{
    private static readonly string? AdbPath = Environment.GetEnvironmentVariable("MICMATE_ADB");
    private static readonly string? Apk = Environment.GetEnvironmentVariable("MICMATE_APK");

    private sealed class CountingSink : IAudioSink
    {
        public int SampleRate => 48000;
        public AudioBuffer? Buffer;
        public void Start(AudioBuffer buffer) => Buffer = buffer;
        public void Dispose() => Buffer = null;
    }

    [Fact]
    public async Task StreamsWithTheScreenOffAndRecovers()
    {
        if (AdbPath is null || Apk is null) return;
        await Shell("svc power stayon false");
        var sink = new CountingSink();
        using var adb = new Adb(AdbPath);
        using var stop = new CancellationTokenSource();
        var session = new PhoneSession(adb, Apk, App.App.ApkVersion, () => sink);
        var stages = new List<Stage>();
        session.StageChanged += stages.Add;
        var run = session.RunAsync(stop.Token);

        // First contact: it installs and opens the app, then waits for the owner's permission.
        await Until(() => session.Stage == Stage.WaitingForApp, 120);
        Assert.Contains(Stage.Installing, stages);
        await Screenshot("android-permission");
        await Shell($"pm grant {Adb.Package} android.permission.RECORD_AUDIO");
        await Shell($"pm grant {Adb.Package} android.permission.POST_NOTIFICATIONS");
        await Shell($"am force-stop {Adb.Package}");
        session.Retry();
        await Until(() => session.Stage == Stage.Connected, 60);
        Assert.Equal(48000, session.Phone!.SampleRate);
        Assert.NotEqual(0u, session.Phone.SeedColor);
        await Task.Delay(2000);
        await Screenshot("android-connected");

        await session.SetMutedAsync(true);
        await Until(() => session.Muted, 5);
        await Task.Delay(1000);
        await Screenshot("android-muted");
        await session.SetMutedAsync(false);
        await Until(() => !session.Muted, 5);

        // Screen off and device idle: audio must keep coming, at the speed it is played.
        await Shell("input keyevent KEYCODE_SLEEP");
        await Task.Delay(3000);
        Assert.Contains("mWakefulness=Asleep", await Shell("dumpsys power"));
        stages.Clear();
        var output = new float[480];
        var clock = Stopwatch.StartNew();
        var played = 0;
        var gaps = 0;
        while (clock.Elapsed < TimeSpan.FromSeconds(60))
        {
            while (played < clock.Elapsed.TotalSeconds * 100)
            {
                if (played > 200 && sink.Buffer is { BufferedSamples: < 480 }) gaps++;
                sink.Buffer?.Read(output);
                played++;
            }
            await Task.Delay(5);
        }
        Assert.Empty(stages);
        Assert.True(gaps < 60, $"{gaps} of 6000 blocks had no audio");

        // What a pulled cable does to adb, with the screen still off.
        await Run("forward", "--remove-all");
        await Run("kill-server");
        await Until(() => session.Stage != Stage.Connected, 20);
        await Until(() => session.Stage == Stage.Connected, 60);

        await Shell("input keyevent KEYCODE_WAKEUP");
        await stop.CancelAsync();
        await run;
        await Task.Delay(1000);
        await Shell("wm dismiss-keyguard");
        await Task.Delay(1000);
        await Screenshot("android-waiting");
        await Shell("cmd uimode night yes");
        await Task.Delay(2000);
        await Screenshot("android-dark");
    }

    private static async Task Until(Func<bool> condition, int seconds)
    {
        for (var i = 0; i < seconds * 20 && !condition(); i++) await Task.Delay(50);
        Assert.True(condition());
    }

    private static Task<string> Shell(string command) => Run("shell", command);

    private static async Task<string> Run(params string[] args)
    {
        using var process = Process.Start(new ProcessStartInfo(AdbPath!, args) { RedirectStandardOutput = true })!;
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return output;
    }

    private static async Task Screenshot(string name)
    {
        if (Environment.GetEnvironmentVariable("MICMATE_SHOTS") is not { } folder) return;
        await Shell("screencap -p /data/local/tmp/shot.png");
        await Run("pull", "/data/local/tmp/shot.png", Path.Combine(folder, name + ".png"));
    }
}
