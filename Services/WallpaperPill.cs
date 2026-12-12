using System.Windows.Media;

namespace Lagoon.Services;

/// <summary>
/// The live pill: colours derived from the desktop wallpaper's dominant colour (pure maths, unit-tested).
/// The accent keeps the wallpaper's hue, pushed vivid enough to read as an accent and bright/dark enough
/// to keep contrast on the island; the island tint is the manual island colour gently pulled toward the
/// wallpaper, so a hand-made theme in the Atelier is tinted, never replaced.
/// </summary>
public static class WallpaperPill
{
    /// <summary>Cache identity of a wallpaper file: same path + same write time = same picture.</summary>
    public static string CacheKey(string path, DateTime writtenUtc, long length) =>
        $"{path}|{writtenUtc.Ticks}|{length}";

    /// <summary>
    /// An accent in the wallpaper's hue. On a dark island it is lifted until it contrasts at least 3:1
    /// with the island background; on a light one it is deepened the same way. A grey wallpaper gives a
    /// calm neutral accent instead of a random hue.
    /// </summary>
    public static Color Accent(Color dominant, bool dark, Color islandBg)
    {
        var (h, s, l) = ToHsl(dominant);
        if (s < 0.08)   // grey wallpaper: a neutral accent, no invented hue
            return dark ? Color.FromRgb(0xC7, 0xC7, 0xCC) : Color.FromRgb(0x48, 0x48, 0x4A);
        s = Math.Clamp(Math.Max(s, 0.55), 0, 0.85);
        l = dark ? Math.Clamp(l, 0.55, 0.72) : Math.Clamp(l, 0.32, 0.48);
        var c = FromHsl(h, s, l);
        // walk lightness until the accent stands out from the island behind it
        for (int i = 0; i < 24 && Contrast(c, islandBg) < 3.0; i++)
        {
            l = dark ? Math.Min(0.85, l + 0.02) : Math.Max(0.15, l - 0.02);
            c = FromHsl(h, s, l);
        }
        return c;
    }

    /// <summary>
    /// The island colour pulled toward the wallpaper: a dark island takes a deep shade of the hue,
    /// a light one a pale wash. Text contrast is preserved by construction (the result stays clearly
    /// dark on dark themes and clearly light on light ones) and checked by the tests.
    /// </summary>
    public static Color IslandTint(Color manual, Color dominant, bool dark)
    {
        var (h, s, _) = ToHsl(dominant);
        if (s < 0.08) return manual;   // grey wallpaper: leave the hand-made theme alone
        var shade = dark ? FromHsl(h, Math.Min(s, 0.45), 0.10) : FromHsl(h, Math.Min(s, 0.35), 0.90);
        return Blend(manual, shade, 0.55);
    }

    public static Color Blend(Color a, Color b, double t) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t),
        (byte)Math.Round(a.B + (b.B - a.B) * t));

    /// <summary>WCAG contrast ratio between two colours (1 = identical, 21 = black on white).</summary>
    public static double Contrast(Color a, Color b) =>
        WallpaperLayout.Contrast(WallpaperLayout.Luminance(a), WallpaperLayout.Luminance(b));

    public static (double H, double S, double L) ToHsl(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2, d = max - min;
        if (d < 1e-9) return (0, 0, l);
        double s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        double h = max == r ? (g - b) / d + (g < b ? 6 : 0)
                 : max == g ? (b - r) / d + 2
                 : (r - g) / d + 4;
        return (h * 60, s, l);
    }

    public static Color FromHsl(double h, double s, double l)
    {
        h = ((h % 360) + 360) % 360 / 360.0;
        double q = l < 0.5 ? l * (1 + s) : l + s - l * s;
        double p = 2 * l - q;
        static double Channel(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            return t < 1.0 / 6 ? p + (q - p) * 6 * t
                 : t < 0.5 ? q
                 : t < 2.0 / 3 ? p + (q - p) * (2.0 / 3 - t) * 6
                 : p;
        }
        return Color.FromRgb(
            (byte)Math.Round(Channel(p, q, h + 1.0 / 3) * 255),
            (byte)Math.Round(Channel(p, q, h) * 255),
            (byte)Math.Round(Channel(p, q, h - 1.0 / 3) * 255));
    }
}
