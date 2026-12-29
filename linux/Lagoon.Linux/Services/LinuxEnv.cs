using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Lagoon.Services;

/// <summary>
/// Linux plumbing shared by the services: XDG folders, finding and running
/// external tools, opening files/URLs, session detection. External tools are
/// always optional — a service that needs one checks <see cref="Has"/> first
/// and tells the user what to install instead of crashing.
/// Secrets live only under ~/.config/lagoon-linux (0600), never in code.
/// </summary>
internal static class LinuxEnv
{
    public static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private static string Xdg(string env, string fallback) =>
        Environment.GetEnvironmentVariable(env) is { Length: > 0 } v && Path.IsPathRooted(v)
            ? v : Path.Combine(Home, fallback);

    /// <summary>~/.config/lagoon-linux — settings and secrets.</summary>
    public static string ConfigDir => Path.Combine(Xdg("XDG_CONFIG_HOME", ".config"), "lagoon-linux");
    /// <summary>~/.local/share/lagoon-linux — downloaded tools, zapret, caches of data.</summary>
    public static string DataDir => Path.Combine(Xdg("XDG_DATA_HOME", ".local/share"), "lagoon-linux");
    /// <summary>~/.cache/lagoon-linux.</summary>
    public static string CacheDir => Path.Combine(Xdg("XDG_CACHE_HOME", ".cache"), "lagoon-linux");
    public static string ToolsDir => Path.Combine(DataDir, "tools");

    public static string EnsureDir(string dir, bool priv = false)
    {
        Directory.CreateDirectory(dir);
        if (priv) Chmod(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return dir;
    }

    public static void Chmod(string path, UnixFileMode mode)
    {
        try { if (OperatingSystem.IsLinux()) File.SetUnixFileMode(path, mode); } catch { /* filesystem without modes */ }
    }

    /// <summary>Write a file only the user can read (0600), atomically.</summary>
    public static void WritePrivate(string path, string text) =>
        WritePrivate(path, new UTF8Encoding(false).GetBytes(text));

    public static void WritePrivate(string path, byte[] bytes)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        EnsureDir(directory, priv: true);
        var tmp = Path.Combine(directory, $".lagoon-{Guid.NewGuid():N}.tmp");
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (OperatingSystem.IsLinux())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        bool created = false;
        try
        {
            using (var stream = new FileStream(tmp, options))
            {
                created = true;
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            Chmod(tmp, UnixFileMode.UserRead | UnixFileMode.UserWrite);   // belt & braces for filesystems ignoring create mode
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            if (created) try { File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    // ------------------------------------------------------------------ session

    public static bool IsWayland => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"))
        || (Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") ?? "").Equals("wayland", StringComparison.OrdinalIgnoreCase);
    public static bool IsX11 => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"));
    public static string Desktop => Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "";
    public static bool IsGnome => Desktop.Contains("GNOME", StringComparison.OrdinalIgnoreCase);
    public static bool IsKde => Desktop.Contains("KDE", StringComparison.OrdinalIgnoreCase)
        || Desktop.Contains("plasma", StringComparison.OrdinalIgnoreCase);

    /// <summary>The running binary: the AppImage file when inside one, else the process path.</summary>
    public static string SelfExe => Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } a
        ? a : Environment.ProcessPath ?? "Lagoon";
    public static bool IsAppImage => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("APPIMAGE"));

    // ------------------------------------------------------------------ user folders (xdg-user-dirs)

    private static readonly Dictionary<string, string> UserDirCache = new();

    public static string UserDir(string key, string fallbackName)
    {
        lock (UserDirCache)
        {
            if (UserDirCache.TryGetValue(key, out var hit)) return hit;
            string? found = null;
            try
            {
                var file = Path.Combine(Xdg("XDG_CONFIG_HOME", ".config"), "user-dirs.dirs");
                if (File.Exists(file))
                    foreach (var line in File.ReadAllLines(file))
                    {
                        var t = line.Trim();
                        if (!t.StartsWith($"XDG_{key}_DIR=", StringComparison.Ordinal)) continue;
                        var v = t[(key.Length + 9)..].Trim().Trim('"');
                        found = v.Replace("$HOME", Home);
                        break;
                    }
            }
            catch { /* fall through to the default name */ }
            var dir = string.IsNullOrWhiteSpace(found) ? Path.Combine(Home, fallbackName) : found;
            return UserDirCache[key] = dir;
        }
    }

    public static string DownloadsDir => UserDir("DOWNLOAD", "Downloads");
    public static string PicturesDir => UserDir("PICTURES", "Pictures");
    public static string VideosDir => UserDir("VIDEOS", "Videos");
    public static string DocumentsDir => UserDir("DOCUMENTS", "Documents");
    public static string DesktopDir => UserDir("DESKTOP", "Desktop");
    public static string MusicDir => UserDir("MUSIC", "Music");

    // ------------------------------------------------------------------ tools

    private static readonly Dictionary<string, string?> WhichCache = new();

    /// <summary>Full path of a tool on PATH, or null. Cached; a tool installed mid-run is found after a restart.</summary>
    public static string? Which(string name)
    {
        if (name.Contains('/')) return File.Exists(name) ? name : null;
        lock (WhichCache)
        {
            if (WhichCache.TryGetValue(name, out var hit)) return hit;
            string? found = null;
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries))
            {
                var p = Path.Combine(dir, name);
                try
                {
                    if (File.Exists(p) && OperatingSystem.IsLinux() && (File.GetUnixFileMode(p) & UnixFileMode.UserExecute) != 0) { found = p; break; }
                }
                catch { /* unreadable PATH entry */ }
            }
            return WhichCache[name] = found;
        }
    }

    public static bool Has(string name) => Which(name) != null;
    public static string? FirstOf(params string[] names) => names.FirstOrDefault(Has);

    /// <summary>Honest install hint for a missing tool, in the user's words.</summary>
    public static string Hint(string tool, string package) =>
        L.F("Не установлен {0}. Поставьте его: sudo apt install {1} (или пакет {1} в вашем дистрибутиве).", tool, package);

    public sealed record RunResult(int Code, string Out, string Err)
    {
        public bool Ok => Code == 0;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> UiRunLogged = new();

    /// <summary>Run a tool and collect its output. Never throws: a missing tool is code -1.
    /// Synchronous: callers on the UI thread freeze the island for the tool's whole
    /// lifetime, so those are logged (once a minute per tool) to be found and moved
    /// to the background — a frozen pill on GNOME was exactly this.</summary>
    public static RunResult Run(string name, IEnumerable<string> args, int timeoutMs = 10000, string? input = null,
        IDictionary<string, string>? env = null)
    {
        try
        {
            if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
            {
                long now = Environment.TickCount64;
                if (!UiRunLogged.TryGetValue(name, out var last) || now - last > 60000)
                {
                    UiRunLogged[name] = now;
                    Log.Write($"sync tool on ui thread: {name} (timeout {timeoutMs} ms)\n" +
                        string.Join("\n", Environment.StackTrace.Split('\n').Skip(2).Take(8)));
                }
            }
        }
        catch { /* diagnostics must never break the call */ }
        return RunCoreAsync(name, args, timeoutMs, input, env).GetAwaiter().GetResult();
    }

    public static Task<RunResult> RunAsync(string name, IEnumerable<string> args, int timeoutMs = 10000, string? input = null) =>
        RunCoreAsync(name, args, timeoutMs, input, env: null);

    private static async Task<RunResult> RunCoreAsync(string name, IEnumerable<string> args, int timeoutMs,
        string? input, IDictionary<string, string>? env)
    {
        var exe = Which(name) ?? (name.Contains('/') && File.Exists(name) ? name : null);
        if (exe == null) return new RunResult(-1, "", name + " not found");
        try
        {
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                RedirectStandardInput = input != null,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            if (env != null) foreach (var kv in env) psi.Environment[kv.Key] = kv.Value;
            using var timeout = new CancellationTokenSource(timeoutMs);
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("did not start");
            // Start draining both pipes before writing stdin: some tools echo while still reading.
            var outTask = p.StandardOutput.ReadToEndAsync(timeout.Token);
            var errTask = p.StandardError.ReadToEndAsync(timeout.Token);
            var inTask = input == null ? Task.CompletedTask : WriteInputAsync(p, input, timeout.Token);
            try
            {
                await Task.WhenAll(p.WaitForExitAsync(timeout.Token), outTask, errTask, inTask)
                    .WaitAsync(timeout.Token).ConfigureAwait(false);
                return new RunResult(p.ExitCode, outTask.Result, errTask.Result);
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                try { p.Kill(entireProcessTree: true); } catch { /* already gone */ }
                return new RunResult(-2, "", "timeout");
            }
        }
        catch (Exception e) { return new RunResult(-1, "", e.Message); }
    }

    private static async Task WriteInputAsync(Process process, string input, CancellationToken token)
    {
        // Unix pipe back-pressure must never leave the caller blocked past the operation deadline.
        try
        {
            await process.StandardInput.WriteAsync(input.AsMemory(), token).ConfigureAwait(false);
            await process.StandardInput.FlushAsync(token).ConfigureAwait(false);
            process.StandardInput.Close();
        }
        catch (IOException) { /* child stopped reading; keep its actual status and stderr */ }
    }

    /// <summary>Start a tool detached (a player, a recorder). Null when it is not installed.</summary>
    public static Process? StartDetached(string name, IEnumerable<string> args, string? workDir = null)
    {
        var exe = Which(name) ?? (name.Contains('/') && File.Exists(name) ? name : null);
        if (exe == null) return null;
        try
        {
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            if (workDir != null) psi.WorkingDirectory = workDir;
            return Process.Start(psi);
        }
        catch (Exception e) { Log.Write($"start {name}: {e.Message}"); return null; }
    }

    /// <summary>Start a tool with stdin/stdout piped (parec/pacat and friends).</summary>
    public static Process? StartPiped(string name, IEnumerable<string> args)
    {
        var exe = Which(name) ?? (name.Contains('/') && File.Exists(name) ? name : null);
        if (exe == null) return null;
        try
        {
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            var proc = Process.Start(psi);
            if (proc != null)
                _ = Task.Run(() => { try { proc.StandardError.ReadToEnd(); } catch { /* drain */ } });
            return proc;
        }
        catch (Exception e) { Log.Write($"start {name}: {e.Message}"); return null; }
    }

    /// <summary>Open a file, folder or URL with the desktop's default handler (xdg-open).</summary>
    public static bool Open(string target)
    {
        if (StartDetached("xdg-open", [target]) != null) return true;
        if (StartDetached("gio", ["open", target]) != null) return true;
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); return true; }
        catch (Exception e) { Log.Write("open: " + e.Message); return false; }
    }

    /// <summary>Show a file selected in the file manager where the manager supports it, else open its folder.</summary>
    public static void Reveal(string path)
    {
        // org.freedesktop.FileManager1.ShowItems is what Nautilus/Dolphin/Thunar answer
        var uri = new Uri(Path.GetFullPath(path)).AbsoluteUri;
        var r = Run("dbus-send", ["--session", "--print-reply", "--dest=org.freedesktop.FileManager1",
            "/org/freedesktop/FileManager1", "org.freedesktop.FileManager1.ShowItems",
            $"array:string:{uri}", "string:"], 4000);
        if (r.Ok) return;
        Open(Path.GetDirectoryName(Path.GetFullPath(path)) ?? Home);
    }

    public static void Notify(string title, string body)
    {
        if (Has("notify-send")) StartDetached("notify-send", ["-a", "Lagoon", title, body]);
    }

    /// <summary>Single-quote a string for /bin/sh.</summary>
    public static string ShellQuote(string s) => "'" + s.Replace("'", "'\\''") + "'";

    /// <summary>pkexec command for the rare step that truly needs root; null when pkexec is absent.</summary>
    public static Process? StartElevated(IEnumerable<string> args) =>
        Has("pkexec") ? StartDetached("pkexec", args) : null;

    public static bool IsRoot => geteuid() == 0;

    [DllImport("libc")] private static extern uint geteuid();
    [DllImport("libc", SetLastError = true)] internal static extern int kill(int pid, int sig);
    internal const int SigTerm = 15, SigInt = 2, SigKill = 9;

    /// <summary>Send a signal; false when the process is gone or not ours.</summary>
    public static bool Signal(int pid, int sig)
    {
        try { return kill(pid, sig) == 0; } catch { return false; }
    }
}
