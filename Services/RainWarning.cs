namespace Lagoon.Services;

/// <summary>
/// "Rain in about 40 minutes" from the forecast the island already has: Open-Meteo's 15-minute precipitation
/// for the next hours, else the hourly chance. Pure: the caller gives the place's local now.
/// </summary>
public static class RainWarning
{
    public enum Kind { None, StartsIn, RainingUntil, Chance }

    /// <param name="Minutes">For StartsIn: until it starts. For RainingUntil: until it stops (0 = longer than known).</param>
    /// <param name="Chance">For Chance: the highest % in the next hours and when.</param>
    public sealed record Warning(Kind Kind, int Minutes, double Chance, DateTime At);

    private const double Wet = 0.1;   // mm in a quarter of an hour: actually raining, not a trace

    public static Warning? For(WeatherData w, DateTime placeNow)
    {
        var quarters = w.Minutely.Where(q => q.Time.AddMinutes(15) > placeNow).OrderBy(q => q.Time).ToList();
        if (quarters.Count > 0)
        {
            if (quarters[0].Precip >= Wet || w.PrecipNow > 0)
            {
                var dry = quarters.SkipWhile(q => q.Precip >= Wet).FirstOrDefault();
                int mins = dry == null ? 0 : Math.Max(0, (int)Math.Round((dry.Time - placeNow).TotalMinutes));
                return new(Kind.RainingUntil, mins, 100, dry?.Time ?? placeNow);
            }
            var wet = quarters.FirstOrDefault(q => q.Precip >= Wet);
            if (wet != null && wet.Time - placeNow <= TimeSpan.FromHours(3))
                return new(Kind.StartsIn, Math.Max(1, (int)Math.Round((wet.Time - placeNow).TotalMinutes)), 100, wet.Time);
        }
        var soon = w.Hourly.Where(h => h.Time.AddHours(1) > placeNow && h.Time <= placeNow.AddHours(6)).ToList();
        var best = soon.MaxBy(h => h.Chance);
        if (best is { Chance: >= 50 }) return new(Kind.Chance, 0, best.Chance, best.Time);
        return null;
    }

    /// <summary>The one line shown in the island, or null when there is nothing to warn about.</summary>
    public static string? Text(Warning? warning) => warning?.Kind switch
    {
        Kind.StartsIn => L.F("Дождь начнётся через ~{0} мин (в {1})", warning.Minutes, warning.At.ToString("HH:mm")),
        Kind.RainingUntil when warning.Minutes > 0 => L.F("Дождь идёт, закончится примерно в {0}", warning.At.ToString("HH:mm")),
        Kind.RainingUntil => L.T("Дождь идёт и пока не собирается заканчиваться"),
        Kind.Chance => L.F("Вероятность дождя {0}% к {1} — зонт не помешает", Math.Round(warning.Chance), warning.At.ToString("HH:mm")),
        _ => null,
    };
}
