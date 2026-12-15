using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lagoon.Services;

namespace LagoonLauncher;

/// <summary>
/// The data this launcher shares with the Lagoon island: the island's own
/// %APPDATA%\Lagoon\settings.json. Only four keys are ours to touch —
/// ManualGames ("name|path" strings), GamePlay (game id -> [minutes, last played
/// as Unix seconds]), GameSort ("recent"/"name"/"played") and EpicFolder (a folder
/// the user pointed at when Epic games were not found) — everything else in
/// the file is the island's and is carried through untouched.
///
/// Every write re-reads the file first and swaps it atomically (temp + move), so
/// the island and the launcher can run side by side without clobbering each other.
/// If the file exists but does not parse, writes are refused rather than wiping
/// the island's settings.
/// </summary>
public static class SharedData
{
    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Lagoon", "settings.json");

    private static readonly object Gate = new();

    /// <summary>Games added by hand, as (name, exe path); entries whose file is gone are skipped.</summary>
    public static List<(string Name, string Path)> ManualGames()
    {
        var result = new List<(string, string)>();
        if (Load() is not { } root || root["ManualGames"] is not JsonArray list) return result;
        foreach (var item in list)
        {
            if (item is not JsonValue value || !value.TryGetValue<string>(out var entry)) continue;
            var parts = entry.Split('|', 2);
            if (parts.Length == 2 && parts[0].Trim().Length > 0 && File.Exists(parts[1]))
                result.Add((parts[0].Trim(), parts[1]));
        }
        return result;
    }

    /// <summary>Play time the island/launcher itself counted: game id -> (minutes, last played Unix seconds).</summary>
    public static Dictionary<string, (double Minutes, double LastPlayed)> GamePlay()
    {
        var result = new Dictionary<string, (double, double)>();
        if (Load() is not { } root || root["GamePlay"] is not JsonObject play) return result;
        foreach (var (id, node) in play)
        {
            if (node is not JsonArray pair) continue;
            result[id] = (Number(pair, 0), Number(pair, 1));
        }
        return result;
    }

    /// <summary>The library order, shared with the island's games tab.</summary>
    public static string GameSort() =>
        Load()?["GameSort"] is JsonValue value && value.TryGetValue<string>(out var sort) &&
        sort is "recent" or "name" or "played"
            ? sort
            : "recent";

    public static void AddManualGame(string name, string path) => Mutate(root =>
    {
        var list = root["ManualGames"] as JsonArray ?? new JsonArray();
        RemoveManualFrom(list, path);
        list.Add(name + "|" + path);
        root["ManualGames"] = list;
    });

    public static void RemoveManualGame(string path) => Mutate(root =>
    {
        if (root["ManualGames"] is JsonArray list) RemoveManualFrom(list, path);
    });

    /// <summary>A launch just happened: stamp "last played", keep the minutes.</summary>
    public static void TouchPlayed(string gameId) => Mutate(root =>
    {
        var pair = PlayPair(root, gameId);
        pair[1] = DateTimeOffset.Now.ToUnixTimeSeconds();
    });

    /// <summary>A watched session ended: add its minutes, keep the last-played stamp.</summary>
    public static void AddPlayMinutes(string gameId, double minutes) => Mutate(root =>
    {
        var pair = PlayPair(root, gameId);
        pair[0] = Number(pair, 0) + minutes;
    });

    public static void SetGameSort(string sort) => Mutate(root => root["GameSort"] = sort);

    /// <summary>An Epic folder the user pointed at by hand, or "" when none was chosen.</summary>
    public static string EpicFolder() =>
        Load()?["EpicFolder"] is JsonValue value && value.TryGetValue<string>(out var folder)
            ? folder.Trim()
            : "";

    public static void SetEpicFolder(string folder) => Mutate(root => root["EpicFolder"] = folder.Trim());

    /// <summary>Favorite game ids ("GameFavorites" in the shared file; the island carries it through).</summary>
    public static HashSet<string> GameFavorites()
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        if (Load() is not { } root || root["GameFavorites"] is not JsonArray list) return result;
        foreach (var item in list)
            if (item is JsonValue value && value.TryGetValue<string>(out var id) && id.Length > 0)
                result.Add(id);
        return result;
    }

    public static void ToggleFavorite(string gameId) => Mutate(root =>
    {
        var list = root["GameFavorites"] as JsonArray ?? new JsonArray();
        var existing = list.FirstOrDefault(item =>
            item is JsonValue value && value.TryGetValue<string>(out var id) && id == gameId);
        if (existing != null) list.Remove(existing);
        else list.Add(gameId);
        root["GameFavorites"] = list;
    });

    /// <summary>
    /// The island's look, read from the same settings.json so the launcher dresses like
    /// the island: dark/light, island colour, accent, theme id, season scene
    /// ("winter" etc.) and the New Year mode ("auto"/"on"/"off").
    /// </summary>
    public sealed record IslandLook(bool Dark, string IslandColor, string AccentColor,
        string ThemeId, string Scene, string NewYearMode);

    public static IslandLook Look()
    {
        var root = Load();
        string Text(string key, string fallback) =>
            root?[key] is JsonValue v && v.TryGetValue<string>(out var s) && s.Length > 0 ? s : fallback;
        bool dark = root?["DarkTheme"] is not JsonValue d || !d.TryGetValue<bool>(out var b) || b;
        return new IslandLook(dark, Text("IslandColor", "#000000"), Text("AccentColor", ""),
            Text("ThemeId", ""), Text("Scene", ""), Text("NewYearMode", "auto"));
    }

    // ---------- internals ----------

    private static void RemoveManualFrom(JsonArray list, string path)
    {
        for (var i = list.Count - 1; i >= 0; i--)
            if (list[i] is JsonValue value && value.TryGetValue<string>(out var entry) &&
                entry.EndsWith("|" + path, StringComparison.OrdinalIgnoreCase))
                list.RemoveAt(i);
    }

    private static JsonArray PlayPair(JsonObject root, string gameId)
    {
        var play = root["GamePlay"] as JsonObject ?? new JsonObject();
        root["GamePlay"] = play;
        if (play[gameId] is JsonArray pair && pair.Count >= 2) return pair;
        var fresh = new JsonArray(0.0, 0.0);
        play[gameId] = fresh;
        return fresh;
    }

    private static double Number(JsonArray pair, int index) =>
        index < pair.Count && pair[index] is JsonValue value && value.TryGetValue<double>(out var n)
            ? n
            : 0;

    /// <summary>The settings file as a JsonObject; empty when missing, null when present but unreadable.</summary>
    private static JsonObject? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new JsonObject();
            return JsonNode.Parse(File.ReadAllText(FilePath)) as JsonObject;
        }
        catch (Exception ex)
        {
            Log.Write("launcher: settings unreadable (" + ex.GetType().Name + ")");
            return null;
        }
    }

    private static void Mutate(Action<JsonObject> change)
    {
        lock (Gate)
        {
            var root = Load();
            if (root == null) return;   // never overwrite a settings file we could not read
            try
            {
                change(root);
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                var tmp = FilePath + ".launcher.tmp";
                File.WriteAllText(tmp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                File.Move(tmp, FilePath, overwrite: true);
            }
            catch (Exception ex)
            {
                Log.Write("launcher: settings not saved (" + ex.GetType().Name + ": " + ex.Message + ")");
            }
        }
    }
}
