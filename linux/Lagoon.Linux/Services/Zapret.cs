using System.Diagnostics;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Lagoon.Services;

/// <summary>
/// Zapret on Linux (bol-van/zapret): download into ~/.local/share/lagoon-linux/zapret,
/// pick a strategy, run it. Two engines, honestly different:
///  - tpws as a local SOCKS5 proxy — no root, but apps must use the proxy
///    (127.0.0.1:1080); transparent mode would need iptables/root.
///  - nfqws transparently via iptables NFQUEUE — needs root, asked once
///    through pkexec (Lagoon --zapret-install), rules are removed on stop.
/// A Flowseal (Windows) folder is still recognised for its lists/settings
/// files (Game Filter, IPSet, fakes), and its .bat strategies are listed;
/// the engine that runs is always the Linux one.
/// </summary>
public static class Zapret
{
    public const string Repo = "Flowseal/zapret-discord-youtube";
    public const string LinuxRepo = "bol-van/zapret";
    public const string ServiceName = "zapret";
    private const string IpsetSentinel = "203.0.113.113/32";
    private const int QueueNum = 200;
    public const int SocksPort = 1080;

    private static string StatePath => Path.Combine(LinuxEnv.ConfigDir, "zapret-state.json");
    private static string PidPath => Path.Combine(LinuxEnv.ConfigDir, "zapret.pid");

    // ------------------------------------------------------------------ strategies

    public sealed record Strategy(string Name, string FileName);

    /// <summary>Strategy files of a folder: every top-level .bat except service*.bat,
    /// general first, then ALT, ALT2 … by number, then the other variants by name.</summary>
    public static List<Strategy> StrategiesIn(IEnumerable<string> fileNames)
    {
        var list = new List<Strategy>();
        foreach (var f in fileNames)
        {
            var name = Path.GetFileName(f);
            if (!name.EndsWith(".bat", StringComparison.OrdinalIgnoreCase)) continue;
            if (name.StartsWith("service", StringComparison.OrdinalIgnoreCase)) continue;
            list.Add(new Strategy(Path.GetFileNameWithoutExtension(name), name));
        }
        list.Sort((a, b) =>
        {
            var ka = SortKey(a.Name);
            var kb = SortKey(b.Name);
            return ka != kb ? ka.CompareTo(kb) : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        });
        return list;
    }

    /// <summary>general = 0, general (ALT) = 1, general (ALTn) = n, other general (…) = 1000, the rest = 2000.</summary>
    public static int SortKey(string name)
    {
        var n = name.Trim();
        if (n.Equals("general", StringComparison.OrdinalIgnoreCase)) return 0;
        var m = Regex.Match(n, @"^general\s*\(ALT(\d*)\)$", RegexOptions.IgnoreCase);
        if (m.Success) return m.Groups[1].Value.Length == 0 ? 1 : int.Parse(m.Groups[1].Value);
        if (n.StartsWith("general", StringComparison.OrdinalIgnoreCase)) return 1000;
        return 2000;
    }

    /// <summary>Built-in Linux presets when the folder has no Flowseal .bat strategies.</summary>
    public static readonly Strategy[] LinuxPresets =
    [
        new("general (nfqws)", "preset:nfqws-general"),
        new("general (ALT)", "preset:nfqws-alt"),
        new("tpws (без root, SOCKS5)", "preset:tpws-socks"),
    ];

    public static List<Strategy> Strategies(string folder)
    {
        try
        {
            var bats = StrategiesIn(Directory.GetFiles(folder, "*.bat"));
            return bats.Count > 0 ? bats : LinuxPresets.ToList();
        }
        catch { return LinuxPresets.ToList(); }
    }

    private static string[] PresetArgs(string folder, string preset)
    {
        var args = new List<string>();
        string? hostlist = new[]
        {
            Path.Combine(folder, "lists", "list-general.txt"),
            Path.Combine(folder, "hostlist.txt"),
            Path.Combine(folder, "ipset", "zapret-hosts.txt"),
        }.FirstOrDefault(File.Exists);
        switch (preset)
        {
            case "preset:nfqws-alt":
                args.AddRange(["--dpi-desync=fake,disorder2", "--dpi-desync-autottl=2",
                               "--dpi-desync-fooling=md5sig", "--dpi-desync-repeats=6"]);
                break;
            case "preset:tpws-socks":
                args.AddRange(["--socks", $"--port={SocksPort}", "--disorder", "--oob"]);
                break;
            default:   // nfqws-general and Flowseal .bat strategies alike
                args.AddRange(["--dpi-desync=fake,split2", "--dpi-desync-autottl=2",
                               "--dpi-desync-fooling=md5sig"]);
                break;
        }
        if (hostlist != null) args.Add("--hostlist=" + hostlist);
        return args.ToArray();
    }

    // ------------------------------------------------------------------ finding it

    /// <summary>A zapret folder: bol-van layout (binaries/ or nfqws+tpws) or Flowseal layout.</summary>
    public static bool IsZapretFolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return false;
        try
        {
            if (File.Exists(Path.Combine(folder, "service.bat"))
                && File.Exists(Path.Combine(folder, "bin", "winws.exe")))
                return true;
            return FindBinary(folder, "nfqws") != null || FindBinary(folder, "tpws") != null
                || Directory.Exists(Path.Combine(folder, "binaries"));
        }
        catch { return false; }
    }

    private static string? FindBinary(string folder, string name)
    {
        foreach (var candidate in new[]
        {
            Path.Combine(folder, name),
            Path.Combine(folder, "binaries", "linux-x86_64", name),
            Path.Combine(folder, "binaries", "my", name),
            Path.Combine(folder, "nfq", name),
            Path.Combine(folder, "tpws", name),
        })
            if (File.Exists(candidate)) return candidate;
        try
        {
            return Directory.EnumerateFiles(folder, name, SearchOption.AllDirectories).FirstOrDefault();
        }
        catch { return null; }
    }

    /// <summary>Where the island itself puts a downloaded copy.</summary>
    public static string OwnFolder => Path.Combine(LinuxEnv.DataDir, "zapret");

    /// <summary>Find the user's Zapret: the remembered folder, the island's own download,
    /// a running nfqws/tpws, then the usual places (Desktop / Downloads / Documents / home).</summary>
    public static string? Find(string? savedPath)
    {
        if (IsZapretFolder(savedPath)) return savedPath;
        if (IsZapretFolder(OwnFolder)) return OwnFolder;
        if (FolderFromProcess() is { } fromProcess && IsZapretFolder(fromProcess)) return fromProcess;

        var roots = new[]
        {
            LinuxEnv.DesktopDir, LinuxEnv.DownloadsDir, LinuxEnv.DocumentsDir, LinuxEnv.Home,
            "/opt", "/usr/local",
        };
        foreach (var root in roots)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
            if (IsZapretFolder(root)) return root;
            try
            {
                foreach (var dir in Directory.GetDirectories(root))
                {
                    var leaf = Path.GetFileName(dir);
                    if (!leaf.Contains("zapret", StringComparison.OrdinalIgnoreCase)) continue;
                    if (IsZapretFolder(dir)) return dir;
                    foreach (var inner in Directory.GetDirectories(dir))
                        if (IsZapretFolder(inner)) return inner;
                }
            }
            catch { /* a folder we may not read */ }
        }
        return null;
    }

    private static string? FolderFromProcess()
    {
        foreach (var name in new[] { "nfqws", "tpws", "winws" })
            foreach (var p in Process.GetProcessesByName(name))
            {
                try
                {
                    var folder = FolderFromWinwsPath(Native.ProcessPath((uint)p.Id));
                    if (folder != null) return folder;
                }
                catch { /* root's process */ }
                finally { p.Dispose(); }
            }
        return null;
    }

    /// <summary>"/…/zapret/bin/winws.exe" or "…/binaries/linux-x86_64/nfqws" → the zapret folder.</summary>
    public static string? FolderFromWinwsPath(string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath)) return null;
        var s = imagePath.Trim().Trim('"').Replace('\\', '/');
        var exe = new[] { "winws.exe", "nfqws", "tpws" }
            .Select(n => (Name: n, At: s.IndexOf(n, StringComparison.OrdinalIgnoreCase)))
            .Where(x => x.At >= 0).OrderBy(x => x.At).FirstOrDefault();
        if (exe.Name == null) return null;
        s = s[..(exe.At + exe.Name.Length)];
        var dir = Path.GetDirectoryName(s);
        if (dir == null) return null;
        // walk up past bin / binaries/<arch> / nfq / tpws containers
        for (int i = 0; i < 3; i++)
        {
            var leaf = Path.GetFileName(dir);
            if (leaf.Equals("bin", StringComparison.OrdinalIgnoreCase)
                || leaf.Equals("binaries", StringComparison.OrdinalIgnoreCase)
                || leaf.StartsWith("linux-", StringComparison.OrdinalIgnoreCase)
                || leaf.Equals("nfq", StringComparison.OrdinalIgnoreCase)
                || leaf.Equals("tpws", StringComparison.OrdinalIgnoreCase)
                || leaf.Equals("my", StringComparison.OrdinalIgnoreCase))
                dir = Path.GetDirectoryName(dir) ?? dir;
            else break;
        }
        return dir;
    }

    // ------------------------------------------------------------------ status

    public sealed record Status(bool ServiceInstalled, bool ServiceRunning, string? Strategy,
                                bool WinwsRunning, bool WinDivertRunning);

    private sealed record State(string Strategy, string Mode, int Pid, string Folder);

    private static State? ReadState()
    {
        try
        {
            if (!File.Exists(StatePath)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(StatePath));
            var r = doc.RootElement;
            return new State(
                r.TryGetProperty("strategy", out var s) ? s.GetString() ?? "" : "",
                r.TryGetProperty("mode", out var m) ? m.GetString() ?? "" : "",
                r.TryGetProperty("pid", out var p) ? p.GetInt32() : 0,
                r.TryGetProperty("folder", out var f) ? f.GetString() ?? "" : "");
        }
        catch { return null; }
    }

    private static void WriteState(State? state)
    {
        try
        {
            if (state == null) { if (File.Exists(StatePath)) File.Delete(StatePath); return; }
            LinuxEnv.WritePrivate(StatePath, JsonSerializer.Serialize(new
            {
                strategy = state.Strategy, mode = state.Mode, pid = state.Pid, folder = state.Folder,
            }));
        }
        catch (Exception e) { Log.Write("zapret state: " + e.Message); }
    }

    private static bool PidAlive(int pid)
    {
        if (pid <= 0) return false;
        try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
        catch { return Directory.Exists($"/proc/{pid}"); }
    }

    /// <summary>WinwsRunning = the engine (nfqws/tpws) is up; WinDivertRunning =
    /// the iptables NFQUEUE rules are in place (transparent mode).</summary>
    public static Status GetStatus()
    {
        var state = ReadState();
        bool engine = Process.GetProcessesByName("nfqws").Length > 0
            || Process.GetProcessesByName("tpws").Length > 0
            || (state != null && PidAlive(state.Pid));
        bool queue = state?.Mode == "nfqws" && engine;
        return new Status(state != null, engine, state?.Strategy, engine, queue);
    }

    // ------------------------------------------------------------------ strategy → arguments

    /// <summary>
    /// The winws.exe arguments of a Flowseal strategy .bat (kept for parsing
    /// user folders and tests): take the line that starts winws.exe, drop
    /// everything up to the exe, substitute %BIN% / %LISTS% / %~dp0 / game ports.
    /// </summary>
    public static string ParseWinwsArgs(string batText, string folder, string gameTcp, string gameUdp)
    {
        var joined = batText.Replace("\r\n", "\n").Replace("^\n", " ");
        string? line = null;
        foreach (var l in joined.Split('\n'))
            if (l.Contains("winws.exe", StringComparison.OrdinalIgnoreCase)) { line = l.Trim(); break; }
        if (line == null) throw new InvalidOperationException("winws.exe not found in the strategy file");

        var exe = line.IndexOf("winws.exe", StringComparison.OrdinalIgnoreCase) + "winws.exe".Length;
        var args = line[exe..].Trim().TrimStart('"').Trim();
        var root = folder.TrimEnd('\\', '/') + "/";
        args = args
            .Replace("%BIN%", root + "bin/", StringComparison.OrdinalIgnoreCase)
            .Replace("%LISTS%", root + "lists/", StringComparison.OrdinalIgnoreCase)
            .Replace("%~dp0", root, StringComparison.OrdinalIgnoreCase)
            .Replace("%GameFilterTCP%", gameTcp, StringComparison.OrdinalIgnoreCase)
            .Replace("%GameFilterUDP%", gameUdp, StringComparison.OrdinalIgnoreCase)
            .Replace("%GameFilter%", gameTcp, StringComparison.OrdinalIgnoreCase);
        return Regex.Replace(args, @"\s+", " ").Trim();
    }

    /// <summary>service.bat creates these user lists before installing; the engine refuses to start without them.</summary>
    public static void EnsureUserLists(string folder)
    {
        var lists = Path.Combine(folder, "lists");
        Directory.CreateDirectory(lists);
        foreach (var name in new[] { "list-general-user.txt", "list-exclude-user.txt", "ipset-exclude-user.txt" })
        {
            var path = Path.Combine(lists, name);
            if (!File.Exists(path) || new FileInfo(path).Length == 0)
                File.WriteAllText(path, "# user list (created by Lagoon, like service.bat does)\n");
        }
    }

    // ------------------------------------------------------------------ Game Filter (utils/game_filter.enabled)

    public enum GameMode { Disabled, Tcp, Udp, TcpUdp }

    public static (GameMode Mode, string Tcp, string Udp) ReadGameFilter(string folder)
    {
        var tcp = "12";
        var udp = "12";
        try
        {
            var path = Path.Combine(folder, "utils", "game_filter.enabled");
            if (File.Exists(path))
                foreach (var line in File.ReadAllLines(path))
                {
                    var parts = line.Split('=', 2);
                    if (parts.Length != 2) continue;
                    if (parts[0].Trim().Equals("tcp", StringComparison.OrdinalIgnoreCase)) tcp = parts[1].Trim();
                    if (parts[0].Trim().Equals("udp", StringComparison.OrdinalIgnoreCase)) udp = parts[1].Trim();
                }
        }
        catch { }
        var mode = (tcp != "12", udp != "12") switch
        {
            (true, true) => GameMode.TcpUdp,
            (true, false) => GameMode.Tcp,
            (false, true) => GameMode.Udp,
            _ => GameMode.Disabled,
        };
        return (mode, tcp, udp);
    }

    public static void WriteGameFilter(string folder, GameMode mode)
    {
        var (_, tcp, udp) = ReadGameFilter(folder);
        string Range(string current, bool on) => !on ? "12" : current != "12" && current.Length > 0 ? current : "1024-65535";
        var utils = Path.Combine(folder, "utils");
        Directory.CreateDirectory(utils);
        var modeText = mode switch
        {
            GameMode.Tcp => "tcp",
            GameMode.Udp => "udp",
            GameMode.TcpUdp => "tcp-udp",
            _ => "disabled",
        };
        File.WriteAllText(Path.Combine(utils, "game_filter.enabled"),
            $"mode={modeText}\ntcp={Range(tcp, mode is GameMode.Tcp or GameMode.TcpUdp)}\nudp={Range(udp, mode is GameMode.Udp or GameMode.TcpUdp)}\n");
    }

    // ------------------------------------------------------------------ IPSet Filter (lists/ipset-all.txt)

    public enum IpsetMode { None, Loaded, Any }

    public static IpsetMode ReadIpsetMode(string folder)
    {
        try
        {
            var path = Path.Combine(folder, "lists", "ipset-all.txt");
            if (!File.Exists(path)) return IpsetMode.None;
            var lines = File.ReadAllLines(path).Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            if (lines.Count == 0) return IpsetMode.Any;
            if (lines.Count == 1 && lines[0] == IpsetSentinel) return IpsetMode.None;
            return IpsetMode.Loaded;
        }
        catch { return IpsetMode.None; }
    }

    public static void WriteIpsetMode(string folder, IpsetMode mode)
    {
        var lists = Path.Combine(folder, "lists");
        Directory.CreateDirectory(lists);
        var active = Path.Combine(lists, "ipset-all.txt");
        var backup = active + ".backup";
        switch (mode)
        {
            case IpsetMode.None:
                if (ReadIpsetMode(folder) == IpsetMode.Loaded && File.Exists(active))
                    File.Copy(active, backup, overwrite: true);
                File.WriteAllText(active, IpsetSentinel + "\n");
                break;
            case IpsetMode.Any:
                if (ReadIpsetMode(folder) == IpsetMode.Loaded && File.Exists(active))
                    File.Copy(active, backup, overwrite: true);
                File.WriteAllText(active, "");
                break;
            case IpsetMode.Loaded:
                if (File.Exists(backup)) File.Copy(backup, active, overwrite: true);
                else throw new InvalidOperationException("no saved IPSet list yet — update the IPSet list first");
                break;
        }
    }

    // ------------------------------------------------------------------ small file settings

    public static bool AutoUpdateCheck(string folder) =>
        File.Exists(Path.Combine(folder, "utils", "check_updates.enabled"));

    public static void SetAutoUpdateCheck(string folder, bool on)
    {
        var utils = Path.Combine(folder, "utils");
        Directory.CreateDirectory(utils);
        var path = Path.Combine(utils, "check_updates.enabled");
        if (on) { if (!File.Exists(path)) File.WriteAllText(path, ""); }
        else if (File.Exists(path)) File.Delete(path);
    }

    public static List<string> FakeFiles(string folder)
    {
        try
        {
            return Directory.GetFiles(Path.Combine(folder, "bin"), "*.bin")
                .Select(Path.GetFileName).Where(n => n != null && !n.StartsWith("ACTIVE_", StringComparison.OrdinalIgnoreCase))
                .Select(n => n!).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch { return []; }
    }

    public static void ReplaceActiveFake(string folder, string activeName, string sourceName)
    {
        var bin = Path.Combine(folder, "bin");
        var target = Path.Combine(bin, activeName);
        var source = Path.Combine(bin, sourceName);
        if (!File.Exists(source)) throw new FileNotFoundException(sourceName);
        if (File.Exists(target)) File.Copy(target, target + ".lagoon-backup", overwrite: true);
        File.Copy(source, target, overwrite: true);
    }

    public static string? LocalVersion(string folder)
    {
        try
        {
            var v = Path.Combine(folder, ".service", "version.txt");
            if (File.Exists(v)) return File.ReadAllText(v).Trim();
            var bat = Path.Combine(folder, "service.bat");
            if (File.Exists(bat))
            {
                var m = Regex.Match(File.ReadAllText(bat), @"LOCAL_VERSION\s*=\s*([0-9][0-9A-Za-z.\-]*)");
                if (m.Success) return m.Groups[1].Value;
            }
            var leaf = Path.GetFileName(folder.TrimEnd('/'));
            var vm = Regex.Match(leaf, @"(\d+\.\d+(?:\.\d+)?)$");
            return vm.Success ? vm.Groups[1].Value : null;
        }
        catch { return null; }
    }

    // ------------------------------------------------------------------ network helpers

    private static HttpClient Http()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Lagoon");
        return http;
    }

    private static string RawUrl(string path) => $"https://raw.githubusercontent.com/{Repo}/main/{path}";

    /// <summary>Update IPSet List: .service/ipset-service.txt → lists/ipset-all.txt (+ backup).</summary>
    public static async Task<int> UpdateIpsetAsync(string folder)
    {
        using var http = Http();
        var text = await http.GetStringAsync(RawUrl(".service/ipset-service.txt"));
        var lists = Path.Combine(folder, "lists");
        Directory.CreateDirectory(lists);
        var active = Path.Combine(lists, "ipset-all.txt");
        File.WriteAllText(active, text);
        File.WriteAllText(active + ".backup", text);
        return text.Split('\n').Count(l => l.Trim().Length > 0);
    }

    /// <summary>Check for Updates: the version in the repo's .service/version.txt.</summary>
    public static async Task<string> LatestVersionAsync()
    {
        using var http = Http();
        return (await http.GetStringAsync(RawUrl(".service/version.txt"))).Trim();
    }

    /// <summary>Update Hosts File: download .service/hosts, and when its marker
    /// lines are missing from /etc/hosts, hand both files to the user instead
    /// of editing a system file behind their back. True when already present.</summary>
    public static async Task<bool> UpdateHostsAsync()
    {
        using var http = Http();
        var text = await http.GetStringAsync(RawUrl(".service/hosts"));
        var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        const string hostsPath = "/etc/hosts";
        var current = File.Exists(hostsPath) ? await File.ReadAllTextAsync(hostsPath) : "";
        if (lines.Count > 0 && current.Contains(lines[0]) && current.Contains(lines[^1])) return true;

        var temp = Path.Combine(Path.GetTempPath(), "zapret_hosts.txt");
        await File.WriteAllTextAsync(temp, text);
        LinuxEnv.Open(temp);
        LinuxEnv.Reveal(hostsPath);
        return false;
    }

    /// <summary>Download the latest bol-van/zapret release tar.gz and unpack it
    /// into OwnFolder (~/.local/share/lagoon-linux/zapret). Progress 0..1.</summary>
    public static async Task<string> DownloadAsync(IProgress<double> progress)
    {
        using var http = Http();
        var json = await http.GetStringAsync($"https://api.github.com/repos/{LinuxRepo}/releases/latest");
        using var doc = JsonDocument.Parse(json);
        string? url = null;
        foreach (var asset in doc.RootElement.GetProperty("assets").EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString() ?? "";
            if (name.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase)
                && !name.Contains("openwrt", StringComparison.OrdinalIgnoreCase))
            {
                url = asset.GetProperty("browser_download_url").GetString();
                break;
            }
        }
        url ??= doc.RootElement.TryGetProperty("tarball_url", out var tb) ? tb.GetString() : null;
        if (url == null) throw new InvalidOperationException("the latest zapret release has no tar.gz asset");

        var tarPath = Path.Combine(Path.GetTempPath(), "lagoon-zapret.tar.gz");
        using (var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
        {
            resp.EnsureSuccessStatusCode();
            var total = resp.Content.Headers.ContentLength ?? 0;
            await using var src = await resp.Content.ReadAsStreamAsync();
            await using var dst = File.Create(tarPath);
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await src.ReadAsync(buffer)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, read));
                done += read;
                if (total > 0) progress.Report((double)done / total);
            }
        }

        var staging = OwnFolder + "-new";
        if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        Directory.CreateDirectory(staging);
        await using (var fs = File.OpenRead(tarPath))
        await using (var gz = new GZipStream(fs, CompressionMode.Decompress))
            TarFile.ExtractToDirectory(gz, staging, overwriteFiles: true);
        var root = IsZapretFolder(staging) ? staging
            : Directory.GetDirectories(staging).FirstOrDefault(IsZapretFolder)
              ?? throw new InvalidOperationException("the downloaded archive does not contain zapret");
        if (Directory.Exists(OwnFolder)) Directory.Delete(OwnFolder, recursive: true);
        Directory.CreateDirectory(Path.GetDirectoryName(OwnFolder)!);
        Directory.Move(root, OwnFolder);
        if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        try { File.Delete(tarPath); } catch { }
        foreach (var name in new[] { "nfqws", "tpws" })
        {
            var bin = FindBinary(OwnFolder, name);
            if (bin != null)
                LinuxEnv.Chmod(bin, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                    | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
                    | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        }
        if (!IsZapretFolder(OwnFolder)) throw new InvalidOperationException("zapret did not unpack correctly");
        return OwnFolder;
    }

    // ------------------------------------------------------------------ install / remove

    /// <summary>Start the strategy. tpws runs without root as a SOCKS5 proxy;
    /// nfqws asks for the admin password once via pkexec (iptables + daemon).
    /// False when the user declined or the engine failed to start.</summary>
    public static async Task<bool> InstallServiceAsync(string folder, Strategy strategy)
    {
        await RemoveServicesAsync();
        if (strategy.FileName == "preset:tpws-socks")
            return StartTpws(folder, strategy);
        return await RunElevatedAsync("--zapret-install", folder, strategy.FileName, StatePath);
    }

    private static bool StartTpws(string folder, Strategy strategy)
    {
        var tpws = FindBinary(folder, "tpws") ?? LinuxEnv.Which("tpws");
        if (tpws == null)
        {
            Log.Write("zapret: tpws binary not found in " + folder);
            return false;
        }
        EnsureUserLists(folder);
        var proc = LinuxEnv.StartDetached(tpws, PresetArgs(folder, strategy.FileName), folder);
        if (proc == null) return false;
        LinuxEnv.WritePrivate(PidPath, proc.Id.ToString());
        WriteState(new State(strategy.Name, "tpws", proc.Id, folder));
        Log.Write($"zapret: tpws SOCKS5 on 127.0.0.1:{SocksPort} (apps must use the proxy)");
        return true;
    }

    /// <summary>Stop our engine and remove the iptables rules. Asks pkexec
    /// only when the transparent (nfqws) mode is active.</summary>
    public static async Task<bool> RemoveServicesAsync()
    {
        var state = ReadState();
        bool ok = true;
        // our tpws (pidfile) — no root needed
        try
        {
            if (File.Exists(PidPath) && int.TryParse(File.ReadAllText(PidPath).Trim(), out int pid))
            {
                LinuxEnv.Signal(pid, LinuxEnv.SigTerm);
                File.Delete(PidPath);
            }
        }
        catch { /* already gone */ }
        if (state?.Mode == "nfqws")
            ok = await RunElevatedAsync("--zapret-remove", StatePath);
        WriteState(null);
        return ok;
    }

    private static async Task<bool> RunElevatedAsync(params string[] args)
    {
        if (!LinuxEnv.Has("pkexec"))
        {
            Log.Write("zapret: pkexec not found — nfqws needs root for iptables");
            return false;
        }
        try
        {
            var all = new List<string> { LinuxEnv.SelfExe };
            all.AddRange(args);
            var p = LinuxEnv.StartElevated(all);
            if (p == null) return false;
            await p.WaitForExitAsync();
            return p.ExitCode == 0;
        }
        catch (Exception e)
        {
            Log.Write("zapret elevated: " + e.Message);   // includes "user said no"
            return false;
        }
    }

    /// <summary>The elevated half (Lagoon --zapret-install / --zapret-remove), run as root via pkexec.</summary>
    public static int RunElevated(string[] args)
    {
        try
        {
            if (args[0] == "--zapret-remove")
            {
                RemoveNfqws();
                return 0;
            }
            var folder = args[1];
            var strategyFile = args[2];
            var statePath = args.Length > 3 ? args[3] : StatePath;
            EnsureUserLists(folder);
            var nfqws = FindBinary(folder, "nfqws")
                ?? throw new InvalidOperationException("nfqws binary not found in " + folder);
            RemoveNfqws();
            SetupIptables();
            var (_, tcp, udp) = ReadGameFilter(folder);
            var engineArgs = new List<string> { $"--qnum={QueueNum}", "--daemon" };
            engineArgs.AddRange(PresetArgs(folder, strategyFile));
            if (tcp != "12") engineArgs.Add("--filter-tcp=" + tcp);
            if (udp != "12") engineArgs.Add("--filter-udp=" + udp);
            var r = LinuxEnv.Run(nfqws, engineArgs, 15000, null, null);
            if (r.Code != 0)
            {
                Log.Write("zapret nfqws: " + (r.Out + r.Err).Trim());
                RemoveIptables();
                return 1;
            }
            int pid = Process.GetProcessesByName("nfqws").FirstOrDefault()?.Id ?? 0;
            var name = LinuxPresets.FirstOrDefault(s => s.FileName == strategyFile)?.Name
                ?? Path.GetFileNameWithoutExtension(strategyFile);
            // state file belongs to the user; root writes it, then hands it back
            File.WriteAllText(statePath, JsonSerializer.Serialize(new
            {
                strategy = name, mode = "nfqws", pid, folder,
            }));
            return 0;
        }
        catch (Exception e)
        {
            Log.Write("zapret elevated step: " + e);
            return 1;
        }
    }

    private static void SetupIptables()
    {
        foreach (var rule in IptablesRules())
            LinuxEnv.Run("iptables", ["-t", "mangle", "-A", "OUTPUT", .. rule], 10000);
    }

    private static void RemoveIptables()
    {
        foreach (var rule in IptablesRules())
            for (int i = 0; i < 4; i++)
                if (LinuxEnv.Run("iptables", ["-t", "mangle", "-D", "OUTPUT", .. rule], 10000).Code != 0)
                    break;
    }

    private static string[][] IptablesRules() =>
    [
        ["-p", "tcp", "-m", "multiport", "--dports", "80,443",
         "-m", "connbytes", "--connbytes-dir=original", "--connbytes-mode=packets", "--connbytes", "1:6",
         "-j", "NFQUEUE", "--queue-num", QueueNum.ToString(), "--queue-bypass"],
        ["-p", "udp", "--dport", "443",
         "-m", "connbytes", "--connbytes-dir=original", "--connbytes-mode=packets", "--connbytes", "1:6",
         "-j", "NFQUEUE", "--queue-num", QueueNum.ToString(), "--queue-bypass"],
    ];

    private static void RemoveNfqws()
    {
        foreach (var p in Process.GetProcessesByName("nfqws"))
        {
            try { LinuxEnv.Signal(p.Id, LinuxEnv.SigTerm); } catch { }
            p.Dispose();
        }
        RemoveIptables();
    }

    // ------------------------------------------------------------------ open the real files

    /// <summary>Open the zapret folder (config/lists) in the file manager.</summary>
    public static void OpenServiceBat(string folder) => LinuxEnv.Open(folder);

    /// <summary>Run blockcheck.sh in a terminal when the folder carries it.</summary>
    public static bool OpenTests(string folder)
    {
        var script = new[]
        {
            Path.Combine(folder, "blockcheck.sh"),
            Path.Combine(folder, "utils", "test zapret.ps1"),
        }.FirstOrDefault(File.Exists);
        if (script == null || !script.EndsWith(".sh", StringComparison.OrdinalIgnoreCase)) return false;
        var term = LinuxEnv.FirstOf("x-terminal-emulator", "gnome-terminal", "konsole", "xfce4-terminal", "xterm");
        if (term == null) return false;
        var cmd = $"cd {LinuxEnv.ShellQuote(folder)} && sh {LinuxEnv.ShellQuote(script)}; echo; read -p 'Enter…' _";
        return LinuxEnv.StartDetached(term, ["-e", "sh", "-c", cmd]) != null;
    }
}
