using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using MicMate.Core;

namespace MicMate.App;

public class App : Application
{
    // Bump together with versionCode in android/app/build.gradle.kts.
    public const int ApkVersion = 4;

    public static string Version { get; } = typeof(App).Assembly.GetName().Version!.ToString(3);

    private static readonly (string Stock, string Role)[] DropDownColors =
    [
        ("ComboBoxBackground", nameof(Palette.SurfaceContainerHighest)),
        ("ComboBoxBackgroundPointerOver", nameof(Palette.SurfaceContainerHighest)),
        ("ComboBoxBackgroundPressed", nameof(Palette.SurfaceContainerHighest)),
        ("ComboBoxForeground", nameof(Palette.OnSurface)),
        ("ComboBoxDropDownGlyphForeground", nameof(Palette.OnSurfaceVariant)),
        ("ComboBoxDropDownBackground", nameof(Palette.SurfaceContainerHighest)),
        ("ComboBoxItemForeground", nameof(Palette.OnSurface)),
        ("ComboBoxItemForegroundSelected", nameof(Palette.OnSecondaryContainer)),
        ("ComboBoxItemForegroundSelectedPointerOver", nameof(Palette.OnSecondaryContainer)),
        ("ComboBoxItemBackgroundPointerOver", nameof(Palette.SurfaceContainer)),
        ("ComboBoxItemBackgroundSelected", nameof(Palette.SecondaryContainer)),
        ("ComboBoxItemBackgroundSelectedPointerOver", nameof(Palette.SecondaryContainer)),
    ];

    private uint _phoneSeed;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        ApplyColors();
        ActualThemeVariantChanged += (_, _) => ApplyColors();
        if (PlatformSettings is { } platform) platform.ColorValuesChanged += (_, _) => ApplyColors();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var uninstall = desktop.Args?.Contains("--uninstall") == true;
            if (uninstall || Installer.ShouldInstall)
            {
                var update = desktop.Args?.Contains(SetupWindow.UpdateArgument) == true;
                desktop.MainWindow = new SetupWindow(new Settings(), uninstall, update);
            }
            else StartMicMate(desktop);
        }
        base.OnFrameworkInitializationCompleted();
    }

    private static void StartMicMate(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var folder = AppContext.BaseDirectory;
        var settings = new Settings();
        var adb = new Adb(Path.Combine(folder, "adb", OperatingSystem.IsWindows() ? "adb.exe" : "adb"));
        var session = new PhoneSession(adb, Path.Combine(folder, "micmate.apk"), ApkVersion,
            () => OperatingSystem.IsWindows() ? WindowsOutput.Open(settings) : []);
        var stop = new CancellationTokenSource();
        var run = Task.Run(() => session.RunAsync(stop.Token));

        var window = new MainWindow(session, settings);
        var tray = new Tray(session, settings, window, () => desktop.Shutdown());
        window.QuitRequested += () => desktop.Shutdown();
        // Without a window on screen MicMate goes on working, until the user quits from the tray.
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        if (desktop.Args?.Contains(SingleCopy.BackgroundArgument) != true) desktop.MainWindow = window;
        var listener = OperatingSystem.IsWindows()
            ? SingleCopy.WhenOpenedAgain(() => Dispatcher.UIThread.Post(window.ShowUp))
            : null;
        if (Installer.IsInstalled) _ = KeepUpToDateAsync(window, settings, stop.Token);
        desktop.Exit += (_, _) =>
        {
            listener?.Dispose();
            tray.Dispose();
            settings.Save();
            stop.Cancel();
            run.Wait(TimeSpan.FromSeconds(2));
            adb.Dispose();
        };
    }

    private static async Task KeepUpToDateAsync(MainWindow window, Settings settings, CancellationToken ct)
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MicMate", "update");
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        var updater = new Updater(http, typeof(App).Assembly.GetName().Version!, folder);
        try
        {
            while (true)
            {
                if (settings.AutoUpdate)
                {
                    try
                    {
                        if (await updater.FetchAsync(ct) is var (version, path)) window.OfferUpdate(version, path);
                    }
                    catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException
                                                  or InvalidDataException or JsonException or KeyNotFoundException
                                              || e is OperationCanceledException && !ct.IsCancellationRequested)
                    {
                        // Offline, or GitHub is having a bad day. MicMate works without it; try later.
                    }
                }
                await Task.Delay(TimeSpan.FromHours(6), ct);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>Takes on the phone's wallpaper color, so the two apps match.</summary>
    public void UsePhoneColor(uint seed)
    {
        if (seed == 0 || seed == _phoneSeed) return;
        _phoneSeed = seed;
        ApplyColors();
    }

    private void ApplyColors()
    {
        var seed = _phoneSeed != 0
            ? _phoneSeed
            : PlatformSettings?.GetColorValues().AccentColor1.ToUInt32() ?? 0xFF6750A4;
        var palette = new Palette(seed, ActualThemeVariant == ThemeVariant.Dark);
        foreach (var role in typeof(Palette).GetProperties())
            Resources[role.Name] = new SolidColorBrush(Color.FromUInt32((uint)role.GetValue(palette)!));

        // The names under which the stock drop-down list looks for its colors.
        foreach (var (stock, role) in DropDownColors) Resources[stock] = Resources[role];
    }
}
