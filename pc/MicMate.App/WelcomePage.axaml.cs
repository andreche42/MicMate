using Avalonia.Controls;

namespace MicMate.App;

/// <summary>Shown the first time: language, which microphone to pick elsewhere, and starting with Windows.</summary>
public partial class WelcomePage : UserControl
{
    private const int LastPage = 2;
    private Settings _settings = null!;
    private int _page;

    public WelcomePage() => InitializeComponent();

    public event Action? Finished;

    public void Attach(Settings settings)
    {
        _settings = settings;
        Language.Settings = settings;
        settings.LanguageChanged += Refresh;
        Mic.LevelSource = () => (float)Math.Pow(0.5 + 0.35 * Math.Sin(Environment.TickCount64 / 600.0), 2);
        Startup.IsChecked = OperatingSystem.IsWindows() && StartWithWindows.IsOn;
        Startup.IsCheckedChanged += (_, _) =>
        {
            if (OperatingSystem.IsWindows()) StartWithWindows.IsOn = Startup.IsChecked == true;
        };
        Back.Click += (_, _) => Show(_page - 1);
        Next.Click += (_, _) =>
        {
            if (_page < LastPage) Show(_page + 1);
            else Finish();
        };
        Refresh();
    }

    private void Finish()
    {
        _settings.LanguageChanged -= Refresh;
        Mic.Paused = true;
        Finished?.Invoke();
    }

    private void Show(int page)
    {
        _page = page;
        Refresh();
    }

    private void Refresh()
    {
        string T(string english, string italian) => _settings.T(english, italian);

        (Headline.Text, Detail.Text) = _page switch
        {
            0 => (
                T("Welcome to MicMate", "Benvenuto in MicMate"),
                T("Your Android phone becomes your PC's microphone. Which language do you prefer?",
                  "Il tuo telefono Android diventa il microfono del PC. Che lingua preferisci?")),
            1 => (
                T("Choose MicMate in your apps", "Scegli MicMate nelle tue app"),
                T("Discord, games and other apps see your phone as another microphone. Select it in their audio settings.",
                  "Discord, i giochi e le altre app vedono il telefono come un microfono in più. Sceglilo nelle loro impostazioni audio.")),
            _ => (
                T("Start automatically?", "Sempre pronto?"),
                T("You can change this and everything else later in Settings.",
                  "Potrai cambiare questa e tutte le altre scelte nelle Impostazioni.")),
        };
        MicLabel.Text = T("The microphone to choose", "Il microfono da scegliere");
        StartupTitle.Text = T("Start with Windows", "Avvia con Windows");
        StartupText.Text = T("Starts in the background, ready for the cable.", "Parte in background, pronto per il cavo.");
        Back.Content = T("Back", "Indietro");
        Next.Content = _page == LastPage ? T("Connect your phone", "Collega il telefono") : T("Next", "Avanti");

        Language.IsVisible = _page == 0;
        MicCard.IsVisible = _page == 1;
        StartupCard.IsVisible = _page == 2;
        Back.IsVisible = _page > 0;
        for (var i = 0; i < Dots.Children.Count; i++) Dots.Children[i].Classes.Set("current", i == _page);
    }
}
