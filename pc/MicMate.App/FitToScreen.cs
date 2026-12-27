using Avalonia;
using Avalonia.Controls;

namespace MicMate.App;

public static class FitToScreen
{
    /// <summary>Shrinks a window that is taller than the screen, as on small laptops. Its content scrolls.</summary>
    public static void FitOnOpen(this Window window) => window.Opened += (_, _) =>
    {
        if (window.Screens.ScreenFromWindow(window) is not { } screen) return;
        var frame = (window.FrameSize?.Height ?? window.Height) - window.Height;
        var room = screen.WorkingArea.Height / screen.Scaling - Math.Max(frame, 0);
        if (window.Height <= room) return;
        window.MinHeight = Math.Min(window.MinHeight, room);
        window.Height = room;
        window.Position = new PixelPoint(window.Position.X, screen.WorkingArea.Y);
    };
}
