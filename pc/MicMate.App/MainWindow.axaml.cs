using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using MicMate.Core;

namespace MicMate.App;

public partial class MainWindow : Window
{
    private static readonly string[] FirstTimeSteps =
    [
        "Connect the phone to the PC with a USB cable that carries data, not just power.",
        "On the phone, open Settings › About phone and tap “Build number” 7 times.",
        "Search for “USB debugging” in Settings and turn it on.",
        "When the phone asks “Allow USB debugging?”, tick “Always allow” and tap Allow.",
    ];

    private static readonly string[] XiaomiSteps =
    [
        "Keep the phone unlocked. If it asks to install MicMate, accept.",
        "On Xiaomi, Redmi and Poco, also turn on “Install via USB”, right below “USB debugging”.",
        "Then press Try again.",
    ];

    private readonly PhoneSession _session;
    private readonly DispatcherTimer _timer;

    /// <summary>For the XAML previewer only.</summary>
    public MainWindow() : this(new PhoneSession(new Adb("adb"), "", 0, () => null))
    {
    }

    public MainWindow(PhoneSession session)
    {
        InitializeComponent();
        _session = session;

        Mic.LevelSource = () => _session.Level;
        Mic.Click += async (_, _) =>
        {
            if (_session.Stage == Stage.Connected) await _session.SetMutedAsync(!_session.Muted);
        };
        RetryButton.Click += (_, _) => _session.Retry();
        DriverButton.Click += async (_, _) => await InstallDriverAsync();
        Volume.ValueChanged += (_, _) => UpdateVolume();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty) Mic.Paused = WindowState == WindowState.Minimized;
        };

        _session.StageChanged += _ => Dispatcher.UIThread.Post(Refresh);
        // Muting from the phone changes no stage, so look for it now and then.
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) => RefreshMute());
        Closed += (_, _) => _timer.Stop();

        DriverCard.IsVisible = OperatingSystem.IsWindows() && !VirtualMic.IsInstalled;
        UpdateVolume();
        Refresh();
    }

    public void Refresh()
    {
        var stage = _session.Stage;
        var connected = stage == Stage.Connected;
        if (connected && _session.Phone is { } phone) (Application.Current as App)?.UsePhoneColor(phone.SeedColor);

        (Headline.Text, Detail.Text) = stage switch
        {
            Stage.Starting => ("One moment…", "Getting the connection ready."),
            Stage.NoPhone => ("Connect your phone", "The first time takes these steps.\nAfter that, just plug in the cable."),
            Stage.Unauthorized => ("Check your phone", "Tick “Always allow from this computer” and tap Allow."),
            Stage.Installing => ("Installing the app", "Keep the phone unlocked. If it asks to confirm, accept."),
            Stage.InstallBlocked => ("Your phone blocked the install", "You can fix it on the phone in a few taps."),
            Stage.InstallFailed => ("The install didn't work", "Check that the phone has free space and runs Android 8 or later."),
            Stage.WaitingForApp => ("Open MicMate on your phone", "Unlock the phone and allow the microphone."),
            Stage.AdbFailed => ("The USB connection failed", "Unplug the cable and plug it back in. If that doesn't help, restart MicMate."),
            _ => ("", ""),
        };

        RetryButton.IsVisible = stage is Stage.InstallBlocked or Stage.InstallFailed or Stage.WaitingForApp;
        RetryButton.Content = stage == Stage.WaitingForApp ? "Open the app on the phone" : "Try again";
        StepsCard.IsVisible = stage is Stage.NoPhone or Stage.InstallBlocked;
        if (StepsCard.IsVisible) ShowSteps(stage == Stage.NoPhone ? FirstTimeSteps : XiaomiSteps);
        VolumeCard.IsVisible = UseCard.IsVisible = connected;
        RefreshMute();
    }

    private void RefreshMute()
    {
        if (_session.Stage != Stage.Connected)
        {
            Mic.Look = MicLook.Waiting;
            return;
        }
        Mic.Look = _session.Muted ? MicLook.Muted : MicLook.Live;
        Headline.Text = _session.Muted ? "Microphone off" : "I can hear you!";
        var name = _session.Phone?.DeviceName;
        Detail.Text = _session.Muted
            ? "Click the microphone to turn it back on."
            : $"{name} is connected.\nYou can turn the phone's screen off.";
    }

    private void ShowSteps(string[] steps)
    {
        Steps.Children.Clear();
        for (var i = 0; i < steps.Length; i++)
        {
            var text = new TextBlock { Classes = { "body" }, Text = steps[i], Margin = new Thickness(14, 3, 0, 0) };
            Grid.SetColumn(text, 1);
            Steps.Children.Add(new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                Children =
                {
                    new Border { Classes = { "badge" }, Child = new TextBlock { Text = $"{i + 1}" } },
                    text,
                },
            });
        }
    }

    private void UpdateVolume()
    {
        _session.Gain = (float)(Volume.Value / 100);
        VolumeLabel.Text = $"{Volume.Value:0}%";
    }

    private async Task InstallDriverAsync()
    {
        if (!OperatingSystem.IsWindows()) return;
        DriverButton.IsEnabled = false;
        var result = await Elevation.RunAsync("--install-driver");
        DriverButton.IsEnabled = true;
        switch (result)
        {
            case ExitCodes.Ok:
                DriverCard.IsVisible = false;
                _session.Reconnect();
                break;
            case ExitCodes.RestartNeeded:
                DriverTitle.Text = "Restart your PC";
                DriverText.Text = "The virtual microphone is installed and will appear after a restart.";
                DriverButton.IsVisible = false;
                break;
            default:
                DriverText.Text = "It couldn't be installed. Try again and accept what Windows asks.";
                break;
        }
    }
}
