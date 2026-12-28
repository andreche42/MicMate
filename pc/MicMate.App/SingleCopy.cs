using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace MicMate.App;

/// <summary>Lets a second MicMate, which closes at once, ask the first to show its window.</summary>
public static class SingleCopy
{
    /// <summary>Starts in the tray, without a window. Used when Windows opens MicMate by itself.</summary>
    public const string BackgroundArgument = "--minimized";

    private const string EventName = @"Local\MicMate.Open";
    private const uint AnyProcess = uint.MaxValue;

    [SupportedOSPlatform("windows")]
    public static void OpenTheOther()
    {
        // Windows lets only the program the user is using bring a window to the front, and that is this one.
        AllowSetForegroundWindow(AnyProcess);
        using var opened = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
        opened.Set();
    }

    [SupportedOSPlatform("windows")]
    public static IDisposable WhenOpenedAgain(Action show)
    {
        var opened = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
        ThreadPool.RegisterWaitForSingleObject(opened, (_, _) => show(), null, Timeout.Infinite, executeOnlyOnce: false);
        return opened;
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint process);
}
