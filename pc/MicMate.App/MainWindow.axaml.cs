using Avalonia;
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
        T("When the phone asks “Allow USB debugging?”, tick “Always allow” and tap Allow.",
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

    private readonly PhoneSession _session;
    private readonly Settings _settings;
    private readonly DispatcherTimer _timer;
    private int? _driverResult;

    /// <summary>For the XAML previewer only.</summary>
    public MainWindow() : this(new PhoneSession(new Adb("adb"), "", 0, () => null), new Settings())
    {
    }

    public MainWindow(PhoneSession session, Settings settings)
    {
        InitializeComponent();
        _session = session;
        _settings = settings;
        Language.Settings = settings;
        settings.LanguageChanged += Refresh;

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
        Closed += (_, _) =>
        {
            _timer.Stop();
            settings.LanguageChanged -= Refresh;
            settings.Save();
        };

        DriverCard.IsVisible = OperatingSystem.IsWindows() && !VirtualMic.IsInstalled;
        Volume.Value = settings.Volume;
        UpdateVolume();
        Refresh();
    }

    private string T(string english, string italian) => _settings.T(english, italian);

    public void Refresh()
    {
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
                T("The first time takes these steps.\nAfter that, just plug in the cable.",
                  "La prima volta servono questi passaggi.\nPoi basterà il cavo.")),
            Stage.Unauthorized => (
                T("Check your phone", "Guarda il telefono"),
                T("Tick “Always allow from this computer” and tap Allow.",
                  "Spunta «Consenti sempre da questo computer» e tocca Consenti.")),
            Stage.Installing => (
                T("Installing the app", "Installo l'app"),
                T("Keep the phone unlocked. If it asks to confirm, accept.",
                  "Tieni il telefono sbloccato. Se chiede conferma, accetta.")),
            Stage.InstallBlocked => (
                T("Your phone blocked the install", "Il telefono ha bloccato l'installazione"),
                T("You can fix it on the phone in a few taps.", "Si risolve dal telefono, in pochi tocchi.")),
            Stage.InstallFailed => (
                T("The install didn't work", "Installazione non riuscita"),
                T("Check that the phone has free space and runs Android 8 or later.",
                  "Controlla che il telefono abbia spazio libero e Android 8 o successivo.")),
            Stage.WaitingForApp => (
                T("Open MicMate on your phone", "Apri MicMate sul telefono"),
                T("Unlock the phone and allow the microphone.", "Sblocca il telefono e consenti l'uso del microfono.")),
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

        RetryButton.IsVisible = stage is Stage.InstallBlocked or Stage.InstallFailed or Stage.WaitingForApp;
        RetryButton.Content = stage == Stage.WaitingForApp
            ? T("Open the app on the phone", "Apri l'app sul telefono")
            : T("Try again", "Riprova");
        StepsCard.IsVisible = stage is Stage.NoPhone or Stage.InstallBlocked;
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

    private void UpdateVolume()
    {
        _settings.Volume = Volume.Value;
        _session.Gain = (float)(Volume.Value / 100);
        VolumeLabel.Text = $"{Volume.Value:0}%";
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
            _session.Reconnect();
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
                T("It makes your phone show up as a microphone in Discord and games. You only install it once.",
                  "Fa comparire il telefono come microfono in Discord e nei giochi. Si installa una volta sola.")),
            _ => (
                T("The virtual microphone is missing", "Manca il microfono virtuale"),
                T("It couldn't be installed. Try again and accept what Windows asks.",
                  "Non sono riuscito a installarlo. Riprova e accetta le richieste di Windows.")),
        };
    }
}
