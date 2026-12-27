namespace MicMate.Core;

/// <summary>
/// Material 3 colour roles built from one seed colour. Tones are CIE L*, as in Material's own
/// HCT, while hue and chroma come from CIE LCh, which is close enough and far simpler.
/// </summary>
public sealed class Palette
{
    public uint Primary { get; }
    public uint OnPrimary { get; }
    public uint PrimaryContainer { get; }
    public uint OnPrimaryContainer { get; }
    public uint SecondaryContainer { get; }
    public uint OnSecondaryContainer { get; }
    public uint TertiaryContainer { get; }
    public uint OnTertiaryContainer { get; }
    public uint Surface { get; }
    public uint SurfaceContainer { get; }
    public uint SurfaceContainerHighest { get; }
    public uint OnSurface { get; }
    public uint OnSurfaceVariant { get; }

    public Palette(uint seed, bool dark)
    {
        var (_, chroma, hue) = ToLch(seed);
        var accent = Math.Clamp(chroma, 24, 48);
        uint Tone(double lightTone, double darkTone, double c, double shift = 0) =>
            FromLch(dark ? darkTone : lightTone, c, hue + shift);

        Primary = Tone(40, 80, accent);
        OnPrimary = Tone(100, 20, accent);
        PrimaryContainer = Tone(90, 30, accent);
        OnPrimaryContainer = Tone(10, 90, accent);
        SecondaryContainer = Tone(90, 30, 16);
        OnSecondaryContainer = Tone(10, 90, 16);
        TertiaryContainer = Tone(90, 30, 28, 60);
        OnTertiaryContainer = Tone(10, 90, 28, 60);
        Surface = Tone(98, 6, 4);
        SurfaceContainer = Tone(94, 12, 5);
        SurfaceContainerHighest = Tone(90, 22, 6);
        OnSurface = Tone(10, 90, 4);
        OnSurfaceVariant = Tone(30, 80, 8);
    }

    public static (double L, double C, double H) ToLch(uint argb)
    {
        static double Linear(uint c)
        {
            var v = (c & 0xFF) / 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        static double F(double t) => t > 216.0 / 24389 ? Math.Cbrt(t) : (24389.0 / 27 * t + 16) / 116;

        double r = Linear(argb >> 16), g = Linear(argb >> 8), b = Linear(argb);
        var x = F((0.4124 * r + 0.3576 * g + 0.1805 * b) / 0.95047);
        var y = F(0.2126 * r + 0.7152 * g + 0.0722 * b);
        var z = F((0.0193 * r + 0.1192 * g + 0.9505 * b) / 1.08883);
        double a = 500 * (x - y), bb = 200 * (y - z);
        return (116 * y - 16, Math.Sqrt(a * a + bb * bb), Math.Atan2(bb, a) * 180 / Math.PI);
    }

    /// <summary>Converts back to sRGB, giving up chroma where the screen cannot show it.</summary>
    public static uint FromLch(double l, double c, double h)
    {
        for (; ; c -= 1)
        {
            if (TryRgb(l, Math.Max(c, 0), h, out var argb) || c <= 0) return argb;
        }
    }

    private static bool TryRgb(double l, double c, double h, out uint argb)
    {
        static double Inverse(double t) => t > 6.0 / 29 ? t * t * t : (116 * t - 16) * 27 / 24389;
        static double Gamma(double v) => v <= 0.0031308 ? 12.92 * v : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055;

        var fy = (l + 16) / 116;
        var x = 0.95047 * Inverse(fy + c * Math.Cos(h * Math.PI / 180) / 500);
        var y = Inverse(fy);
        var z = 1.08883 * Inverse(fy - c * Math.Sin(h * Math.PI / 180) / 200);
        double[] rgb =
        [
            3.2406 * x - 1.5372 * y - 0.4986 * z,
            -0.9689 * x + 1.8758 * y + 0.0415 * z,
            0.0557 * x - 0.2040 * y + 1.0570 * z,
        ];
        argb = 0xFF;
        foreach (var v in rgb)
            argb = argb << 8 | (uint)Math.Round(255 * Math.Clamp(Gamma(Math.Max(v, 0)), 0, 1));
        return rgb.All(v => v is > -0.002 and < 1.002);
    }
}
