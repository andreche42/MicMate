using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using MicMate.App;
using MicMate.Core;
using MicMate.Tests;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(TestApp))]

namespace MicMate.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App.App>().UseSkia().WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public class WindowTests
{
    private sealed class StuckAdb(Phone phone, InstallResult install) : IAdb
    {
        public Task<Phone> FindPhoneAsync(CancellationToken ct) => Task.FromResult(phone);
        public Task<int?> InstalledVersionAsync(string serial, CancellationToken ct) => Task.FromResult<int?>(null);
        public Task<(InstallResult, string)> InstallAsync(string serial, string apk, CancellationToken ct) =>
            Task.FromResult((install, ""));
        public Task LaunchAsync(string serial, CancellationToken ct) => Task.CompletedTask;
        public Task<int> ForwardAsync(string serial, CancellationToken ct) => Task.FromResult(1);
    }

    /// <summary>Set MICMATE_SHOTS to a folder to keep a picture of each state.</summary>
    [AvaloniaTheory]
    [InlineData(PhoneState.None, InstallResult.Ok, Stage.NoPhone, "Connect your phone")]
    [InlineData(PhoneState.Unauthorized, InstallResult.Ok, Stage.Unauthorized, "Check your phone")]
    [InlineData(PhoneState.Ready, InstallResult.BlockedByPhone, Stage.InstallBlocked, "Your phone blocked the install")]
    [InlineData(PhoneState.Ready, InstallResult.Ok, Stage.WaitingForApp, "Open MicMate on your phone")]
    public async Task EachStageTellsTheUserWhatToDo(PhoneState phone, InstallResult install, Stage stage, string headline)
    {
        using var stop = new CancellationTokenSource();
        var session = new PhoneSession(new StuckAdb(new Phone(phone, "R58"), install), "", 1, () => null);
        var window = new MainWindow(session);
        window.Show();
        var run = session.RunAsync(stop.Token);
        await Until(() => session.Stage == stage);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(headline, window.FindControl<TextBlock>("Headline")!.Text);
        Shoot(window, stage.ToString());
        await stop.CancelAsync();
        await run;
        window.Close();
    }

    [AvaloniaFact]
    public async Task ConnectedWindowMutesWithAClick()
    {
        using var phone = new FakePhone { Version = 1 };
        using var stop = new CancellationTokenSource();
        var session = new PhoneSession(phone, "", 1, () => null);
        var window = new MainWindow(session);
        window.Show();
        var run = Task.Run(() => session.RunAsync(stop.Token));
        var headline = window.FindControl<TextBlock>("Headline")!;
        await Until(() => headline.Text == "I can hear you!");
        await Task.Delay(500);
        Shoot(window, "Connected");
        Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
        await Task.Delay(300);
        Shoot(window, "ConnectedDark");

        var mic = window.FindControl<MicButton>("Mic")!;
        var spot = mic.TranslatePoint(new Point(mic.Bounds.Width / 2, mic.Bounds.Height / 2), window)!.Value;
        window.MouseDown(spot, Avalonia.Input.MouseButton.Left);
        window.MouseUp(spot, Avalonia.Input.MouseButton.Left);
        await Until(() => headline.Text == "Microphone off");
        await Task.Delay(300);
        Shoot(window, "MutedDark");

        Application.Current.RequestedThemeVariant = ThemeVariant.Default;
        await stop.CancelAsync();
        await run;
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(false, null, "Install MicMate", "Install")]
    [InlineData(false, ExitCodes.Ok, "All set!", "Open MicMate")]
    [InlineData(false, ExitCodes.RestartNeeded, "Just one restart left", "Restart now")]
    [InlineData(false, ExitCodes.Declined, "MicMate needs your permission", "Try again")]
    [InlineData(true, null, "Remove MicMate?", "Remove")]
    public async Task SetupSaysHowItWent(bool uninstall, int? result, string headline, string button)
    {
        var window = new SetupWindow(uninstall);
        window.Show();
        if (result is { } code) window.Finish(code);
        await Task.Delay(300);
        Assert.Equal(headline, window.FindControl<TextBlock>("Headline")!.Text);
        Assert.Equal(button, window.FindControl<Button>("Go")!.Content);
        Shoot(window, $"Setup{(uninstall ? "Remove" : "")}{result}");
        window.Close();
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(20);
        Assert.True(condition());
    }

    private static void Shoot(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("MICMATE_SHOTS") is not { } folder) return;
        window.CaptureRenderedFrame()!.Save(Path.Combine(folder, name + ".png"));
    }
}
