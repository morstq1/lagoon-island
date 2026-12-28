using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace Lagoon.Services;

/// <summary>
/// Frames per second of the game in front, through MangoHud: the game runs
/// with MangoHud (Steam launch option "mangohud %command%", or
/// MANGOHUD=1), MangoHud logs a CSV, and we read the newest FPS from it.
/// There is no PresentMon-style system-wide present feed a normal user can
/// read on Linux, so a game without MangoHud honestly has no FPS here.
/// No root anywhere: <see cref="GrantAccess"/> only writes our MangoHud
/// config (logging on, into our folder) when the user has none.
/// </summary>
public sealed class FpsMeter : IDisposable
{
    private bool _running;
    private readonly string _sessionName;

    public FpsMeter(string sessionName = "LagoonFps") => _sessionName = sessionName;

    public bool Running => _running;

    /// <summary>MangoHud is not installed: the user needs to install it once (the AccessDenied of Windows).</summary>
    public bool AccessDenied { get; private set; }

    public static bool Installed => LinuxEnv.Has("mangohud") || File.Exists("/usr/lib/mangohud/libMangoHud.so")
        || Directory.Exists("/usr/lib64/mangohud") || Directory.Exists("/usr/lib/mangohud");

    public string? InstallHint => Installed ? null
        : L.T("Не установлен MangoHud. Поставьте его (sudo apt install mangohud) и запускайте игру через mangohud — в Steam: параметры запуска «mangohud %command%».");

    /// <summary>Where MangoHud writes its CSV logs for us.</summary>
    public static string LogFolder => Path.Combine(LinuxEnv.DataDir, "mangohud");

    public bool Start()
    {
        AccessDenied = !Installed;
        if (AccessDenied) { Log.Write("fps: mangohud not installed"); return false; }
        EnsureConfig();
        _running = true;
        return true;
    }

    public void Stop() => _running = false;

    /// <summary>
    /// Write ~/.config/MangoHud/MangoHud.conf with logging into our folder —
    /// only when the user has no config of their own (theirs is never touched;
    /// then logs are looked for in the usual places too).
    /// </summary>
    public static bool EnsureConfig()
    {
        try
        {
            Directory.CreateDirectory(LogFolder);
            var dir = Path.Combine(LinuxEnv.Home, ".config/MangoHud");
            var conf = Path.Combine(dir, "MangoHud.conf");
            if (File.Exists(conf)) return true;
            Directory.CreateDirectory(dir);
            File.WriteAllText(conf, $"""
                # Written by Lagoon so the island can read FPS. Delete or edit freely.
                fps
                frametime=0
                autostart_log=1
                log_interval=500
                output_folder={LogFolder}
                toggle_logging=Shift_L+F2
                toggle_hud=Shift_R+F12
                """);
            return true;
        }
        catch (Exception e) { Log.Write("fps: mangohud config: " + e.Message); return false; }
    }

    private static IEnumerable<string> LogFolders()
    {
        yield return LogFolder;
        yield return Path.Combine(LinuxEnv.Home, "MangoHud");
        yield return Path.Combine(LinuxEnv.Home, ".local/share/MangoHud");
        // a user's own output_folder from their config
        string? userFolder = null;
        try
        {
            var conf = Path.Combine(LinuxEnv.Home, ".config/MangoHud/MangoHud.conf");
            if (File.Exists(conf))
                foreach (var line in File.ReadLines(conf))
                {
                    var t = line.Trim();
                    if (t.StartsWith("output_folder=", StringComparison.OrdinalIgnoreCase))
                        userFolder = t[14..].Trim().Replace("~", LinuxEnv.Home);
                }
        }
        catch { /* unreadable config */ }
        if (userFolder != null) yield return userFolder;
    }

    /// <summary>Parse a MangoHud CSV tail: the last fps value (pure, unit-tested).</summary>
    internal static int? ParseCsvFps(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        int fpsCol = -1;
        int? last = null;
        foreach (var line in lines)
        {
            var f = line.Split(',');
            if (fpsCol < 0)
            {
                for (int i = 0; i < f.Length; i++)
                    if (f[i].Trim().Equals("fps", StringComparison.OrdinalIgnoreCase)) fpsCol = i;
                continue;
            }
            if (fpsCol < f.Length
                && double.TryParse(f[fpsCol].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
                && v > 0)
                last = (int)Math.Round(v);
        }
        return last;
    }

    /// <summary>The newest log's FPS and the program name in its file name, when fresh.</summary>
    private (string App, int Fps)? NewestLog()
    {
        FileInfo? newest = null;
        foreach (var folder in LogFolders())
        {
            try
            {
                if (!Directory.Exists(folder)) continue;
                foreach (var file in Directory.EnumerateFiles(folder, "*.csv"))
                {
                    var info = new FileInfo(file);
                    if (newest == null || info.LastWriteTimeUtc > newest.LastWriteTimeUtc) newest = info;
                }
            }
            catch { /* unreadable folder */ }
        }
        if (newest == null || (DateTime.UtcNow - newest.LastWriteTimeUtc).TotalSeconds > 5) return null;
        try
        {
            // tail only: the log grows all session
            using var fs = new FileStream(newest.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            long from = Math.Max(0, fs.Length - 65536);
            fs.Seek(from, SeekOrigin.Begin);
            var text = new StreamReader(fs).ReadToEnd();
            if (from > 0)
            {
                // the header is at the top; fetch it separately for the fps column
                fs.Seek(0, SeekOrigin.Begin);
                var head = new StreamReader(fs).ReadLine() ?? "";
                // MangoHud writes two header lines (system info, then columns)
                var second = new StreamReader(fs).ReadLine() ?? "";
                text = head + "\n" + second + "\n" + text;
            }
            var fps = ParseCsvFps(text);
            if (fps == null) return null;
            // "MangoHud-<app>-<date>.csv" / "<app>_<date>.csv": the app name is best-effort
            var name = Path.GetFileNameWithoutExtension(newest.Name);
            if (name.StartsWith("MangoHud-", StringComparison.OrdinalIgnoreCase)) name = name[9..];
            var app = name.Split('-', '_')[0];
            return (app, fps.Value);
        }
        catch { return null; }
    }

    /// <summary>
    /// FPS for this process, or null when it isn't presenting through
    /// MangoHud. The CSV has no pid, so the match is by program name —
    /// stated plainly: two instances of one game share the number.
    /// </summary>
    public int? FpsOf(int pid)
    {
        if (!_running) return null;
        var log = NewestLog();
        if (log == null) return null;
        string procName;
        try { using var p = Process.GetProcessById(pid); procName = p.ProcessName; }
        catch { return null; }
        return log.Value.App.Contains(procName, StringComparison.OrdinalIgnoreCase)
            || procName.Contains(log.Value.App, StringComparison.OrdinalIgnoreCase)
            ? log.Value.Fps : null;
    }

    /// <summary>Full-screen programs that are never games.</summary>
    public static readonly string[] NotGames =
        ["chrome", "chromium", "msedge", "firefox", "librewolf", "opera", "brave", "vivaldi", "yandex",
         "browser", "explorer", "Lagoon", "gnome-shell", "kwin_wayland", "kwin_x11", "plasmashell",
         "xfce4-panel", "nautilus", "dolphin", "telegram", "discord", "spotify", "mpv", "vlc"];

    /// <summary>Does this program get the FPS pill while it is full-screen in front?</summary>
    public static bool CountsAsGame(string processName, string path, bool onlyListed, IEnumerable<string> listed)
    {
        if (NotGames.Contains(processName, StringComparer.OrdinalIgnoreCase)) return false;
        return !onlyListed || AppList.Contains(listed, processName, path);
    }

    /// <summary>FPS of every process presenting through MangoHud right now (for the helper).</summary>
    public Dictionary<int, int> All()
    {
        var d = new Dictionary<int, int>();
        var log = NewestLog();
        if (log == null) return d;
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.ProcessName.Contains(log.Value.App, StringComparison.OrdinalIgnoreCase)
                    || log.Value.App.Contains(p.ProcessName, StringComparison.OrdinalIgnoreCase))
                    d[p.Id] = log.Value.Fps;
            }
            catch { /* exited meanwhile */ }
            finally { p.Dispose(); }
        }
        return d;
    }

    // ------------------------------------------------------------------ the helper (same file protocol as Windows)

    /// <summary>Where the helper writes {pid: fps} twice a second.</summary>
    public static string HelperFile => Path.Combine(Path.GetDirectoryName(ClaudeBridge.TokenPath)!, "fps-helper.json");

    /// <summary>Measures FPS and hands the numbers through a small file. Ends with Lagoon.</summary>
    public static void RunHelper(int parentPid)
    {
        Log.Write($"fps helper: started for {parentPid}");
        using var meter = new FpsMeter("LagoonFpsHelper");
        if (!meter.Start()) { Log.Write($"fps helper: no mangohud (denied={meter.AccessDenied})"); return; }
        Process? parent;
        try { parent = Process.GetProcessById(parentPid); } catch { Log.Write("fps helper: Lagoon is gone"); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(HelperFile)!);
        while (!parent.HasExited)
        {
            try
            {
                var json = System.Text.Json.JsonSerializer.Serialize(meter.All().ToDictionary(k => k.Key.ToString(), k => k.Value));
                var tmp = HelperFile + ".tmp";
                if (IsLink(tmp) || IsLink(HelperFile) || IsLink(Path.GetDirectoryName(HelperFile)!)) { Log.Write("fps helper: a link in the way, stopping"); return; }
                File.WriteAllText(tmp, json);
                File.Move(tmp, HelperFile, true);
            }
            catch (Exception ex) { Log.Error("fps helper: write", ex); }
            Thread.Sleep(500);
        }
        try { File.Delete(HelperFile); } catch { /* already gone */ }
    }

    private static bool IsLink(string path)
    {
        try { return (File.Exists(path) || Directory.Exists(path)) && File.ResolveLinkTarget(path, false) != null; }
        catch { return true; }
    }

    /// <summary>FPS of a process from the helper's file, when the helper is running.</summary>
    public static int? FromHelper(int pid)
    {
        try
        {
            var f = new FileInfo(HelperFile);
            if (!f.Exists || (DateTime.UtcNow - f.LastWriteTimeUtc).TotalSeconds > 3) return null;
            var d = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(HelperFile));
            return d != null && d.TryGetValue(pid.ToString(), out var v) ? v : null;
        }
        catch { return null; }
    }

    public static bool HelperAlive()
    {
        try { var f = new FileInfo(HelperFile); return f.Exists && (DateTime.UtcNow - f.LastWriteTimeUtc).TotalSeconds <= 3; }
        catch { return false; }
    }

    /// <summary>Start the helper (no elevation needed on Linux).</summary>
    public static bool StartHelper() =>
        LinuxEnv.StartDetached(LinuxEnv.SelfExe, ["--fps-helper", Environment.ProcessId.ToString()]) != null;

    /// <summary>Kept for the CLI shape: no grant step exists on Linux.</summary>
    public static int RunGrant(string[] args) => EnsureConfig() ? 0 : 1;

    /// <summary>Write our MangoHud config (no root, no prompt).</summary>
    public static bool GrantAccess() => EnsureConfig();

    public void Dispose() => Stop();
}
