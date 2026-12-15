using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;

namespace Lagoon.Services;

/// <summary>Serializes read/modify/replace of the shared settings by the island and launcher.</summary>
internal static class SharedSettingsFile
{
    private static readonly string[] LauncherKeys = ["ManualGames", "GamePlay", "GameSort", "EpicFolder", "GameFavorites"];

    internal static void WithLock(Action action)
    {
        using var mutex = new Mutex(false, @"Local\Lagoon.Settings.v1");
        bool held = false;
        try
        {
            try { held = mutex.WaitOne(TimeSpan.FromSeconds(2)); }
            catch (AbandonedMutexException) { held = true; }
            if (!held) throw new TimeoutException("Lagoon settings are busy.");
            action();
        }
        finally { if (held) mutex.ReleaseMutex(); }
    }

    // The Windows island no longer edits these keys. Its in-memory copy may be stale.
    internal static string PreserveLauncherData(string islandJson, string? currentJson)
    {
        if (currentJson == null) return islandJson;
        var island = JsonNode.Parse(islandJson) as JsonObject ?? throw new JsonException();
        var current = JsonNode.Parse(currentJson) as JsonObject ?? throw new JsonException();
        foreach (var key in LauncherKeys)
            if (current.TryGetPropertyValue(key, out var value)) island[key] = value?.DeepClone();
        return island.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    internal static void Replace(string path, string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tmp, json);
            File.Move(tmp, path, overwrite: true);
        }
        finally { try { File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
}
