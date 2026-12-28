using System.IO;
using System.Text.RegularExpressions;

namespace Lagoon.Services;

/// <summary>One of the user's own command-bar commands: a name to type, and what it opens.</summary>
public sealed class CustomCommand
{
    public string Name { get; set; } = "";
    /// <summary>A program, a site, a folder or a file — the kind is worked out from the value itself.</summary>
    public string Value { get; set; } = "";
}

public enum CustomCommandKind { Website, Program, Folder, File, Unknown }

/// <summary>
/// The user's own commands for the command bar: "почта" → a site, "фотошоп" → a program,
/// "документы" → a folder. The kind is guessed from the value; sites only ever open as plain
/// http(s) (see <see cref="SafeShell"/>), everything else via xdg-open / direct exec.
/// </summary>
public static class CustomCommands
{
    private static readonly string[] ProgramExtensions =
        [".desktop", ".sh", ".appimage", ".exe", ".bat", ".cmd", ".com", ".msi", ".lnk", ".appref-ms"];
    // a bare "notes.txt" is a file, not the site notes.txt: these endings never make a domain
    private static readonly string[] FileExtensions =
        [".txt", ".md", ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".rtf", ".odt",
         ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".svg", ".mp3", ".wav", ".flac", ".ogg",
         ".mp4", ".mkv", ".avi", ".mov", ".zip", ".rar", ".7z", ".json", ".xml", ".csv", ".log",
         ".url", ".ps1", ".py", ".js", ".html", ".htm"];

    /// <summary>Both fields filled in (after trimming) — anything else is not saved.</summary>
    public static bool IsValid(string? name, string? value) =>
        !string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(value);

    /// <summary>Does this command answer to what was typed in the command bar?</summary>
    public static bool Matches(CustomCommand command, string query) =>
        query.Trim().Length > 0 &&
        command.Name.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// What a value is, and the target to open: a site gets its https://, a path gets its %VARIABLES%
    /// and ~ expanded and its quotes dropped. <paramref name="exists"/>/<paramref name="isFolder"/>
    /// are injectable for tests; by default the real disk answers.
    /// </summary>
    public static (CustomCommandKind Kind, string Target) Classify(string? value,
        Func<string, bool>? exists = null, Func<string, bool>? isFolder = null)
    {
        exists ??= p => File.Exists(p) || Directory.Exists(p);
        isFolder ??= Directory.Exists;

        var v = (value ?? "").Trim().Trim('"').Trim();
        if (v.Length == 0) return (CustomCommandKind.Unknown, "");

        // a site, spelled out
        if (SafeShell.IsWebUrl(v, out var uri) && (uri!.Host.Contains('.') || uri.Host == "localhost"))
            return (CustomCommandKind.Website, uri.AbsoluteUri);
        if (Regex.IsMatch(v, @"^[a-zA-Z][a-zA-Z0-9+.-]*://")) return (CustomCommandKind.Unknown, v);

        var path = Expand(v);
        if (exists(path))
            return (isFolder(path) ? CustomCommandKind.Folder : KindOfFile(path), path);

        // a bare domain: example.com, www.example.com/page, example.com:8080
        if (!v.Contains(' ') && !v.Contains('\\') && IsDomain(v))
            return (CustomCommandKind.Website, "https://" + v);

        // path-like even though nothing is there (yet): a drive, a slash, a variable, a ~, an extension
        bool pathLike = v.Contains('\\') || v.Contains('/') || Regex.IsMatch(v, @"^[a-zA-Z]:") ||
                        v.StartsWith('%') || v.StartsWith('~');
        var ext = Path.GetExtension(v.TrimEnd('\\', '/')).ToLowerInvariant();
        if (pathLike)
        {
            if (v.EndsWith('\\') || v.EndsWith('/') || ext.Length == 0) return (CustomCommandKind.Folder, path);
            return (KindOfFile(v), path);
        }
        if (ext.Length > 0) return (KindOfFile(v), path);          // app.desktop, notes.txt
        if (!v.Contains(' ')) return (CustomCommandKind.Program, path);   // firefox — PATH finds it
        return (CustomCommandKind.Unknown, v);
    }

    private static CustomCommandKind KindOfFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ProgramExtensions.Contains(ext) ? CustomCommandKind.Program : CustomCommandKind.File;
    }

    private static bool IsDomain(string v)
    {
        var host = v.Split('/', '?', '#')[0];
        var colon = host.LastIndexOf(':');
        if (colon > 0 && host[(colon + 1)..].All(char.IsDigit)) host = host[..colon];
        if (!Regex.IsMatch(host, @"^[\w-]+(\.[\w-]+)+$")) return false;
        var tld = host[(host.LastIndexOf('.') + 1)..];
        if (tld.Length < 2 || !tld.All(char.IsLetter)) return false;
        var ext = "." + tld.ToLowerInvariant();
        // ".com" is both a program ending and a domain ending: a bare example.com is a site
        // (a program file that is really on disk was already caught by the exists check above)
        return ext == ".com" || (!ProgramExtensions.Contains(ext) && !FileExtensions.Contains(ext));
    }

    private static string Expand(string v)
    {
        if (v == "~" || v.StartsWith("~/") || v.StartsWith("~\\"))
            v = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), v[1..].TrimStart('/', '\\'));
        return Environment.ExpandEnvironmentVariables(v);
    }

    /// <summary>Open it: a site in the browser, a program started, a folder/file opened by the shell.</summary>
    public static bool Launch(string? value)
    {
        var (kind, target) = Classify(value);
        if (kind == CustomCommandKind.Unknown || target.Length == 0) return false;
        if (kind == CustomCommandKind.Website) return SafeShell.OpenUrl(target);
        try
        {
            if (kind == CustomCommandKind.Program)
            {
                if (target.EndsWith(".desktop", StringComparison.OrdinalIgnoreCase) && File.Exists(target))
                { AppIndex.Launch(target); return true; }
                var exe = target.Contains('/') ? target : LinuxEnv.Which(target);
                if (exe == null) return LinuxEnv.Open(target);
                return LinuxEnv.StartDetached(exe, [],
                    Path.GetDirectoryName(exe) is { Length: > 0 } d && Directory.Exists(d) ? d : null) != null;
            }
            return LinuxEnv.Open(target);
        }
        catch (Exception ex)
        {
            Log.Write("custom command: " + ex.GetType().Name);
            return false;
        }
    }
}
