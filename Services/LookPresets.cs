namespace Lagoon.Services;

/// <summary>
/// Look presets ("образы", 3.1.0): ready-made sets of theme, clock font and size, island
/// shape, cover shape, frame, character and density (the island scale). Pure data plus
/// the auto choice — the window only applies what is picked here. Unit-tested.
/// </summary>
public sealed record LookPreset(
    string Id, string Name, string About, string ThemeId,
    string ClockFont, int ClockSize, string IslandShape, string CoverShape,
    bool FrameOn, string FrameColor, double FrameWidth,
    string Character, int Density);

public static class LookPresets
{
    public const string Normal = "normal", Work = "work", Game = "game", Evening = "evening";

    public static readonly LookPreset[] All =
    [
        new(Normal, "Обычный", "Жидкое стекло, капсула, спокойный размер", "liquid",
            "", 100, "capsule", "rounded", false, "#30D158", 1.5, "clawd", 100),
        new(Work, "Работа", "Графит, строгий шрифт часов, компактно", "graphite",
            "Bahnschrift", 95, "soft", "rounded", true, "#0A84FF", 1.5, "robot", 95),
        new(Game, "Игра", "Неон, пластинка, рамка и крупный размер", "neon",
            "Cascadia Code", 110, "strict", "record", true, "#00F0FF", 2, "dino", 105),
        new(Evening, "Вечер", "Тёплый закат, Georgia, круглая обложка", "sunset",
            "Georgia", 100, "capsule", "circle", true, "#FF9F0A", 1, "moon", 100),
    ];

    public static LookPreset? ById(string? id) => All.FirstOrDefault(p => p.Id == id);

    /// <summary>Island shape → the roundness slider's value (the shape is a named stop on it).</summary>
    public static int RoundnessOf(string? shape) => shape switch
    {
        "soft" => 65,
        "strict" => 25,
        _ => 100,   // capsule
    };

    /// <summary>The named shape a roundness value is closest to (for highlighting the chips).</summary>
    public static string ShapeOf(int roundness) =>
        roundness >= 85 ? "capsule" : roundness >= 45 ? "soft" : "strict";

    /// <summary>
    /// The auto choice: a full-screen app or game wins first; then work (weekdays
    /// 9:00–18:00); then evening (from 19:00, or from sunset when the weather knows it —
    /// a winter sunset at 16:30 still waits for the work hours to end, a summer one at
    /// 21:00 starts the evening then); otherwise the normal look.
    /// </summary>
    public static string AutoPick(DateTime now, bool fullscreen, DateTime? sunset)
    {
        if (fullscreen) return Game;
        bool weekday = now.DayOfWeek is >= DayOfWeek.Monday and <= DayOfWeek.Friday;
        if (weekday && now.Hour >= 9 && now.Hour < 18) return Work;
        var eveningFrom = sunset is { } s && s.Date == now.Date ? s.TimeOfDay : TimeSpan.FromHours(19);
        if (now.TimeOfDay >= eveningFrom) return Evening;
        return Normal;
    }
}
