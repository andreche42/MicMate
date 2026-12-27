using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;

namespace MicMate.App;

/// <summary>Installs MicMate, or removes it when opened from Windows' list of apps.</summary>
public partial class SetupWindow : Window
{
    public const string UninstallTitle = "Remove MicMate";

    private readonly bool _uninstall;
    private bool _busy;
    private Action _next;

    public SetupWindow() : this(false)
    {
    }

    public SetupWindow(bool uninstall)
    {
        InitializeComponent();
        _uninstall = uninstall;
        _next = Run;
        Go.Click += (_, _) => _next();
        // Closing half way would leave the elevated copy working with nobody watching.
        Closing += (_, e) => e.Cancel = _busy;

        var clock = Stopwatch.StartNew();
        Mic.LevelSource = () => (float)Math.Pow(0.5 + 0.35 * Math.Sin(clock.Elapsed.TotalSeconds * (_busy ? 5 : 1.6)), 2);

        if (uninstall)
        {
            Title = UninstallTitle;
            StepsCard.IsVisible = false;
            Credits.Text = "The VB-CABLE virtual microphone stays installed, because other programs may be using it.";
            Show("Remove MicMate?", "You can install it again whenever you like.", "Remove");
        }
        else
        {
            Title = "Install MicMate";
            Show("Install MicMate", "Your Android phone becomes your PC's microphone.", "Install");
        }
    }

    private async void Run()
    {
        _busy = true;
        Go.IsEnabled = false;
        if (_uninstall)
        {
            Show("Removing MicMate…", "This only takes a moment.", "Remove");
        }
        else
        {
            Mark(0);
            Show("Installing…", "Accept what Windows asks, including the audio driver.", "Install");
        }

        var result = await Elevation.RunAsync(_uninstall ? "--remove" : "--install",
            step => Dispatcher.UIThread.Post(() => Mark(step)));
        _busy = false;
        Go.IsEnabled = true;
        Finish(result);
    }

    /// <summary>Shows how it ended.</summary>
    public void Finish(int result)
    {
        if (result is ExitCodes.Ok or ExitCodes.RestartNeeded) Mark(4);
        switch (result)
        {
            case ExitCodes.Ok when _uninstall:
                Mic.Look = MicLook.Muted;
                Show("MicMate has been removed", "Thanks for trying it.", "Close");
                _next = Close;
                break;
            case ExitCodes.Ok:
                Show("All set!", "Open MicMate and plug in your phone.", "Open MicMate");
                _next = OpenMicMate;
                break;
            case ExitCodes.RestartNeeded:
                Show("Just one restart left", "The virtual microphone will appear after you restart the PC.", "Restart now");
                _next = Restart;
                break;
            case ExitCodes.Declined:
                Mark(0);
                Show("MicMate needs your permission", "Try again and answer Yes when Windows asks.", "Try again");
                break;
            default:
                Mark(0);
                Show("Something went wrong", "Close MicMate if it's open and try again. If Windows asks about the audio driver, choose Install.", "Try again");
                break;
        }
    }

    private void Show(string headline, string detail, string button)
    {
        Headline.Text = headline;
        Detail.Text = detail;
        Go.Content = button;
    }

    /// <summary>Ticks the steps before <paramref name="current"/> and highlights that one.</summary>
    public void Mark(int current)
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

    private void OpenMicMate()
    {
        Process.Start(new ProcessStartInfo(Installer.InstalledExe) { UseShellExecute = true })?.Dispose();
        Close();
    }

    private static void Restart() =>
        Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 0") { UseShellExecute = false, CreateNoWindow = true })?.Dispose();
}
