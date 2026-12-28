using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using MicMate.Core;

namespace MicMate.App;

public partial class MainWindow : Window
{
    private string[] FirstTimeSteps =>
    [
        T("Connect the phone to the PC with a USB cable that carries data, not just power.",
          "Collega il telefono al PC con un cavo USB che passi anche i dati, non solo la carica."),
        T("On the phone, open Settings › About phone and tap “Build number” 7 times.",
          "Sul telefono apri Impostazioni › Info sul telefono e tocca 7 volte «Numero build»."),
        T("Search for “USB debugging” in Settings and turn it on.",
          "Cerca «Debug USB» nelle Impostazioni e attivalo."),
        T("When the phone asks “Allow USB debugging?”, check “Always allow” and tap Allow.",
          "Quando il telefono chiede «Consentire debug USB?», spunta «Consenti sempre» e tocca Consenti."),
    ];

    private string[] BlockedSteps =>
    [
        T("Keep the phone unlocked. If it asks to install MicMate, accept.",
          "Tieni il telefono sbloccato. Se chiede di installare MicMate, accetta."),
        T("On Xiaomi, Redmi and Poco, also turn on “Install via USB”, right below “USB debugging”.",
          "Su Xiaomi, Redmi e Poco attiva anche «Installa tramite USB», subito sotto «Debug USB»."),
        T("Then press Try again.", "Poi premi Riprova."),
    ];

    private const string ReleasePage = "https://github.com/andreche42/MicMate/releases/latest";
    private const string ApkLink = ReleasePage + "/download/MicMate.apk";

    private readonly PhoneSession _session;
    private readonly Settings _settings;
    private readonly DispatcherTimer _timer;
    private int? _driverResult;
    private long _volumeChangedAt = -1000;
    private bool _showingVolume;
    private bool _manual;
    private (Version Version, string Path)? _update;

    /// <summary>For the XAML previewer only.</summary>
    public MainWindow() : this(new PhoneSession(new Adb("adb"), "", 0, () => []), new Settings())
    {
    }

    public MainWindow(PhoneSession session, Settings settings)
    {
        InitializeComponent();
        this.FitOnOpen();
        _session = session;
        _settings = settings;
        Qr.Text = ApkLink;
        ManualButton.Click += (_, _) =>
        {
            _manual = !_manual;
            Refresh();
        };
        GitHubButton.Click += async (_, _) => await Launcher.LaunchUriAsync(new Uri(ReleasePage));
        UpdateButton.Click += (_, _) => InstallUpdate();
        if (!settings.Welcomed) Welcome();
        else if (settings.NewsSeen != App.Version) ShowNews();
        SettingsPage.Attach(session, settings);
        SettingsPage.Closed += () => ShowSettings(false);
        SettingsButton.Click += (_, _) => ShowSettings(true);
        settings.LanguageChanged += Refresh;

        Mic.LevelSource = () => _session.Level;
        Mic.Click += async (_, _) =>
        {
            if (_session.Stage == Stage.Connected) await _session.SendAsync(Command.Mute, _session.Muted ? 0 : 1);
        };
        RetryButton.Click += async (_, _) =>
        {
            if (_session.Stage == Stage.PcOutdated) await Launcher.LaunchUriAsync(new Uri(ReleasePage));
            else _session.Retry();
        };
        DriverButton.Click += async (_, _) => await InstallDriverAsync();
        Volume.ValueChanged += async (_, _) => await ChangeVolumeAsync();
        _session.PhoneSettingsChanged += () => Dispatcher.UIThread.Post(ShowVolume);
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty || e.Property == IsVisibleProperty) PauseMic();
        };
        // Coming back from the tray, the window stays where the user had left it.
        Opened += (_, _) => WindowStartupLocation = WindowStartupLocation.Manual;
        Closing += (_, e) =>
        {
            // Only the user's own click on the X: Windows shutting down must not be held up.
            if (e.IsProgrammatic || e.CloseReason != WindowCloseReason.WindowClosing) return;
            e.Cancel = true;
            if (settings.KnowsTray) Hide();
            else ExplainTray();
        };

        _session.StageChanged += _ => Dispatcher.UIThread.Post(Refresh);
        // Muting from the phone changes no stage, so look for it now and then.
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) => RefreshMute());
        Closed += (_, _) =>
        {
            _timer.Stop();
            settings.LanguageChanged -= Refresh;
            settings.Save();
        };

        DriverCard.IsVisible = OperatingSystem.IsWindows() && !VirtualMic.IsInstalled;
        Refresh();
    }

    private string T(string english, string italian) => _settings.T(english, italian);

    /// <summary>Offers a version that has already been downloaded.</summary>
    public void OfferUpdate(Version version, string path)
    {
        _update = (version, path);
        UpdateCard.IsVisible = true;
        Refresh();
    }

    /// <summary>The version that <see cref="InstallUpdate"/> would install, if there is one.</summary>
    public Version? ReadyUpdate => _update?.Version;

    /// <summary>Asks the program to end, which closing the window doesn't do.</summary>
    public event Action? QuitRequested;

    /// <summary>Brings the window back from the tray, or in front of the others.</summary>
    public void ShowUp()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void ShowNews() => Dialog.Open(
        T($"What's new in MicMate {App.Version}", $"Novità di MicMate {App.Version}"),
        News.Read(_settings.Italian),
        T("Got it", "Ho capito"), () =>
        {
            _settings.NewsSeen = App.Version;
            _settings.Save();
        });

    private void ExplainTray()
    {
        void Learned()
        {
            _settings.KnowsTray = true;
            _settings.Save();
        }

        Dialog.Open(
            T("MicMate keeps working", "MicMate resta attivo"),
            [
                new(T("When you close the window, MicMate stays in the background and your microphone keeps working.",
                    "Quando chiudi la finestra, MicMate resta in background e il microfono continua a funzionare.")),
                new(T("Its icon is next to the Windows clock, sometimes behind the small arrow. Click it to open MicMate, or right-click to quit.",
                    "L'icona è vicino all'orologio di Windows, a volte dietro la freccetta. Cliccala per aprire MicMate, o usa il tasto destro per uscire.")),
            ],
            T("Got it", "Ho capito"), () =>
            {
                Learned();
                Hide();
            },
            T("Quit", "Esci"), () =>
            {
                Learned();
                QuitRequested?.Invoke();
            });
    }

    /// <summary>Hands over to the new version's installer, which opens MicMate again when it is done.</summary>
    public void InstallUpdate()
    {
        Process.Start(new ProcessStartInfo(_update!.Value.Path, SetupWindow.UpdateArgument) { UseShellExecute = true })?.Dispose();
        QuitRequested?.Invoke();
    }

    private void Welcome()
    {
        Home.IsVisible = false;
        WelcomePage.IsVisible = true;
        WelcomePage.Attach(_settings);
        WelcomePage.Finished += () =>
        {
            _settings.Welcomed = true;
            _settings.NewsSeen = App.Version; // all of it is new to a new user
            _settings.Save();
            WelcomePage.IsVisible = false;
            Home.IsVisible = true;
        };
    }

    private void ShowSettings(bool show)
    {
        SettingsPage.IsVisible = show;
        Home.IsVisible = !show;
        PauseMic();
        if (show) SettingsPage.Refresh();
        else _settings.Save();
    }

    /// <summary>Nothing needs to move while nobody can see it.</summary>
    private void PauseMic() => Mic.Paused = !IsVisible || WindowState == WindowState.Minimized || SettingsPage.IsVisible;

    public void Refresh()
    {
        AutomationProperties.SetName(SettingsButton, T("Settings", "Impostazioni"));
        var stage = _session.Stage;
        var connected = stage == Stage.Connected;
        if (connected && _session.Phone is { } phone) (Application.Current as App)?.UsePhoneColor(phone.SeedColor);

        (Headline.Text, Detail.Text) = stage switch
        {
            Stage.Starting => (
                T("One moment…", "Un attimo…"),
                T("Getting the connection ready.", "Sto preparando il collegamento.")),
            Stage.NoPhone => (
                T("Connect your phone", "Collega il telefono"),
                T("The first time, follow these steps.\nAfter that, just plug in the cable.",
                  "La prima volta servono questi passaggi.\nPoi basterà il cavo.")),
            Stage.Unauthorized => (
                T("Check your phone", "Guarda il telefono"),
                T("Check “Always allow from this computer” and tap Allow.",
                  "Spunta «Consenti sempre da questo computer» e tocca Consenti.")),
            Stage.Installing => (
                T("Installing the app", "Installo l'app"),
                T("Keep the phone unlocked. If it asks to confirm, accept.",
                  "Tieni il telefono sbloccato. Se chiede conferma, accetta.")),
            Stage.InstallBlocked => (
                T("Your phone blocked the installation", "Il telefono ha bloccato l'installazione"),
                T("You can fix it on the phone in a few taps.", "Si risolve dal telefono, in pochi tocchi.")),
            Stage.InstallFailed => (
                T("Installation failed", "Installazione non riuscita"),
                T("Check that the phone has free space and runs Android 8 or later.",
                  "Controlla che il telefono abbia spazio libero e Android 8 o successivo.")),
            Stage.WaitingForApp => (
                T("Open MicMate on your phone", "Apri MicMate sul telefono"),
                T("Unlock the phone and allow the microphone.", "Sblocca il telefono e consenti l'uso del microfono.")),
            Stage.PcOutdated => (
                T("Update MicMate on this PC", "Aggiorna MicMate su questo PC"),
                T("The app on your phone is newer. Download the latest version for Windows from GitHub.",
                  "L'app sul telefono è più recente. Scarica l'ultima versione per Windows da GitHub.")),
            Stage.AdbFailed => (
                T("The USB connection failed", "Collegamento USB non riuscito"),
                T("Unplug the cable and plug it back in. If that doesn't help, restart MicMate.",
                  "Stacca e ricollega il cavo. Se non basta, riavvia MicMate.")),
            _ => ("", ""),
        };
        VolumeTitle.Text = T("Microphone volume", "Volume del microfono");
        UseTitle.Text = T("Use it in Discord and games", "Usalo in Discord e nei giochi");
        UseText.Text = T("In the audio settings, choose this microphone:",
            "Nelle impostazioni audio scegli questo microfono:");
        RefreshDriverCard();
        UpdateTitle.Text = T($"MicMate {_update?.Version} is ready", $"MicMate {_update?.Version} è pronto");
        UpdateText.Text = T("It only takes a moment, and your phone gets updated too.", "Ci vuole un attimo e si aggiorna anche il telefono.");
        UpdateButton.Content = T("Update now", "Aggiorna ora");

        RetryButton.IsVisible = stage is Stage.InstallBlocked or Stage.InstallFailed or Stage.WaitingForApp or Stage.PcOutdated;
        RetryButton.Content = stage switch
        {
            Stage.WaitingForApp => T("Open the app on the phone", "Apri l'app sul telefono"),
            Stage.PcOutdated => T("Open GitHub", "Apri GitHub"),
            _ => T("Try again", "Riprova"),
        };
        // Installing by hand is offered wherever the automatic way has not worked yet.
        var needsApp = stage is Stage.NoPhone or Stage.InstallBlocked or Stage.InstallFailed;
        ManualButton.IsVisible = needsApp;
        ManualButton.Content = _manual
            ? T("Back to the automatic install", "Torna all'installazione automatica")
            : T("Prefer installing manually?", "Preferisci installarla a mano?");
        ManualCard.IsVisible = needsApp && _manual;
        ManualTitle.Text = T("Install the Android app yourself", "Installa tu l'app Android");
        ManualText.Text = T(
            "Scan the code with your phone to download MicMate.apk, then open it and allow the install. " +
            "The app then shows you how to turn on USB debugging, which carries your voice through the cable.",
            "Inquadra il codice con il telefono per scaricare MicMate.apk, poi aprilo e consenti l'installazione. " +
            "L'app ti mostra poi come attivare il Debug USB, che porta la tua voce attraverso il cavo.");
        GitHubButton.Content = T("Open GitHub", "Apri GitHub");
        StepsCard.IsVisible = !_manual && stage is (Stage.NoPhone or Stage.InstallBlocked);
        if (StepsCard.IsVisible) ShowSteps(stage == Stage.NoPhone ? FirstTimeSteps : BlockedSteps);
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
        var name = _session.Phone?.DeviceName;
        (Headline.Text, Detail.Text) = _session.Muted
            ? (T("Microphone off", "Microfono spento"),
               T("Click the microphone to turn it back on.", "Clicca il microfono per riaccenderlo."))
            : (T("I can hear you!", "Ti sento!"),
               T($"{name} is connected.\nYou can turn the phone's screen off.",
                 $"{name} è collegato.\nPuoi spegnere lo schermo del telefono."));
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

    private async Task ChangeVolumeAsync()
    {
        VolumeLabel.Text = $"{Volume.Value:0}%";
        if (_showingVolume) return;
        _volumeChangedAt = Environment.TickCount64;
        await _session.SendAsync(Command.Volume, (int)Volume.Value);
    }

    /// <summary>Follows the phone, except while the user drags: its answers lag a little behind.</summary>
    private void ShowVolume()
    {
        if (_session.PhoneSettings is not { } phone || Environment.TickCount64 - _volumeChangedAt < 500) return;
        _showingVolume = true;
        Volume.Value = phone.Volume;
        _showingVolume = false;
    }

    private async Task InstallDriverAsync()
    {
        if (!OperatingSystem.IsWindows()) return;
        DriverButton.IsEnabled = false;
        _driverResult = await Elevation.RunAsync("--install-driver");
        DriverButton.IsEnabled = true;
        if (_driverResult == ExitCodes.Ok)
        {
            DriverCard.IsVisible = false;
            _session.ReopenOutputs();
        }
        RefreshDriverCard();
    }

    private void RefreshDriverCard()
    {
        DriverButton.Content = T("Install", "Installa");
        DriverButton.IsVisible = _driverResult != ExitCodes.RestartNeeded;
        (DriverTitle.Text, DriverText.Text) = _driverResult switch
        {
            ExitCodes.RestartNeeded => (
                T("Restart your PC", "Riavvia il PC"),
                T("The virtual microphone is installed and will appear after a restart.",
                  "Il microfono virtuale è installato e comparirà dopo il riavvio.")),
            null or ExitCodes.Ok => (
                T("The virtual microphone is missing", "Manca il microfono virtuale"),
                T("It makes your phone show up as a microphone in Discord and games. You only need to install it once.",
                  "Fa comparire il telefono come microfono in Discord e nei giochi. Si installa una volta sola.")),
            _ => (
                T("The virtual microphone is missing", "Manca il microfono virtuale"),
                T("The installation failed. Try again and accept the Windows prompts.",
                  "Non sono riuscito a installarlo. Riprova e accetta le richieste di Windows.")),
        };
    }
}
