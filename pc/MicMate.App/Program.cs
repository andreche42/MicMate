using Avalonia;

namespace MicMate.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // These three run as administrator, without a window. The second argument, when there
        // is one, is the pipe on which the window that started them follows the progress.
        if (OperatingSystem.IsWindows() && args.Length > 0)
        {
            var pipe = args.ElementAtOrDefault(1);
            switch (args[0])
            {
                case "--install": return Installer.Install(Elevation.ConnectReporter(pipe));
                case "--remove": return Installer.Uninstall();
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
