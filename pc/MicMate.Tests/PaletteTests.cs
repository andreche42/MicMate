using MicMate.Core;
using Xunit;

namespace MicMate.Tests;

public class PaletteTests
{
    [Theory]
    [InlineData(0xFF336699u)]
    [InlineData(0xFFFFFFFFu)]
    [InlineData(0xFF000000u)]
    [InlineData(0xFFE91E63u)]
    public void ColoursSurviveARoundTrip(uint argb)
    {
        var (l, c, h) = Palette.ToLch(argb);
        var back = Palette.FromLch(l, c, h);
        for (var shift = 0; shift < 32; shift += 8)
            Assert.InRange((int)(back >> shift & 0xFF) - (int)(argb >> shift & 0xFF), -2, 2);
    }

    [Fact]
    public void TextIsReadableForAnySeed()
    {
        for (var hue = 0; hue < 360; hue += 15)
        foreach (var dark in new[] { false, true })
        {
            var p = new Palette(Palette.FromLch(50, 60, hue), dark);
            Assert.True(Contrast(p.Primary, p.OnPrimary) >= 4.5);
            Assert.True(Contrast(p.PrimaryContainer, p.OnPrimaryContainer) >= 4.5);
            Assert.True(Contrast(p.Surface, p.OnSurface) >= 4.5);
            Assert.True(Contrast(p.SurfaceContainer, p.OnSurfaceVariant) >= 4.5);
        }
    }

    private static double Contrast(uint a, uint b)
    {
        static double Y(uint c) => Math.Pow((Palette.ToLch(c).L + 16) / 116, 3);
        var (x, y) = (Y(a), Y(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }
}
