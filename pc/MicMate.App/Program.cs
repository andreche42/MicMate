using Avalonia;

namespace MicMate.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // These three run as administrator, without a window. When a window started
        // them, two arguments follow: a pipe to report progress on, and that window's process.
        if (OperatingSystem.IsWindows() && args.Length > 0)
        {
            var pipe = args.ElementAtOrDefault(1);
            switch (args[0])
            {
                case "--install": return Installer.Install(Elevation.ConnectReporter(pipe));
                case "--remove": return Installer.Uninstall(int.TryParse(args.ElementAtOrDefault(2), out var window) ? window : null);
                case "--install-driver": return VirtualMic.Install(AppContext.BaseDirectory);
            }
        }

        // Two copies would fight over the phone and the virtual microphone.
        var isApp = !Installer.ShouldInstall && !args.Contains("--uninstall");
        var first = true;
        using var single = isApp ? new Mutex(true, @"Local\MicMate", out first) : null;
        return !first ? 0 : BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();
}
