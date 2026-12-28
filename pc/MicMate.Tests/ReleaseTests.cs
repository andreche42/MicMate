using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using MicMate.Core;
using Xunit;
using Xunit.Abstractions;

namespace MicMate.Tests;

public class ReleaseTests
{
    [Fact]
    public void PcAndAndroidAgreeOnTheAppVersion()
    {
        var gradle = File.ReadAllText(Path.Combine(RepoRoot(), "android", "app", "build.gradle.kts"));
        Assert.Contains($"versionCode = {App.App.ApkVersion}\n", gradle.ReplaceLineEndings("\n"));
        Assert.Contains($"versionName = \"{typeof(App.App).Assembly.GetName().Version!.ToString(3)}\"", gradle);
    }

    private static string RepoRoot([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
}

/// <summary>
/// The real PC side against the real app on a connected Android, normally CI's emulator.
/// Runs only when MICMATE_ADB and MICMATE_APK say where to find adb and the APK.
/// </summary>
public class RealPhoneTests(ITestOutputHelper output)
{
    private static readonly string? AdbPath = Environment.GetEnvironmentVariable("MICMATE_ADB");
    private static readonly string? Apk = Environment.GetEnvironmentVariable("MICMATE_APK");

    private sealed class CountingSink : IAudioSink
    {
        public int SampleRate => 48000;
        public bool HasFailed => false;
        public AudioBuffer? Buffer;
        public void Start(AudioBuffer buffer) => Buffer = buffer;
        public void Dispose() => Buffer = null;
    }

    [Fact]
    public async Task StreamsWithTheScreenOffAndRecovers()
    {
        if (AdbPath is null || Apk is null) return;
        await Run("uninstall", Adb.Package); // another test may have left it there
        await Shell("svc power stayon false");
        var sink = new CountingSink();
        using var adb = new Adb(AdbPath);
        using var stop = new CancellationTokenSource();
        var session = new PhoneSession(adb, Apk, App.App.ApkVersion, () => [sink]);
        var stages = new List<Stage>();
        session.StageChanged += stages.Add;
        var run = session.RunAsync(stop.Token);

        // First contact: it installs and opens the app, then waits for the owner's permission.
        await Until(() => session.Stage == Stage.WaitingForApp, 120);
        Assert.Contains(Stage.Installing, stages);

        // The welcome pages, as the owner sees them.
        await Tap("Next", "android-welcome");
        await Tap("Allow", "android-permission");
        await Tap("While using the app");
        await Tap("Allow"); // notifications
        await Tap("Next");
        await Tap("Allow in background", "android-battery");
        await Tap("Allow");
        await Tap("Next");
        await Tap("Get started", "android-usb");
        await Until(() => session.Stage == Stage.Connected, 60);
        Assert.Equal(48000, session.Phone!.SampleRate);
        Assert.NotEqual(0u, session.Phone.SeedColor);
        await Task.Delay(2000);
        await Screenshot("android-connected");

        await session.SendAsync(Command.Mute, 1);
        await Until(() => session.Muted, 5);
        await Task.Delay(1000);
        await Screenshot("android-muted");
        await session.SendAsync(Command.Mute, 0);
        await Until(() => !session.Muted, 5);

        // Settings changed from the PC take effect on the phone, which confirms them.
        await Until(() => session.PhoneSettings is not null, 5);
        Assert.Equal("auto", session.PhoneSettings!.Mics[0].Kind);
        Assert.True(session.PhoneSettings.Mics.Count > 1, "no microphone listed");
        var mic = session.PhoneSettings.Mics[1].Id;
        await session.SendAsync(Command.UseMic, mic);
        await Until(() => session.PhoneSettings.Mic == mic, 5);
        if (session.PhoneSettings.ReduceNoise is not null)
        {
            await session.SendAsync(Command.ReduceNoise, 1);
            await Until(() => session.PhoneSettings.ReduceNoise == true, 5);
        }

        await Tap("Settings");
        await Task.Delay(1000);
        await Screenshot("android-settings");
        await Run("shell", "input", "keyevent", "KEYCODE_BACK");

        // Screen off and device idle: audio must keep coming, at the speed it is played.
        await Shell("input keyevent KEYCODE_SLEEP");
        await Task.Delay(3000);
        Assert.Contains("mWakefulness=Asleep", await Shell("dumpsys power"));
        stages.Clear();
        var block = new float[480];
        var clock = Stopwatch.StartNew();
        var played = 0;
        var gaps = 0;
        while (clock.Elapsed < TimeSpan.FromSeconds(60))
        {
            while (played < clock.Elapsed.TotalSeconds * 100)
            {
                if (played > 200 && sink.Buffer is { BufferedSamples: < 480 }) gaps++;
                sink.Buffer?.Read(block);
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

    /// <summary>
    /// An old build, signed like the real ones, finds the latest release on GitHub and replaces itself.
    /// Runs only when MICMATE_OLD_APK points to that build.
    /// </summary>
    [Fact]
    public async Task ThePhoneUpdatesItselfFromGitHub()
    {
        if (AdbPath is null || Environment.GetEnvironmentVariable("MICMATE_OLD_APK") is not { } old) return;
        await InstallAndWelcome(old);
        await Shell($"appops set {Adb.Package} REQUEST_INSTALL_PACKAGES allow");

        // The app looks for updates whenever it is opened, so after a failed look it is opened again.
        for (int i = 0, failures = 0; i < 30 && !(await Screen()).Contains("text=\"Update now\""); i++)
        {
            await Task.Delay(1500);
            var log = await Shell("logcat -d -s MicMateUpdate");
            if (Regex.IsMatch(log, "GitHub answered (403|429)"))
            {
                output.WriteLine("Self-update not tried: GitHub limits the requests from this address.");
                return;
            }
            if (Regex.Count(log, "No update check now") <= failures) continue;
            output.WriteLine(log);
            failures++;
            await Shell("input keyevent KEYCODE_HOME");
            await Task.Delay(2000);
            await Shell($"am start -n {Adb.Package}/.MainActivity");
        }
        await Tap("Update now", "android-update");

        for (var i = 0; i < 40; i++)
        {
            await Task.Delay(1500);
            var package = await Shell($"dumpsys package {Adb.Package}");
            if (Regex.Match(package, @"versionName=(\S+)").Groups[1].Value is not ("0.0.1" or "")) return;
            // Android asks to confirm when the app was not installed by itself.
            var screen = await Screen();
            if (screen.Contains("text=\"Update\"")) await Tap("Update", "android-update-confirm");
        }
        await Screenshot("android-stuck");
        Assert.Fail("The app is still the old version.");
    }

    /// <summary>Runs only when MICMATE_NEWS_APK points to an older build with the same signature.</summary>
    [Fact]
    public async Task AnUpdateShowsItsNewsOnce()
    {
        if (AdbPath is null || Apk is null || Environment.GetEnvironmentVariable("MICMATE_NEWS_APK") is not { } old) return;
        await InstallAndWelcome(old);
        Assert.DoesNotContain("Got it", await Screen());
        Assert.Contains("Success", await Run("install", "-r", Apk));
        await Shell($"am start -n {Adb.Package}/.MainActivity");
        await Tap("Got it", "android-news");
        await Task.Delay(1500);
        await Shell($"am force-stop {Adb.Package}");
        await Shell($"am start -n {Adb.Package}/.MainActivity");
        await Task.Delay(4000);
        var screen = await Screen();
        Assert.Contains("text=\"Stop\"", screen);
        Assert.DoesNotContain("Got it", screen);
    }

    private static async Task InstallAndWelcome(string apk)
    {
        await Run("uninstall", Adb.Package);
        Assert.Contains("Success", await Run("install", apk));
        await Shell($"pm grant {Adb.Package} android.permission.RECORD_AUDIO");
        await Shell($"pm grant {Adb.Package} android.permission.POST_NOTIFICATIONS");
        await Shell($"dumpsys deviceidle whitelist +{Adb.Package}");
        await Shell($"am start -n {Adb.Package}/.MainActivity");
        for (var page = 0; page < 3; page++) await Tap("Next");
        await Tap("Get started");
    }

    private static async Task Until(Func<bool> condition, int seconds)
    {
        for (var i = 0; i < seconds * 20 && !condition(); i++) await Task.Delay(50);
        Assert.True(condition());
    }

    /// <summary>Waits for something with this text or description, and taps the middle of it.</summary>
    private static async Task Tap(string label, string? screenshot = null)
    {
        var screen = "";
        for (var attempt = 0; attempt < 20; attempt++)
        {
            await Task.Delay(700);
            screen = await Screen();
            var match = Regex.Match(screen,
                $"""(?:text|content-desc)="{Regex.Escape(label)}"[^>]*?bounds="\[(\d+),(\d+)\]\[(\d+),(\d+)\]" """.TrimEnd());
            if (!match.Success)
            {
                // On a slow machine the emulator's own home screen hangs, and covers MicMate with a question.
                if (label != "Wait" && screen.Contains("Pixel Launcher isn")) await Tap("Wait");
                continue;
            }
            if (screenshot is not null) await Screenshot(screenshot);
            int At(int group) => int.Parse(match.Groups[group].Value);
            await Shell($"input tap {(At(1) + At(3)) / 2} {(At(2) + At(4)) / 2}");
            return;
        }
        await Screenshot("android-stuck");
        var texts = Regex.Matches(screen, "(?:text|content-desc)=\"([^\"]+)\"").Select(m => m.Groups[1].Value);
        Assert.Fail($"\"{label}\" is not on the screen, which shows: {string.Join(" | ", texts)}");
    }

    private static Task<string> Screen() =>
        Shell("uiautomator dump /data/local/tmp/ui.xml >/dev/null && cat /data/local/tmp/ui.xml");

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
