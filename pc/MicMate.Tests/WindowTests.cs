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
    [InlineData(PhoneState.Ready, InstallResult.BlockedByPhone, Stage.InstallBlocked, "Your phone blocked the installation")]
    [InlineData(PhoneState.Ready, InstallResult.Ok, Stage.WaitingForApp, "Open MicMate on your phone")]
    public async Task EachStageTellsTheUserWhatToDo(PhoneState phone, InstallResult install, Stage stage, string headline)
    {
        using var stop = new CancellationTokenSource();
        var session = new PhoneSession(new StuckAdb(new Phone(phone, "R58"), install), "", 1, () => []);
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
        var session = new PhoneSession(phone, "", 1, () => []);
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

        var volume = window.FindControl<Slider>("Volume")!;
        volume.Value = 150;
        await Until(() => phone.Settings.Volume == 150);

        var settings = window.FindControl<SettingsPage>("SettingsPage")!;
        Click(window, window.FindControl<Button>("SettingsButton")!);
        await Until(() => settings.IsVisible);
        var mics = settings.FindControl<ComboBox>("Mics")!;
        Assert.Equal("Automatic", mics.SelectedItem!.ToString());
        mics.SelectedIndex = 3;
        await Until(() => phone.Settings.Mic == 21);
        Click(window, settings.FindControl<CheckBox>("Noise")!);
        await Until(() => phone.Settings.ReduceNoise == true);
        Assert.False(settings.FindControl<CheckBox>("AutoVolume")!.IsEnabled);
        await Task.Delay(500);
        Assert.Equal("USB microphone (Blue Yeti)", mics.SelectedItem!.ToString());
        Shoot(window, "SettingsDark");
        Click(window, settings.FindControl<Button>("Back")!);
        await Until(() => !settings.IsVisible);

        var mic = window.FindControl<MicButton>("Mic")!;
        Click(window, mic);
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
    [InlineData(false, SetupStage.RestartNeeded, "Restart to finish", "Restart now")]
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
    public async Task TheFirstRunWelcomesTheUserOnce()
    {
        var path = Path.Combine(Path.GetTempPath(), $"micmate-{Guid.NewGuid():N}", "settings.json");
        var session = new PhoneSession(new StuckAdb(Phone.None, InstallResult.Ok), "", 1, () => []);
        var window = new MainWindow(session, new Settings(path) { Italian = false });
        window.Show();
        var welcome = window.FindControl<WelcomePage>("WelcomePage")!;
        for (var page = 1; page <= 3; page++)
        {
            Assert.True(welcome.IsVisible);
            await Task.Delay(400);
            Shoot(window, $"Welcome{page}");
            Click(window, welcome.FindControl<Button>("Next")!);
        }
        Assert.False(welcome.IsVisible);
        Assert.True(window.FindControl<Control>("Home")!.IsVisible);
        window.Close();
        Assert.True(new Settings(path).Welcomed);
    }

    [AvaloniaFact]
    public async Task TheAppCanBeInstalledByHand()
    {
        using var stop = new CancellationTokenSource();
        var session = new PhoneSession(new StuckAdb(Phone.None, InstallResult.Ok), "", 1, () => []);
        var window = new MainWindow(session, English());
        window.Show();
        var run = session.RunAsync(stop.Token);
        await Until(() => session.Stage == Stage.NoPhone);
        Dispatcher.UIThread.RunJobs();
        var manual = window.FindControl<Control>("ManualCard")!;
        Assert.False(manual.IsVisible);
        var button = window.FindControl<Button>("ManualButton")!;
        Assert.Equal("Prefer installing manually?", button.Content);
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.True(manual.IsVisible);
        Assert.False(window.FindControl<Control>("StepsCard")!.IsVisible);
        await Task.Delay(300);
        Shoot(window, "Manual");
        window.OfferUpdate(new Version(9, 8, 7), "setup.exe");
        Assert.Equal("MicMate 9.8.7 is ready", window.FindControl<TextBlock>("UpdateTitle")!.Text);
        await Task.Delay(300);
        Shoot(window, "Update");
        await stop.CancelAsync();
        await run;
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
        Click(window, picker, picker.Bounds.Width - 15);
        await Until(() => headline.Text == "Installa MicMate");
        await Task.Delay(300);
        Shoot(window, "SetupItalian");
        window.Close();
        Assert.True(new Settings(path).Italian);
    }

    private static Settings English() =>
        new(Path.Combine(Path.GetTempPath(), $"micmate-{Guid.NewGuid():N}", "settings.json")) { Italian = false, Welcomed = true };

    private static void Click(Window window, Control control, double? x = null)
    {
        var spot = control.TranslatePoint(
            new Point(x ?? control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(spot, Avalonia.Input.MouseButton.Left);
        window.MouseUp(spot, Avalonia.Input.MouseButton.Left);
    }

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
