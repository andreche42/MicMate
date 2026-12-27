using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;

namespace MicMate.App;

public enum SetupStage { Ready, Working, Done, RestartNeeded, Declined, Failed }

/// <summary>Installs MicMate, or removes it when opened from Windows' list of apps.</summary>
public partial class SetupWindow : Window
{
    /// <summary>Given by a running MicMate that wants to be replaced: install at once, then open it again.</summary>
    public const string UpdateArgument = "--update";

    private readonly Settings _settings;
    private readonly bool _uninstall;
    private readonly bool _update;
    private SetupStage _stage;

    /// <summary>For the XAML previewer only.</summary>
    public SetupWindow() : this(new Settings(), false)
    {
    }

    public SetupWindow(Settings settings, bool uninstall, bool update = false)
    {
        InitializeComponent();
        this.FitOnOpen();
        _settings = settings;
        _uninstall = uninstall;
        _update = update;
        Language.Settings = settings;
        settings.LanguageChanged += Refresh;
        Closed += (_, _) => settings.LanguageChanged -= Refresh;
        // Closing half way would leave the elevated copy working with nobody watching.
        Closing += (_, e) => e.Cancel = _stage == SetupStage.Working;
        Go.Click += async (_, _) => await GoAsync();

        var clock = Stopwatch.StartNew();
        Mic.LevelSource = () =>
        {
            var speed = _stage == SetupStage.Working ? 5 : 1.6;
            return (float)Math.Pow(0.5 + 0.35 * Math.Sin(clock.Elapsed.TotalSeconds * speed), 2);
        };
        StepsCard.IsVisible = !uninstall;
        Refresh();
        if (update) Opened += async (_, _) => await GoAsync();
    }

    public SetupStage Stage
    {
        get => _stage;
        set
        {
            _stage = value;
            Mark(value is SetupStage.Done or SetupStage.RestartNeeded ? 4 : 0);
            Refresh();
        }
    }

    private async Task GoAsync()
    {
        switch (_stage)
        {
            case SetupStage.Done:
                if (!_uninstall)
                    Process.Start(new ProcessStartInfo(Installer.InstalledExe) { UseShellExecute = true })?.Dispose();
                Close();
                return;
            case SetupStage.RestartNeeded:
                Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 0") { CreateNoWindow = true })?.Dispose();
                return;
        }

        Stage = SetupStage.Working;
        var result = await Elevation.RunAsync(_uninstall ? "--remove" : "--install",
            step => Dispatcher.UIThread.Post(() =>
            {
                if (_stage == SetupStage.Working) Mark(step);
            }));
        Stage = result switch
        {
            ExitCodes.Ok => SetupStage.Done,
            ExitCodes.RestartNeeded => SetupStage.RestartNeeded,
            ExitCodes.Declined => SetupStage.Declined,
            _ => SetupStage.Failed,
        };
        if (_update && Stage == SetupStage.Done) await GoAsync();
    }

    private void Refresh()
    {
        string T(string english, string italian) => _settings.T(english, italian);

        Title = _uninstall ? T("Remove MicMate", "Rimuovi MicMate") : T("Install MicMate", "Installa MicMate");
        Step1.Text = T("MicMate and USB support", "MicMate e collegamento USB");
        Step2.Text = T("Virtual microphone", "Microfono virtuale");
        Step3.Text = T("Desktop shortcut", "Icona sul desktop");
        Credits.Text = _uninstall
            ? T("The VB-CABLE virtual microphone stays installed, because other programs may be using it.",
                "Il microfono virtuale VB-CABLE resta installato, perché potrebbero usarlo altri programmi.")
            : T("The origin of VB-CABLE: www.vb-cable.com. VB-CABLE is a donationware, all participations are welcome.",
                "Origine di VB-CABLE: www.vb-cable.com. VB-CABLE è donationware: ogni contributo è benvenuto.");

        (Headline.Text, Detail.Text, Go.Content) = (_stage, _uninstall) switch
        {
            (SetupStage.Ready, false) => (
                T("Install MicMate", "Installa MicMate"),
                T("Your Android phone becomes your PC's microphone.", "Il tuo telefono Android diventa il microfono del PC."),
                T("Install", "Installa")),
            (SetupStage.Ready, true) => (
                T("Remove MicMate?", "Rimuovere MicMate?"),
                T("You can install it again whenever you like.", "Potrai reinstallarlo quando vuoi."),
                T("Remove", "Rimuovi")),
            (SetupStage.Working, false) => (
                _update ? T("Updating…", "Aggiorno…") : T("Installing…", "Installo…"),
                T("Accept the Windows prompts, including the one for the audio driver.",
                  "Accetta le richieste di Windows, anche quella per il driver audio."),
                T("Install", "Installa")),
            (SetupStage.Working, true) => (
                T("Removing MicMate…", "Rimuovo MicMate…"),
                T("This only takes a moment.", "Ci vuole un attimo."),
                T("Remove", "Rimuovi")),
            (SetupStage.Done, false) => (
                T("All set!", "Tutto pronto!"),
                T("Open MicMate and plug in your phone.", "Apri MicMate e collega il telefono con il cavo."),
                T("Open MicMate", "Apri MicMate")),
            (SetupStage.Done, true) => (
                T("MicMate has been removed", "MicMate è stato rimosso"),
                T("Thanks for trying it.", "Grazie per averlo provato."),
                T("Close", "Chiudi")),
            (SetupStage.RestartNeeded, _) => (
                T("Restart to finish", "Manca solo un riavvio"),
                T("The virtual microphone will appear after you restart the PC.",
                  "Il microfono virtuale comparirà dopo aver riavviato il PC."),
                T("Restart now", "Riavvia ora")),
            (SetupStage.Declined, _) => (
                T("MicMate needs your permission", "Serve il tuo permesso"),
                T("Try again and choose Yes when Windows asks.", "Riprova e rispondi Sì alla richiesta di Windows."),
                T("Try again", "Riprova")),
            _ => (
                T("Something went wrong", "Qualcosa è andato storto"),
                T("Close MicMate if it's open and try again. If Windows asks about the audio driver, choose Install.",
                  "Chiudi MicMate se è aperto e riprova. Se Windows chiede del driver audio, scegli Installa."),
                T("Try again", "Riprova")),
        };
        Go.IsEnabled = _stage != SetupStage.Working;
        Mic.Look = _uninstall && _stage == SetupStage.Done ? MicLook.Muted : MicLook.Live;
    }

    /// <summary>Ticks the steps before <paramref name="current"/> and highlights that one.</summary>
    private void Mark(int current)
    {
        var badges = new[] { Badge1, Badge2, Badge3 };
        for (var i = 0; i < badges.Length; i++)
        {
            var number = i + 1;
            badges[i].Classes.Set("done", number < current);
            badges[i].Classes.Set("active", number == current);
            ((TextBlock)badges[i].Child!).Text = number < current ? "✓" : $"{number}";
        }
    }
}
