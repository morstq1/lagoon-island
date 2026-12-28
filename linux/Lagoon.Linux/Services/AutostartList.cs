using System.IO;

namespace Lagoon.Services;

/// <summary>
/// Startup programs control: the freedesktop autostart folders
/// (~/.config/autostart for the user, /etc/xdg/autostart for everyone).
/// Nothing is disabled silently — the UI asks first, and the entry itself is
/// never deleted: a user entry gets X-GNOME-Autostart-enabled flipped, a
/// system entry gets a hidden user copy shadowing it (the desktop's own way).
/// systemd user services are honestly not listed.
/// </summary>
public static class AutostartList
{
    public sealed record Entry(string Name, string Command, string Source, bool Enabled, bool CanToggle);

    /// <summary>Kept from Windows (pure, unit-tested): first byte 2 = enabled, 3 = disabled.</summary>
    public static bool IsApproved(byte[]? value) => value == null || value.Length == 0 || value[0] != 3;

    public static byte[] ApprovedValue(bool enabled) =>
        enabled ? [2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0] : [3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    private static string UserDir => Path.Combine(
        Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } c && Path.IsPathRooted(c)
            ? c : Path.Combine(LinuxEnv.Home, ".config"), "autostart");
    private const string SystemDir = "/etc/xdg/autostart";

    private static readonly Dictionary<string, string> FilesByName = new();

    public static List<Entry> List()
    {
        var result = new List<Entry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        lock (FilesByName) FilesByName.Clear();
        foreach (var (folder, source) in new[]
                 {
                     (UserDir, "папка «Автозагрузка»"),
                     (SystemDir, "папка «Автозагрузка» (все)"),
                 })
        {
            try
            {
                if (!Directory.Exists(folder)) continue;
                foreach (var file in Directory.GetFiles(folder, "*.desktop"))
                {
                    var id = Path.GetFileName(file);
                    if (!seen.Add(id)) continue;   // the user copy shadows the system one
                    var fields = DesktopEntry.Read(file);
                    if (fields == null) continue;
                    var name = fields.GetValueOrDefault("Name", Path.GetFileNameWithoutExtension(file));
                    bool enabled = !fields.GetValueOrDefault("Hidden", "").Equals("true", StringComparison.OrdinalIgnoreCase)
                        && !fields.GetValueOrDefault("X-GNOME-Autostart-enabled", "").Equals("false", StringComparison.OrdinalIgnoreCase);
                    lock (FilesByName) FilesByName[name] = file;
                    result.Add(new Entry(name, fields.GetValueOrDefault("Exec", file), source, enabled, true));
                }
            }
            catch (Exception e) { Log.Write("autostart folder: " + e.Message); }
        }
        return result.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Flip an entry on/off. Returns false when the file could not be written.</summary>
    public static bool SetEnabled(Entry entry, bool enabled)
    {
        try
        {
            string? file;
            lock (FilesByName) FilesByName.TryGetValue(entry.Name, out file);
            if (file == null || !File.Exists(file)) return false;
            var text = File.ReadAllText(file);
            if (!file.StartsWith(UserDir, StringComparison.Ordinal))
            {
                // system entry: shadow it with a user copy carrying the switch
                Directory.CreateDirectory(UserDir);
                file = Path.Combine(UserDir, Path.GetFileName(file));
            }
            text = SetField(text, "X-GNOME-Autostart-enabled", enabled ? "true" : "false");
            text = SetField(text, "Hidden", enabled ? "false" : "true");
            File.WriteAllText(file, text);
            return true;
        }
        catch (Exception e) { Log.Write("autostart toggle: " + e.Message); return false; }
    }

    private static string SetField(string text, string key, string value)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        int at = lines.FindIndex(l => l.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase));
        if (at >= 0) lines[at] = key + "=" + value;
        else lines.Add(key + "=" + value);
        return string.Join("\n", lines);
    }
}

/// <summary>Minimal .desktop reader shared by the app/autostart services.</summary>
internal static class DesktopEntry
{
    /// <summary>Fields of the [Desktop Entry] group (first value wins), or null when unreadable.</summary>
    public static Dictionary<string, string>? Read(string path)
    {
        try
        {
            var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool inEntry = false;
            foreach (var raw in File.ReadLines(path))
            {
                var line = raw.Trim();
                if (line.StartsWith('[')) { inEntry = line.Equals("[Desktop Entry]", StringComparison.OrdinalIgnoreCase); continue; }
                if (!inEntry || line.StartsWith('#')) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var key = line[..eq].Trim();
                // Name[ru] and friends: keep the localised name for our language
                if (key.StartsWith("Name[", StringComparison.OrdinalIgnoreCase))
                {
                    var lang = key[5..^1];
                    if (lang == Loc.Lang) fields["Name"] = line[(eq + 1)..].Trim();
                    continue;
                }
                if (key.Contains('[')) continue;
                fields.TryAdd(key, line[(eq + 1)..].Trim());
            }
            return fields.Count > 0 ? fields : null;
        }
        catch { return null; }
    }

    /// <summary>Split an Exec line into argv, dropping %f/%u-style field codes (or filling one file/URL).</summary>
    public static List<string> ExecArgv(string exec, string? fileOrUrl = null)
    {
        var argv = new List<string>();
        var cur = new System.Text.StringBuilder();
        bool quoted = false, any = false;
        for (int i = 0; i < exec.Length; i++)
        {
            char c = exec[i];
            if (c == '\\' && i + 1 < exec.Length) { cur.Append(exec[++i]); any = true; continue; }
            if (c == '"') { quoted = !quoted; any = true; continue; }
            if (!quoted && char.IsWhiteSpace(c))
            {
                if (any) { argv.Add(cur.ToString()); cur.Clear(); any = false; }
                continue;
            }
            cur.Append(c); any = true;
        }
        if (any) argv.Add(cur.ToString());
        var result = new List<string>();
        foreach (var arg in argv)
        {
            if (arg is "%f" or "%F" or "%u" or "%U")
            {
                if (fileOrUrl != null) result.Add(fileOrUrl);
                continue;
            }
            if (arg == "%%") { result.Add("%"); continue; }
            if (arg.StartsWith('%')) continue;   // %i %c %k …: icon/name/desktop-file, not needed to launch
            result.Add(arg.Replace("%%", "%"));
        }
        return result;
    }
}
