using System.IO;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Lagoon.Services;

/// <summary>
/// Icons the way the desktop draws them: the Icon= of a .desktop entry looked
/// up in the icon themes (~/.local/share/icons, /usr/share/icons/hicolor at
/// the closest size, /usr/share/pixmaps). PNG loads directly; SVG goes
/// through rsvg-convert when it is installed, otherwise that icon is honestly
/// absent. Folders get the theme's folder icon.
/// </summary>
public static class ShellIcons
{
    private static readonly Dictionary<(string, int), IImage?> Cache = new();

    public static IImage? Get(string path, int size)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue((path, size), out var hit)) return hit;
            if (Cache.Count >= 256) Cache.Clear();   // icons re-read cheaply; the cache must not grow all day
        }
        IImage? result = null;
        try { result = Load(path, size); }
        catch { /* no icon */ }
        lock (Cache) return Cache[(path, size)] = result;
    }

    private static IImage? Load(string path, int size)
    {
        if (Directory.Exists(path)) return ByName("folder", size) ?? ByName("inode-directory", size);
        if (path.EndsWith(".desktop", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
        {
            var fields = DesktopEntry.Read(path);
            if (fields != null && fields.TryGetValue("Icon", out var icon) && icon.Length > 0)
                return icon.Contains('/') ? FromFile(icon, size) : ByName(icon, size);
            return null;
        }
        if (File.Exists(path) && IsImage(path)) return FromFile(path, size);
        // a program path: find its .desktop entry by Exec, else try its name as an icon name
        var name = Path.GetFileNameWithoutExtension(path);
        foreach (var dir in AppIndex.DesktopDirs())
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var file in Directory.EnumerateFiles(dir, "*.desktop"))
                {
                    var fields = DesktopEntry.Read(file);
                    if (fields == null || !fields.TryGetValue("Exec", out var exec)) continue;
                    var argv = DesktopEntry.ExecArgv(exec);
                    if (argv.Count > 0 && (argv[0] == path || Path.GetFileName(argv[0]) == Path.GetFileName(path)))
                        return Get(file, size);
                }
            }
            catch { /* unreadable folder */ }
        }
        return ByName(name, size);
    }

    private static bool IsImage(string path) =>
        path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".xpm", StringComparison.OrdinalIgnoreCase);

    /// <summary>An icon by theme name ("firefox", "folder") at about <paramref name="size"/> px.</summary>
    public static IImage? ByName(string name, int size)
    {
        if (name.Length == 0) return null;
        if (name.Contains('/')) return FromFile(name, size);
        foreach (var file in Candidates(name, size))
        {
            var img = FromFile(file, size);
            if (img != null) return img;
        }
        return null;
    }

    private static IEnumerable<string> Candidates(string name, int size)
    {
        var roots = new[]
        {
            Path.Combine(LinuxEnv.Home, ".local/share/icons"),
            Path.Combine(LinuxEnv.Home, ".icons"),
            "/usr/local/share/icons",
            "/usr/share/icons",
        };
        // closest size first, then bigger, then scalable, then anything
        var sizes = new[] { size, 64, 48, 128, 256, 32, 24, 16, 512 }.Distinct().ToArray();
        foreach (var root in roots)
        {
            if (!Directory.Exists(root)) continue;
            foreach (var theme in Themes(root))
            {
                foreach (var s in sizes)
                    foreach (var ctx in new[] { "apps", "places", "mimetypes", "devices", "categories", "status" })
                        foreach (var ext in new[] { ".png", ".svg" })
                        {
                            var p = Path.Combine(theme, $"{s}x{s}", ctx, name + ext);
                            if (File.Exists(p)) yield return p;
                        }
                foreach (var ctx in new[] { "apps", "places", "mimetypes", "devices" })
                    foreach (var ext in new[] { ".svg", ".png" })
                    {
                        var p = Path.Combine(theme, "scalable", ctx, name + ext);
                        if (File.Exists(p)) yield return p;
                    }
            }
        }
        foreach (var ext in new[] { ".png", ".svg", ".xpm" })
        {
            var p = Path.Combine("/usr/share/pixmaps", name + ext);
            if (File.Exists(p)) yield return p;
        }
    }

    private static IEnumerable<string> Themes(string root)
    {
        // hicolor is the fallback every theme inherits; the user's theme first when we can tell
        var current = CurrentTheme();
        var dirs = new List<string>();
        try { dirs.AddRange(Directory.EnumerateDirectories(root)); } catch { /* unreadable */ }
        return dirs.OrderBy(d =>
        {
            var n = Path.GetFileName(d);
            return n.Equals(current, StringComparison.OrdinalIgnoreCase) ? 0
                : n.Equals("hicolor", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
        });
    }

    private static volatile string? _theme;
    private static int _themeProbing;
    private static string CurrentTheme()
    {
        // never block icon lookup (UI) on gsettings: order by hicolor until the
        // background probe lands, then by the real theme
        if (_theme is { } known) return known;
        if (Interlocked.Exchange(ref _themeProbing, 1) == 0)
            Task.Run(() =>
            {
                try
                {
                    var r = LinuxEnv.Run("gsettings", ["get", "org.gnome.desktop.interface", "icon-theme"], 2000);
                    _theme = r.Ok ? r.Out.Trim().Trim('\'') : "";
                }
                catch { _theme = ""; }
            });
        return "";
    }

    private static IImage? FromFile(string file, int size)
    {
        if (!File.Exists(file)) return null;
        if (file.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
        {
            // no SVG renderer in the island: rsvg-convert if present, else no icon (honest)
            if (!LinuxEnv.Has("rsvg-convert")) return null;
            var tmp = Path.Combine(Path.GetTempPath(), "lagoon-icon-" + Guid.NewGuid().ToString("N") + ".png");
            var r = LinuxEnv.Run("rsvg-convert", ["-w", size.ToString(), "-h", size.ToString(), "-o", tmp, file], 5000);
            if (!r.Ok || !File.Exists(tmp)) return null;
            try { return new Bitmap(tmp); }
            finally { try { File.Delete(tmp); } catch { /* temp */ } }
        }
        if (file.EndsWith(".xpm", StringComparison.OrdinalIgnoreCase)) return null;
        try { return new Bitmap(file); }
        catch { return null; }
    }
}
