using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using MicMate.Core;

namespace MicMate.App;

/// <summary>The icon next to the Windows clock, which keeps MicMate at hand while its window is closed.</summary>
public sealed class Tray : IDisposable
{
    private readonly PhoneSession _session;
    private readonly Settings _settings;
    private readonly MainWindow _window;
    private readonly DispatcherTimer _timer;
    private readonly TrayIcon _icon;
    private readonly NativeMenuItem _open = new();
    private readonly NativeMenuItem _mute = new();
    private readonly NativeMenuItem _update = new();
    private readonly NativeMenuItem _quit = new();
    private (Stage, bool Muted, Version? Update, bool Italian)? _shown;

    public Tray(PhoneSession session, Settings settings, MainWindow window, Action quit)
    {
        _session = session;
        _settings = settings;
        _window = window;
        _open.Click += (_, _) => window.ShowUp();
        _mute.Click += async (_, _) => await session.SendAsync(Command.Mute, session.Muted ? 0 : 1);
        _update.Click += (_, _) => window.InstallUpdate();
        _quit.Click += (_, _) => quit();
        _icon = new TrayIcon { Menu = [_open, _mute, _update, new NativeMenuItemSeparator(), _quit] };
        _icon.Clicked += (_, _) => window.ShowUp();
        Refresh();
        _icon.IsVisible = true;
        // The phone can mute itself, and no event tells.
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) => Refresh());
        _timer.Start();
    }

    public NativeMenu Menu => _icon.Menu!;

    public string? ToolTip => _icon.ToolTipText;

    public void Refresh()
    {
        var connected = _session.Stage == Stage.Connected;
        var now = (_session.Stage, connected && _session.Muted, _window.ReadyUpdate, _settings.Italian);
        if (now == _shown) return;
        if (_shown is null || (_shown.Value.Update is null) != (now.ReadyUpdate is null)) _icon.Icon = Draw(now.ReadyUpdate is not null);
        _shown = now;

        string T(string english, string italian) => _settings.T(english, italian);
        var status = !connected ? T("no phone connected", "nessun telefono collegato")
            : now.Item2 ? T("microphone off", "microfono spento")
            : T("microphone on", "microfono acceso");
        _icon.ToolTipText = now.ReadyUpdate is null
            ? $"MicMate: {status}"
            : $"MicMate: {status}\n" + T($"Version {now.ReadyUpdate} is ready", $"La versione {now.ReadyUpdate} è pronta");
        _open.Header = T("Open MicMate", "Apri MicMate");
        _mute.Header = now.Item2 ? T("Turn microphone on", "Accendi il microfono") : T("Turn microphone off", "Spegni il microfono");
        _mute.IsEnabled = connected;
        _update.Header = T($"Update to {now.ReadyUpdate}", $"Aggiorna alla {now.ReadyUpdate}");
        _update.IsVisible = now.ReadyUpdate is not null;
        _quit.Header = T("Quit", "Esci");
    }

    /// <summary>MicMate's icon, with a dot when an update is waiting.</summary>
    private static WindowIcon Draw(bool dot)
    {
        using var file = AssetLoader.Open(new Uri("avares://MicMate/Assets/micmate.ico"));
        if (!dot) return new WindowIcon(file);
        using var logo = new Bitmap(file);
        using var picture = new RenderTargetBitmap(new PixelSize(64, 64));
        using (var canvas = picture.CreateDrawingContext())
        {
            canvas.DrawImage(logo, new Rect(0, 0, 64, 64));
            canvas.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xB3, 0x26, 0x1E)), new Pen(Brushes.White, 4), new Point(48, 48), 13, 13);
        }
        return new WindowIcon(picture);
    }

    public void Dispose()
    {
        _timer.Stop();
        _icon.Dispose();
    }
}
