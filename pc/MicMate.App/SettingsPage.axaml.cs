using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using MicMate.Core;

namespace MicMate.App;

public partial class SettingsPage : UserControl
{
    private PhoneSession _session = null!;
    private Settings _settings = null!;

    // Filling in the controls raises the same events as the user's clicks.
    private bool _filling;

    public SettingsPage() => InitializeComponent();

    public event Action? Closed;

    private sealed record Choice<T>(T Value, string Label)
    {
        public override string ToString() => Label;
    }

    public void Attach(PhoneSession session, Settings settings)
    {
        _session = session;
        _settings = settings;
        Language.Settings = settings;

        Back.Click += (_, _) => Closed?.Invoke();
        settings.LanguageChanged += Refresh;
        session.PhoneSettingsChanged += () => Dispatcher.UIThread.Post(Refresh);
        session.StageChanged += _ => Dispatcher.UIThread.Post(Refresh);

        // The phone answers each change with its new settings, and that is what is then shown.
        Mics.SelectionChanged += (_, _) =>
        {
            if (Mics.SelectedItem is Choice<int> mic) Send(Command.UseMic, mic.Value);
        };
        Noise.IsCheckedChanged += (_, _) => Send(Command.ReduceNoise, Noise.IsChecked == true ? 1 : 0);
        Echo.IsCheckedChanged += (_, _) => Send(Command.CancelEcho, Echo.IsChecked == true ? 1 : 0);
        AutoVolume.IsCheckedChanged += (_, _) => Send(Command.AutoVolume, AutoVolume.IsChecked == true ? 1 : 0);

        Outputs.SelectionChanged += (_, _) =>
        {
            if (_filling || Outputs.SelectedItem is not Choice<string?> output) return;
            _settings.OutputId = output.Value;
            _session.ReopenOutputs();
        };
        Hear.IsCheckedChanged += (_, _) =>
        {
            if (_filling) return;
            _settings.HearYourself = Hear.IsChecked == true;
            _session.ReopenOutputs();
        };
        Updates.IsCheckedChanged += (_, _) =>
        {
            if (!_filling) _settings.AutoUpdate = Updates.IsChecked == true;
        };
        Startup.IsCheckedChanged += (_, _) =>
        {
            if (!_filling && OperatingSystem.IsWindows()) StartWithWindows.IsOn = Startup.IsChecked == true;
        };
    }

    private void ShowSwitch(CheckBox control, TextBlock text, bool? value, string description)
    {
        control.IsEnabled = value is not null;
        control.IsChecked = value == true;
        text.Text = value is null
            ? _settings.T("Not available on this phone.", "Questo telefono non lo offre.")
            : description;
    }

    private async void Send(Command command, int value)
    {
        if (!_filling) await _session.SendAsync(command, value);
    }

    public void Refresh()
    {
        if (!IsVisible) return;
        string T(string english, string italian) => _settings.T(english, italian);

        _filling = true;
        Heading.Text = T("Settings", "Impostazioni");
        AutomationProperties.SetName(Back, T("Back", "Indietro"));

        PhoneTitle.Text = T("Phone microphone", "Microfono del telefono");
        PhoneMissing.Text = T("Connect the phone to change these settings.",
            "Collega il telefono per cambiare queste impostazioni.");
        AutomationProperties.SetName(Mics, PhoneTitle.Text);
        NoiseTitle.Text = T("Reduce noise", "Riduci il rumore");
        EchoTitle.Text = T("Cancel echo", "Elimina l'eco");
        AutoVolumeTitle.Text = T("Automatic volume", "Volume automatico");
        var phone = _session.Stage == Stage.Connected ? _session.PhoneSettings : null;
        PhoneMissing.IsVisible = phone is null;
        PhoneOptions.IsVisible = phone is not null;
        if (phone is not null)
        {
            var mics = phone.Mics.Select(m => new Choice<int>(m.Id, MicName(m))).ToList();
            Mics.ItemsSource = mics;
            Mics.SelectedItem = mics.Find(m => m.Value == phone.Mic);
            ShowSwitch(Noise, NoiseText, phone.ReduceNoise,
                T("Reduces fan noise, keyboard sounds and hiss.", "Attenua ventole, tastiera e fruscio."));
            ShowSwitch(Echo, EchoText, phone.CancelEcho,
                T("Useful when your PC plays sound through speakers.", "Per quando usi le casse invece delle cuffie."));
            ShowSwitch(AutoVolume, AutoVolumeText, phone.AutoVolume,
                T("Keeps your voice at a steady level.", "Mantiene la voce a un livello costante."));
        }

        OutputTitle.Text = T("Send your voice to", "Manda la voce a");
        AutomationProperties.SetName(Outputs, OutputTitle.Text);
        var outputs = new List<Choice<string?>>
        {
            new(null, T("Virtual microphone (recommended)", "Microfono virtuale (consigliato)")),
        };
        if (OperatingSystem.IsWindows())
            outputs.AddRange(WindowsOutput.List().Select(d => new Choice<string?>(d.Id, d.Name)));
        Outputs.ItemsSource = outputs;
        Outputs.SelectedItem = outputs.Find(o => o.Value == _settings.OutputId) ?? outputs[0];
        HearTitle.Text = T("Hear yourself", "Ascoltati");
        HearText.Text = T("Plays your voice on this PC too. Use headphones to avoid echo. If you share your screen with sound, it will be in there too.",
            "Fa sentire la tua voce anche su questo PC. Usa le cuffie, o farà eco. Se condividi lo schermo con l'audio, si sentirà anche lì.");
        Hear.IsChecked = _settings.HearYourself;

        StartupTitle.Text = T("Start with Windows", "Avvia con Windows");
        StartupText.Text = T("Opens minimized, ready for the cable.", "Si apre ridotto a icona, pronto per il cavo.");
        Startup.IsChecked = OperatingSystem.IsWindows() && StartWithWindows.IsOn;

        UpdatesTitle.Text = T("Automatic updates", "Aggiornamenti automatici");
        UpdatesText.Text = T("Downloads new versions from GitHub and tells you when they're ready.",
            "Scarica le nuove versioni da GitHub e ti avvisa quando sono pronte.");
        Updates.IsChecked = _settings.AutoUpdate;

        LanguageTitle.Text = T("Language", "Lingua");
        About.Text = $"MicMate {typeof(App).Assembly.GetName().Version!.ToString(3)} · AGPL-3.0\ngithub.com/andreche42/MicMate";
        _filling = false;
    }

    private string MicName(PhoneMic mic)
    {
        var kind = mic.Kind switch
        {
            "auto" => _settings.T("Automatic", "Automatico"),
            "bottom" => _settings.T("Bottom microphone", "Microfono in basso"),
            "back" => _settings.T("Back microphone", "Microfono sul retro"),
            "wired" => _settings.T("Wired headset", "Cuffie con filo"),
            "usb" => _settings.T("USB microphone", "Microfono USB"),
            _ => _settings.T("Phone microphone", "Microfono del telefono"),
        };
        return mic.Name.Length > 0 ? $"{kind} ({mic.Name})" : kind;
    }
}
