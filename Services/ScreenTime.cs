using System.IO;
using System.Text.Json;

namespace Lagoon.Services;

/// <summary>
/// Screen time by app: how long each program was in front, per day.
/// Counted only while the island runs (the island samples the foreground
/// window every few seconds and credits that span to the app), kept locally
/// in %APPDATA%\Lagoon\screentime.json, old days pruned. Nothing leaves the PC.
/// </summary>
public sealed class ScreenTimeData
{
    /// <summary>"2026-12-12" → app name → seconds in front that day.</summary>
    public Dictionary<string, Dictionary<string, long>> Days { get; set; } = [];

    public static string DayKey(DateTime day) => day.ToString("yyyy-MM-dd");

    public void Add(DateTime day, string app, long seconds)
    {
        if (seconds <= 0 || string.IsNullOrWhiteSpace(app)) return;
        var key = DayKey(day);
        if (!Days.TryGetValue(key, out var apps)) Days[key] = apps = [];
        apps[app] = apps.GetValueOrDefault(app) + seconds;
    }

    /// <summary>Apps by time in front between two days (inclusive), longest first.</summary>
    public List<(string App, long Seconds)> Top(DateTime from, DateTime to, int take = 8)
    {
        var total = new Dictionary<string, long>();
        for (var day = from.Date; day <= to.Date; day = day.AddDays(1))
            if (Days.TryGetValue(DayKey(day), out var apps))
                foreach (var (app, seconds) in apps)
                    total[app] = total.GetValueOrDefault(app) + seconds;
        return total.OrderByDescending(kv => kv.Value).Take(take)
            .Select(kv => (kv.Key, kv.Value)).ToList();
    }

    public long Total(DateTime from, DateTime to) => Top(from, to, int.MaxValue).Sum(x => x.Seconds);

    /// <summary>Forget days older than the keep window (today included in it).</summary>
    public void Prune(DateTime today, int keepDays = 30)
    {
        var oldest = DayKey(today.Date.AddDays(-(keepDays - 1)));
        foreach (var key in Days.Keys.Where(k => string.CompareOrdinal(k, oldest) < 0).ToList())
            Days.Remove(key);
    }

    /// <summary>«2 ч 15 мин», «45 мин», «30 сек».</summary>
    public static string Format(long seconds)
    {
        if (seconds < 60) return L.F("{0} сек", seconds);
        long h = seconds / 3600, m = seconds % 3600 / 60;
        if (h == 0) return L.F("{0} мин", m);
        return m == 0 ? L.F("{0} ч", h) : L.F("{0} ч {1} мин", h, m);
    }
}

public static class ScreenTimeStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Lagoon", "screentime.json");

    public static ScreenTimeData Data { get; } = Load();

    private static ScreenTimeData Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<ScreenTimeData>(File.ReadAllText(FilePath)) ?? new();
        }
        catch (Exception ex) { Log.Write("screen time: read: " + ex.GetType().Name + ": " + ex.Message); }
        return new();
    }

    public static void Save()
    {
        if (Settings.ReadOnly) return;
        try
        {
            Data.Prune(DateTime.Today);
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Data));
        }
        catch (Exception ex) { Log.Write("screen time: save: " + ex.GetType().Name + ": " + ex.Message); }
    }
}
