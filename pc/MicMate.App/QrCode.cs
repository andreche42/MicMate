using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using QRCoder;

namespace MicMate.App;

/// <summary>Draws a QR code. Always dark on white, because many cameras miss inverted ones.</summary>
public sealed class QrCode : Control
{
    private Geometry? _modules;
    private int _size;

    public string? Text
    {
        set
        {
            if (value is null) return;
            using var generator = new QRCodeGenerator();
            // The matrix already includes the four-module white margin that scanners need.
            var matrix = generator.CreateQrCode(value, QRCodeGenerator.ECCLevel.M).ModuleMatrix;
            _size = matrix.Count;
            var modules = new GeometryGroup { FillRule = FillRule.NonZero };
            for (var y = 0; y < _size; y++)
                for (var x = 0; x < _size; x++)
                    if (matrix[y][x]) modules.Children.Add(new RectangleGeometry(new Rect(x, y, 1.02, 1.02)));
            _modules = modules;
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        if (_modules is null) return;
        var side = Math.Min(Bounds.Width, Bounds.Height);
        context.DrawRectangle(Brushes.White, null, new Rect(0, 0, side, side), 20, 20);
        using (context.PushTransform(Matrix.CreateScale(side / _size, side / _size)))
            context.DrawGeometry(Brushes.Black, null, _modules);
    }
}
