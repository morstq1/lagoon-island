using System.IO;
using Avalonia.Media;

namespace Lagoon.Services;

/// <summary>Installed programs for the command bar: every .desktop entry the desktop itself would show.</summary>
public sealed class AppIndex
{
    public sealed record App(string Name, string Path);

    private List<App> _apps = [];
    private readonly Dictionary<string, IImage?> _icons = new();
    private Task? _loading;

    public Task EnsureLoadedAsync() => _loading ??= Task.Run(Load);

    /// <summary>Where .desktop entries live, user first (a user entry shadows a system one).</summary>
    internal static IEnumerable<string> DesktopDirs()
    {
        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } d && Path.IsPathRooted(d)
            ? d : Path.Combine(LinuxEnv.Home, ".local/share");
        yield return Path.Combine(dataHome, "applications");
        foreach (var dir in (Environment.GetEnvironmentVariable("XDG_DATA_DIRS") ?? "/usr/local/share:/usr/share")
                     .Split(':', StringSplitOptions.RemoveEmptyEntries))
            yield return Path.Combine(dir, "applications");
        yield return "/var/lib/flatpak/exports/share/applications";
        yield return Path.Combine(LinuxEnv.Home, ".local/share/flatpak/exports/share/applications");
        yield return "/var/lib/snapd/desktop/applications";
        yield return LinuxEnv.DesktopDir;
    }

    private void Load()
    {
        var found = new Dictionary<string, App>(StringComparer.OrdinalIgnoreCase);
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in DesktopDirs())
        {
            try
            {
                if (!Directory.Exists(root)) continue;
                foreach (var f in Directory.EnumerateFiles(root, "*.desktop", SearchOption.AllDirectories))
                {
                    if (!seenIds.Add(Path.GetFileName(f))) continue;
                    var fields = DesktopEntry.Read(f);
                    if (fields == null) continue;
                    if (fields.GetValueOrDefault("Type", "Application") != "Application") continue;
                    if (fields.GetValueOrDefault("NoDisplay", "").Equals("true", StringComparison.OrdinalIgnoreCase)) continue;
                    if (fields.GetValueOrDefault("Hidden", "").Equals("true", StringComparison.OrdinalIgnoreCase)) continue;
                    var name = fields.GetValueOrDefault("Name", Path.GetFileNameWithoutExtension(f));
                    if (name.Length == 0) continue;
                    if (name.Contains("uninstall", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("удал", StringComparison.OrdinalIgnoreCase)) continue;
                    found.TryAdd(name, new App(name, f));
                }
            }
            catch (Exception ex) { Log.Write("apps: desktop scan: " + ex.GetType().Name + ": " + ex.Message); }
        }
        _apps = found.Values.OrderBy(a => a.Name).ToList();
    }

    /// <summary>Display name of an indexed app.</summary>
    public string? NameOf(string path) => _apps.FirstOrDefault(a => a.Path.Equals(path, StringComparison.Ordinal))?.Name;

    /// <summary>Best matches first: starts-with, then word-starts-with, then contains.</summary>
    public List<App> Search(string q, int max = 5)
    {
        q = q.Trim();
        if (q.Length == 0) return [];
        return _apps
            .Select(a => (App: a, Score: Score(a.Name, q)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).ThenBy(x => x.App.Name.Length)
            .Take(max).Select(x => x.App).ToList();
    }

    private static int Score(string name, string q)
    {
        if (name.StartsWith(q, StringComparison.OrdinalIgnoreCase)) return 3;
        if (name.Split(' ', '-', '_').Any(w => w.StartsWith(q, StringComparison.OrdinalIgnoreCase))) return 2;
        return name.Contains(q, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
    }

    /// <summary>The program's own icon (cached).</summary>
    public IImage? Icon(string path)
    {
        if (_icons.TryGetValue(path, out var cached)) return cached;
        if (_icons.Count >= 256) _icons.Clear();   // bounded, like ShellIcons
        return _icons[path] = ShellIcons.Get(path, 32);
    }

    /// <summary>A packaged app (Flatpak/Snap export) — the Store-app analogue.</summary>
    public static bool IsStoreApp(string path) =>
        path.Contains("/flatpak/", StringComparison.Ordinal) || path.Contains("/snapd/", StringComparison.Ordinal);

    public static void Launch(string path)
    {
        try
        {
            if (path.EndsWith(".desktop", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
            {
                var fields = DesktopEntry.Read(path);
                var argv = fields != null && fields.TryGetValue("Exec", out var exec)
                    ? DesktopEntry.ExecArgv(exec) : [];
                if (argv.Count > 0)
                {
                    bool terminal = fields!.GetValueOrDefault("Terminal", "").Equals("true", StringComparison.OrdinalIgnoreCase);
                    if (terminal && LinuxEnv.FirstOf("x-terminal-emulator", "gnome-terminal", "konsole", "xfce4-terminal", "xterm") is { } term)
                        LinuxEnv.StartDetached(term, ["-e", .. argv]);
                    else
                        LinuxEnv.StartDetached(argv[0], argv.Skip(1));
                    return;
                }
            }
            LinuxEnv.Open(path);
        }
        catch (Exception ex) { Log.Write("apps: launch: " + ex.GetType().Name + ": " + ex.Message); }
    }
}
