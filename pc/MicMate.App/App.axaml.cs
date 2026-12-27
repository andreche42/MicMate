using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using MicMate.Core;

namespace MicMate.App;

public class App : Application
{
    // Bump together with versionCode in android/app/build.gradle.kts.
    public const int ApkVersion = 1;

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
            if (uninstall || Installer.ShouldInstall) desktop.MainWindow = new SetupWindow(new Settings(), uninstall);
            else StartMicMate(desktop);
        }
        base.OnFrameworkInitializationCompleted();
    }

    private static void StartMicMate(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var folder = AppContext.BaseDirectory;
        var adb = new Adb(Path.Combine(folder, "adb", OperatingSystem.IsWindows() ? "adb.exe" : "adb"));
        var session = new PhoneSession(adb, Path.Combine(folder, "micmate.apk"), ApkVersion,
            () => OperatingSystem.IsWindows() ? VirtualMicSink.TryOpen() : null);
        var stop = new CancellationTokenSource();
        var run = Task.Run(() => session.RunAsync(stop.Token));

        desktop.MainWindow = new MainWindow(session, new Settings());
        desktop.Exit += (_, _) =>
        {
            stop.Cancel();
            run.Wait(TimeSpan.FromSeconds(2));
            adb.Dispose();
        };
    }

    /// <summary>Takes on the phone's wallpaper colour, so the two apps match.</summary>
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
    }
}
