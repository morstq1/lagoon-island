using System.IO;
using System.Text.Json;
using Lagoon.Services;

namespace LagoonLauncher;

/// <summary>
/// Instant start: the last scanned library in a plain JSON cache
/// (%LOCALAPPDATA%\Lagoon\library-cache.json). The launcher shows it immediately
/// while the real scan runs; a failed scan keeps the cached games instead of
/// an empty window. No database, no extra dependencies.
/// </summary>
public static class LibraryCache
{
    private const long MaxCacheBytes = 32 * 1024 * 1024;

    public sealed record Snapshot(DateTimeOffset SavedAt, List<GameEntry> Games);

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Lagoon", "library-cache.json");

    public static string Serialize(IReadOnlyList<GameEntry> games) =>
        JsonSerializer.Serialize(new Snapshot(DateTimeOffset.UtcNow, [.. games]));

    /// <summary>Corrupt or foreign JSON is an empty cache, never a crash.</summary>
    public static List<GameEntry> Deserialize(string json)
    {
        try
        {
            var snapshot = JsonSerializer.Deserialize<Snapshot>(json);
            return snapshot?.Games?.Where(g => g != null && !string.IsNullOrWhiteSpace(g.Id)
                    && !string.IsNullOrWhiteSpace(g.Name) && !string.IsNullOrWhiteSpace(g.Source)
                    && !string.IsNullOrWhiteSpace(g.LaunchTarget))
                .DistinctBy(g => g.Id, StringComparer.Ordinal).ToList() ?? [];
        }
        catch (JsonException) { return []; }
    }

    public static List<GameEntry> Load(string? path = null)
    {
        try
        {
            path ??= DefaultPath;
            return File.Exists(path) && new FileInfo(path).Length <= MaxCacheBytes ? Deserialize(File.ReadAllText(path)) : [];
        }
        catch (Exception ex) { Log.Write("launcher: library cache load " + ex.Message); return []; }
    }

    public static void Save(IReadOnlyList<GameEntry> games, string? path = null)
    {
        try
        {
            path ??= DefaultPath;
            SharedSettingsFile.Replace(path, Serialize(games));
        }
        catch (Exception ex) { Log.Write("launcher: library cache save " + ex.Message); }
    }
}
