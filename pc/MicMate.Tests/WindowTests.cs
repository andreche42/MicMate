using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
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
        var window = new MainWindow(session, English());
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
        var window = new MainWindow(session, English());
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
    [InlineData(false, SetupStage.Ready, "Install MicMate", "Install")]
    [InlineData(false, SetupStage.Working, "Installing…", "Install")]
    [InlineData(false, SetupStage.Done, "All set!", "Open MicMate")]
    [InlineData(false, SetupStage.RestartNeeded, "Just one restart left", "Restart now")]
    [InlineData(false, SetupStage.Declined, "MicMate needs your permission", "Try again")]
    [InlineData(false, SetupStage.Failed, "Something went wrong", "Try again")]
    [InlineData(true, SetupStage.Ready, "Remove MicMate?", "Remove")]
    [InlineData(true, SetupStage.Done, "MicMate has been removed", "Close")]
    public async Task SetupSaysHowItWent(bool uninstall, SetupStage stage, string headline, string button)
    {
        var window = new SetupWindow(English(), uninstall) { Stage = stage };
        window.Show();
        await Task.Delay(300);
        Assert.Equal(headline, window.FindControl<TextBlock>("Headline")!.Text);
        Assert.Equal(button, window.FindControl<Button>("Go")!.Content);
        Shoot(window, $"{(uninstall ? "Remove" : "Setup")}{stage}");
        window.Stage = SetupStage.Ready;
        window.Close();
    }

    [AvaloniaFact]
    public async Task LanguageCanBeChangedAndIsRemembered()
    {
        var path = Path.Combine(Path.GetTempPath(), $"micmate-{Guid.NewGuid():N}", "settings.json");
        var window = new SetupWindow(new Settings(path) { Italian = false }, false);
        window.Show();
        var headline = window.FindControl<TextBlock>("Headline")!;
        Assert.Equal("Install MicMate", headline.Text);

        var picker = window.FindControl<LanguagePicker>("Language")!;
        var spot = picker.TranslatePoint(new Point(picker.Bounds.Width - 15, picker.Bounds.Height / 2), window)!.Value;
        window.MouseDown(spot, Avalonia.Input.MouseButton.Left);
        window.MouseUp(spot, Avalonia.Input.MouseButton.Left);
        await Until(() => headline.Text == "Installa MicMate");
        await Task.Delay(300);
        Shoot(window, "SetupItalian");
        window.Close();
        Assert.True(new Settings(path).Italian);
    }

    private static Settings English() =>
        new(Path.Combine(Path.GetTempPath(), $"micmate-{Guid.NewGuid():N}", "settings.json")) { Italian = false };

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(20);
        Assert.True(condition());
    }

    private static void Shoot(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("MICMATE_SHOTS") is not { } folder) return;
        // Twice the size, so the pictures stay sharp in the README.
        var size = new PixelSize((int)window.ClientSize.Width * 2, (int)window.ClientSize.Height * 2);
        using var picture = new RenderTargetBitmap(size, new Vector(192, 192));
        picture.Render(window);
        picture.Save(Path.Combine(folder, name + ".png"));
    }
}
