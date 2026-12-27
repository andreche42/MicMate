using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace MicMate.App;

public enum MicLook { Waiting, Live, Muted }

/// <summary>
/// The scalloped Material shape in the middle of the window. It turns slowly, swells with the
/// voice, and mutes the microphone when clicked. The Android app draws the same one.
/// </summary>
public sealed class MicButton : Button
{
    private const int Lobes = 9;
    private static readonly Geometry MicIcon = Geometry.Parse(
        "M12,14c1.66,0 3,-1.34 3,-3V5c0,-1.66 -1.34,-3 -3,-3S9,3.34 9,5v6c0,1.66 1.34,3 3,3z" +
        "M17,11c0,2.76 -2.24,5 -5,5s-5,-2.24 -5,-5H5c0,3.53 2.61,6.43 6,6.92V21h2v-3.08c3.39,-0.49 6,-3.39 6,-6.92h-2z");
    private static readonly Geometry MutedIcon = Geometry.Parse(
        "M19,11h-1.7c0,0.74 -0.16,1.43 -0.43,2.05l1.23,1.23c0.56,-0.98 0.9,-2.09 0.9,-3.28z" +
        "M14.98,11.17c0,-0.06 0.02,-0.11 0.02,-0.17V5c0,-1.66 -1.34,-3 -3,-3S9,3.34 9,5v0.18l5.98,5.99z" +
        "M4.27,3L3,4.27l6.01,6.01V11c0,1.66 1.33,3 2.99,3c0.22,0 0.44,-0.03 0.65,-0.08l1.66,1.66c-0.71,0.33 -1.5,0.52 -2.31,0.52c-2.76,0 -5.3,-2.1 -5.3,-5.1H5c0,3.41 2.72,6.23 6,6.72V21h2v-3.28c0.91,-0.13 1.77,-0.45 2.54,-0.9L19.73,21L21,19.73L4.27,3z");
    private static readonly Geometry CableIcon = Geometry.Parse(
        "M15,7v4h1v2h-3V5h2l-3,-4l-3,4h2v8H8v-2.07c0.7,-0.37 1.2,-1.08 1.2,-1.93c0,-1.21 -0.99,-2.2 -2.2,-2.2c-1.21,0 -2.2,0.99 -2.2,2.2c0,0.85 0.5,1.56 1.2,1.93V13c0,1.11 0.89,2 2,2h3v3.05c-0.71,0.37 -1.2,1.1 -1.2,1.95c0,1.22 0.99,2.2 2.2,2.2c1.21,0 2.2,-0.98 2.2,-2.2c0,-0.85 -0.49,-1.58 -1.2,-1.95V15h3c1.11,0 2,-0.89 2,-2v-2h1V7h-4z");

    private readonly DispatcherTimer _timer;
    private double _angle;
    private double _shownLevel;

    public MicButton()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Render, (_, _) => Tick());
        // The window is often left open behind a game: only animate while it can be seen.
        AttachedToVisualTree += (_, _) => _timer.Start();
        DetachedFromVisualTree += (_, _) => _timer.Stop();
    }

    protected override Type StyleKeyOverride => typeof(UserControl);

    public MicLook Look { get; set; }

    public bool ShowIcon { get; set; } = true;

    /// <summary>Current loudness, 0 to 1.</summary>
    public Func<float> LevelSource { get; set; } = () => 0;

    public bool Paused
    {
        set
        {
            if (value) _timer.Stop();
            else _timer.Start();
        }
    }

    private void Tick()
    {
        // Speech peaks sit low on a linear scale; the root spreads them out.
        var level = Look == MicLook.Live ? Math.Sqrt(LevelSource()) : 0;
        _shownLevel += (level - _shownLevel) * (level > _shownLevel ? 0.5 : 0.12);
        if (Look != MicLook.Muted) _angle += 0.004;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var radius = Math.Min(Bounds.Width, Bounds.Height) / 2;
        var (fill, ink) = Look switch
        {
            MicLook.Live => ("Primary", "OnPrimary"),
            MicLook.Muted => ("SurfaceContainerHighest", "OnSurfaceVariant"),
            _ => ("PrimaryContainer", "OnPrimaryContainer"),
        };

        if (Look == MicLook.Live)
            context.DrawGeometry(Brush("PrimaryContainer"), null,
                Cookie(center, radius * (0.74 + 0.24 * _shownLevel), -_angle));
        context.DrawGeometry(Brush(fill), null, Cookie(center, radius * 0.72, _angle));

        if (!ShowIcon) return;
        var icon = Look switch { MicLook.Live => MicIcon, MicLook.Muted => MutedIcon, _ => CableIcon };
        var scale = radius * 0.62 / 24;
        using (context.PushTransform(Matrix.CreateTranslation(-12, -12) * Matrix.CreateScale(scale, scale) *
                                     Matrix.CreateTranslation(center.X, center.Y)))
            context.DrawGeometry(Brush(ink), null, icon);
    }

    private IBrush? Brush(string role) => this.TryFindResource(role, out var brush) ? brush as IBrush : null;

    private static StreamGeometry Cookie(Point center, double radius, double angle)
    {
        const int steps = 180;
        var shape = new StreamGeometry();
        using var pen = shape.Open();
        for (var i = 0; i < steps; i++)
        {
            var t = 2 * Math.PI * i / steps;
            var r = radius * (0.955 + 0.045 * Math.Cos(Lobes * t));
            var point = center + new Vector(Math.Cos(t + angle), Math.Sin(t + angle)) * r;
            if (i == 0) pen.BeginFigure(point, true);
            else pen.LineTo(point);
        }
        pen.EndFigure(true);
        return shape;
    }
}
