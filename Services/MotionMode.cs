namespace Lagoon.Services;

/// <summary>
/// The island's motion setting (expressive style): expressive springs with a
/// little overshoot, calm critically-damped springs, or off. Pure logic so
/// the choice - including the older Bouncy switch and Windows' reduced
/// animations - is unit-tested.
/// </summary>
public enum MotionKind { Expressive, Calm, Off }

public static class MotionChoice
{
    /// <summary>What the setting says: an explicit mode wins, otherwise the older Bouncy switch decides.</summary>
    public static MotionKind FromSettings(string? mode, bool bouncy) => mode switch
    {
        "expressive" => MotionKind.Expressive,
        "calm" => MotionKind.Calm,
        "off" => MotionKind.Off,
        _ => bouncy ? MotionKind.Expressive : MotionKind.Calm,
    };

    /// <summary>
    /// What actually runs: Windows' animation effects off, or the static island,
    /// always win over the setting - things go straight to where they belong.
    /// </summary>
    public static MotionKind Effective(string? mode, bool bouncy, bool windowsReduced, bool staticIsland) =>
        windowsReduced || staticIsland ? MotionKind.Off : FromSettings(mode, bouncy);

    /// <summary>
    /// Spring constants for the island outline. Expressive is underdamped
    /// (overshoots a touch), calm is critically damped (never overshoots).
    /// Width is stiffer than height so a change lands sideways first.
    /// </summary>
    public static (double WidthK, double WidthC, double HeightK, double HeightC) Springs(
        MotionKind kind, bool grow, bool fast)
    {
        double k = fast ? 1.65 : 1, c = Math.Sqrt(k);
        double wk = 380 * k, hk = 300 * k * (grow ? 1 : 1.3);
        return kind switch
        {
            MotionKind.Expressive => (wk, 24 * c, hk, 22 * c),
            _ => (wk, 2 * Math.Sqrt(wk), hk, 2 * Math.Sqrt(hk)),
        };
    }
}

/// <summary>
/// Liquid-glass rim maths, from the four sliders (3.1.0): Линза (how strongly the rim
/// refracts), Глубина (how wide the bending zone at the rim is), Радуга (the colour
/// fringe) and Матовость (the blur). Before 3.1.0 lens and depth were one slider; the
/// split keeps the old picture when both take the old value (see Push). Pure,
/// unit-tested; the shader and the CPU refraction both read these numbers, so every
/// slider visibly changes the picture.
/// </summary>
public static class GlassRim
{
    /// <summary>0…1 from a 0…100 slider, clamped.</summary>
    public static double Unit(int slider) => Math.Clamp(slider, 0, 100) / 100.0;

    /// <summary>Глубина: how far in from the rim the bending zone reaches, px, for an island of height h.</summary>
    public static double Bend(double height, int depth, bool onBattery)
    {
        double full = Math.Max(6, Math.Min(height * 0.4, 20));
        double bend = full * (0.25 + 0.75 * Unit(depth));
        return onBattery ? bend * 0.6 : bend;   // glass simplifies on battery
    }

    /// <summary>
    /// Линза: how far the picture is pulled towards the rim inside the bending zone, px.
    /// Independent of the zone's width: a narrow zone can bend hard, a wide one gently.
    /// At the old merged slider's value (lens = depth = 60) this is the old 0.9 × band.
    /// </summary>
    public static double Push(double band, int lens) => band * (0.15 + 1.25 * Unit(lens));

    /// <summary>Channel split of the rainbow fringe: red bends this much more than blue (1 = no split).</summary>
    public static double RainbowSplit(int rainbow, double speedBoost = 0) =>
        1 + 0.24 * Math.Clamp(Unit(rainbow) + speedBoost, 0, 1.5);

    /// <summary>Matte blur radius for the glass picture.</summary>
    public static double BlurRadius(int matte, bool lensOn, bool onBattery, bool saver)
    {
        if (saver) return 0;                       // energy saver: light graphics, no blur at all
        double r = lensOn ? 10 + 24 * Unit(matte) : 18 + 36 * Unit(matte);
        return onBattery ? r * 0.6 : r;
    }

    /// <summary>Rainbow boost from how fast the outline is moving (px/s): fast motion fringes, rest does not.</summary>
    public static double SpeedBoost(double velocityPxPerSec) =>
        Math.Clamp(Math.Abs(velocityPxPerSec) / 2400.0, 0, 0.6);
}

/// <summary>Which media session the island follows when several players report at once.</summary>
public static class PlayerPick
{
    /// <summary>
    /// The session to follow: the user's chosen one while it exists, else a
    /// playing one, else the first. Null when nobody reports.
    /// </summary>
    public static string? Choose(IReadOnlyList<(string AppId, bool Playing)> sessions, string chosen)
    {
        if (sessions.Count == 0) return null;
        if (chosen.Length > 0 && sessions.Any(s => s.AppId == chosen)) return chosen;
        return sessions.FirstOrDefault(s => s.Playing).AppId ?? sessions[0].AppId;
    }

    /// <summary>The next session after the current one, wrapping around (the switcher click).</summary>
    public static string? Next(IReadOnlyList<(string AppId, bool Playing)> sessions, string current)
    {
        if (sessions.Count < 2) return null;
        int i = sessions.ToList().FindIndex(s => s.AppId == current);
        return sessions[(i + 1 + sessions.Count) % sessions.Count].AppId;
    }
}
