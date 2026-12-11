using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Lagoon.Services;

/// <summary>
/// Zapret (Flowseal/zapret-discord-youtube) inside the island: find the user's copy, pick a
/// strategy (general, general (ALT), general (ALT2) … whatever .bat files are really in the
/// folder), install it as the Windows service exactly the way service.bat does — parse the
/// winws.exe arguments out of the strategy file, sc create zapret, remember the strategy name
/// in HKLM\...\Services\zapret value "zapret-discord-youtube" — and repeat the service.bat
/// settings that are plain files (Game Filter, IPSet Filter, Auto-Update Check, active fakes,
/// IPSet/hosts/updates). Diagnostics stays in service.bat itself; the island opens it.
/// Everything that touches the service runs through one UAC prompt (Lagoon.exe --zapret-*).
/// </summary>
public static class Zapret
{
    public const string Repo = "Flowseal/zapret-discord-youtube";
    public const string ServiceName = "zapret";
    private const string StrategyValue = "zapret-discord-youtube";
    private const string IpsetSentinel = "203.0.113.113/32";

    // ------------------------------------------------------------------ strategies

    public sealed record Strategy(string Name, string FileName);

    /// <summary>Strategy files of a folder: every top-level .bat except service*.bat,
    /// general first, then ALT, ALT2 … ALT13 by number, then the other variants by name.</summary>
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

    public static List<Strategy> Strategies(string folder)
    {
        try { return StrategiesIn(Directory.GetFiles(folder, "*.bat")); }
        catch { return []; }
    }

    // ------------------------------------------------------------------ finding it

    /// <summary>A real Flowseal folder: service.bat, bin\winws.exe and at least one strategy.</summary>
    public static bool IsZapretFolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return false;
        try
        {
            return File.Exists(Path.Combine(folder, "service.bat"))
                && File.Exists(Path.Combine(folder, "bin", "winws.exe"))
                && Strategies(folder).Count > 0;
        }
        catch { return false; }
    }

    /// <summary>Where the island itself puts a downloaded copy.</summary>
    public static string OwnFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lagoon", "zapret");

    /// <summary>Find the user's Zapret: the remembered folder, the island's own download,
    /// the folder the installed service points at, a running winws.exe, then the usual
    /// places people unpack it to (Desktop / Downloads / Documents / C:\, one level deep).</summary>
    public static string? Find(string? savedPath)
    {
        if (IsZapretFolder(savedPath)) return savedPath;
        if (IsZapretFolder(OwnFolder)) return OwnFolder;
        if (FolderFromService() is { } fromService && IsZapretFolder(fromService)) return fromService;
        if (FolderFromProcess() is { } fromProcess && IsZapretFolder(fromProcess)) return fromProcess;

        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            @"C:\",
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
                    // zapret-discord-youtube-1.10.4\zapret-discord-youtube-1.10.4\… one more level
                    foreach (var inner in Directory.GetDirectories(dir))
                        if (IsZapretFolder(inner)) return inner;
                }
            }
            catch { /* a folder we may not read */ }
        }
        return null;
    }

    private static string? FolderFromService()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"System\CurrentControlSet\Services\{ServiceName}");
            var image = key?.GetValue("ImagePath") as string;
            return FolderFromWinwsPath(image);
        }
        catch { return null; }
    }

    private static string? FolderFromProcess()
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("winws"))
            {
                try { return FolderFromWinwsPath(p.MainModule?.FileName); }
                catch { /* elevated process */ }
                finally { p.Dispose(); }
            }
        }
        catch { }
        return null;
    }

    /// <summary>"C:\…\zapret\bin\winws.exe" --args → C:\…\zapret (null when it does not look like one).</summary>
    public static string? FolderFromWinwsPath(string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath)) return null;
        var s = imagePath.Trim();
        var exe = s.IndexOf("winws.exe", StringComparison.OrdinalIgnoreCase);
        if (exe < 0) return null;
        s = s[..(exe + "winws.exe".Length)].Trim().Trim('"');
        var bin = Path.GetDirectoryName(s);
        if (bin == null || !Path.GetFileName(bin).Equals("bin", StringComparison.OrdinalIgnoreCase)) return null;
        return Path.GetDirectoryName(bin);
    }

    // ------------------------------------------------------------------ status

    public sealed record Status(bool ServiceInstalled, bool ServiceRunning, string? Strategy,
                                bool WinwsRunning, bool WinDivertRunning);

    public static Status GetStatus()
    {
        string? strategy = null;
        var installed = false;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"System\CurrentControlSet\Services\{ServiceName}");
            installed = key != null;
            strategy = key?.GetValue(StrategyValue) as string;
        }
        catch { }
        return new Status(installed, ServiceRunning(ServiceName), strategy,
                          Process.GetProcessesByName("winws").Length > 0,
                          ServiceRunning("WinDivert") || ServiceRunning("WinDivert14"));
    }

    private static bool ServiceRunning(string name)
    {
        try
        {
            var (code, output) = Run("sc.exe", $"query {name}");
            return code == 0 && output.Contains("RUNNING", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    // ------------------------------------------------------------------ strategy → service arguments

    /// <summary>
    /// The winws.exe arguments of a strategy .bat, the way service.bat's installer builds them:
    /// take the (continued) line that starts winws.exe, drop everything up to the exe, substitute
    /// %BIN% / %LISTS% / %~dp0 / %GameFilterTCP% / %GameFilterUDP% with real values.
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
        var root = folder.TrimEnd('\\', '/') + "\\";
        args = args
            .Replace("%BIN%", root + "bin\\", StringComparison.OrdinalIgnoreCase)
            .Replace("%LISTS%", root + "lists\\", StringComparison.OrdinalIgnoreCase)
            .Replace("%~dp0", root, StringComparison.OrdinalIgnoreCase)
            .Replace("%GameFilterTCP%", gameTcp, StringComparison.OrdinalIgnoreCase)
            .Replace("%GameFilterUDP%", gameUdp, StringComparison.OrdinalIgnoreCase)
            .Replace("%GameFilter%", gameTcp, StringComparison.OrdinalIgnoreCase);
        return Regex.Replace(args, @"\s+", " ").Trim();
    }

    /// <summary>service.bat creates these user lists before installing; winws refuses to start without them.</summary>
    public static void EnsureUserLists(string folder)
    {
        var lists = Path.Combine(folder, "lists");
        Directory.CreateDirectory(lists);
        foreach (var name in new[] { "list-general-user.txt", "list-exclude-user.txt", "ipset-exclude-user.txt" })
        {
            var path = Path.Combine(lists, name);
            if (!File.Exists(path) || new FileInfo(path).Length == 0)
                File.WriteAllText(path, "# user list (created by Lagoon, like service.bat does)\r\n");
        }
    }

    // ------------------------------------------------------------------ Game Filter (utils\game_filter.enabled)

    public enum GameMode { Disabled, Tcp, Udp, TcpUdp }

    /// <summary>Current Game Filter from utils\game_filter.enabled (mode=/tcp=/udp= lines;
    /// a missing file or inert port "12" means disabled, as in service.bat).</summary>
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

    /// <summary>Write the Game Filter mode, keeping the user's port ranges when they set custom ones.
    /// Takes effect after the strategy/service is restarted (service.bat says the same).</summary>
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
            $"mode={modeText}\r\ntcp={Range(tcp, mode is GameMode.Tcp or GameMode.TcpUdp)}\r\nudp={Range(udp, mode is GameMode.Udp or GameMode.TcpUdp)}\r\n");
    }

    // ------------------------------------------------------------------ IPSet Filter (lists\ipset-all.txt)

    public enum IpsetMode { None, Loaded, Any }

    /// <summary>IPSet mode the service.bat way: sentinel-only file = none, empty = any, populated = loaded.</summary>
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
                File.WriteAllText(active, IpsetSentinel + "\r\n");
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

    /// <summary>Fake payloads the user can swap in (bin\*.bin except the ACTIVE_* targets themselves).</summary>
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

    /// <summary>Replace an ACTIVE_* fake with another bin\*.bin (the old one is kept next to it).</summary>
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
            var bat = File.ReadAllText(Path.Combine(folder, "service.bat"));
            var m = Regex.Match(bat, @"LOCAL_VERSION\s*=\s*([0-9][0-9A-Za-z.\-]*)");
            return m.Success ? m.Groups[1].Value : null;
        }
        catch { return null; }
    }

    // ------------------------------------------------------------------ network helpers (.service files + release)

    private static HttpClient Http()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Lagoon");
        return http;
    }

    private static string RawUrl(string path) => $"https://raw.githubusercontent.com/{Repo}/main/{path}";

    /// <summary>Update IPSet List: .service/ipset-service.txt → lists\ipset-all.txt (+ backup).</summary>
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

    /// <summary>Update Hosts File, the service.bat way: download .service/hosts, and when its
    /// first/last marker lines are missing from the system hosts, hand both files to the user
    /// (Notepad + Explorer) instead of editing a system file behind their back.
    /// Returns true when hosts already contains the markers.</summary>
    public static async Task<bool> UpdateHostsAsync()
    {
        using var http = Http();
        var text = await http.GetStringAsync(RawUrl(".service/hosts"));
        var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var hostsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                                     "drivers", "etc", "hosts");
        var current = File.Exists(hostsPath) ? await File.ReadAllTextAsync(hostsPath) : "";
        if (lines.Count > 0 && current.Contains(lines[0]) && current.Contains(lines[^1])) return true;

        var temp = Path.Combine(Path.GetTempPath(), "zapret_hosts.txt");
        await File.WriteAllTextAsync(temp, text);
        Process.Start(new ProcessStartInfo("notepad.exe", $"\"{temp}\"") { UseShellExecute = true });
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{hostsPath}\"") { UseShellExecute = true });
        return false;
    }

    /// <summary>Download the latest Flowseal release zip and unpack it into OwnFolder.
    /// Progress is 0..1 of the download; errors throw with the real reason.</summary>
    public static async Task<string> DownloadAsync(IProgress<double> progress)
    {
        using var http = Http();
        var json = await http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest");
        using var doc = JsonDocument.Parse(json);
        string? url = null;
        foreach (var asset in doc.RootElement.GetProperty("assets").EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString() ?? "";
            if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                url = asset.GetProperty("browser_download_url").GetString();
                break;
            }
        }
        if (url == null) throw new InvalidOperationException("the latest Zapret release has no .zip asset");

        var zipPath = Path.Combine(Path.GetTempPath(), "lagoon-zapret.zip");
        using (var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
        {
            resp.EnsureSuccessStatusCode();
            var total = resp.Content.Headers.ContentLength ?? 0;
            await using var src = await resp.Content.ReadAsStreamAsync();
            await using var dst = File.Create(zipPath);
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
        ZipFile.ExtractToDirectory(zipPath, staging);
        var root = IsZapretFolder(staging) ? staging
            : Directory.GetDirectories(staging).FirstOrDefault(IsZapretFolder)
              ?? throw new InvalidOperationException("the downloaded archive does not contain Zapret");
        if (Directory.Exists(OwnFolder)) Directory.Delete(OwnFolder, recursive: true);
        Directory.CreateDirectory(Path.GetDirectoryName(OwnFolder)!);
        Directory.Move(root, OwnFolder);
        if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        try { File.Delete(zipPath); } catch { }
        if (!IsZapretFolder(OwnFolder)) throw new InvalidOperationException("Zapret did not unpack correctly");
        return OwnFolder;
    }

    // ------------------------------------------------------------------ service install / remove (elevated)

    /// <summary>Ask Windows (one UAC prompt) to install the strategy as the zapret service.
    /// Returns false when the user said no to UAC or the elevated step failed.</summary>
    public static async Task<bool> InstallServiceAsync(string folder, Strategy strategy) =>
        await RunElevatedAsync("--zapret-install", folder, strategy.FileName);

    public static async Task<bool> RemoveServicesAsync() => await RunElevatedAsync("--zapret-remove");

    private static async Task<bool> RunElevatedAsync(params string[] args)
    {
        try
        {
            var exe = Environment.ProcessPath ?? throw new InvalidOperationException("no exe path");
            var psi = new ProcessStartInfo(exe, string.Join(" ", args.Select(a => $"\"{a}\"")))
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            using var p = Process.Start(psi);
            if (p == null) return false;
            await p.WaitForExitAsync();
            return p.ExitCode == 0;
        }
        catch (Exception e)
        {
            Log.Write("zapret elevated: " + e.Message);   // includes "user said no to UAC"
            return false;
        }
    }

    /// <summary>The elevated half (Program.cs --zapret-install / --zapret-remove). No window.</summary>
    public static int RunElevated(string[] args)
    {
        try
        {
            if (args[0] == "--zapret-remove")
            {
                RemoveServices();
                return 0;
            }
            var folder = args[1];
            var strategyFile = args[2];
            EnsureUserLists(folder);
            var (_, tcp, udp) = ReadGameFilter(folder);
            var batText = File.ReadAllText(Path.Combine(folder, strategyFile), Encoding.UTF8);
            var winwsArgs = ParseWinwsArgs(batText, folder, tcp, udp);
            var winws = Path.Combine(folder, "bin", "winws.exe");

            Run("netsh.exe", "interface tcp set global timestamps=enabled");   // service.bat :tcp_enable
            RemoveServices(keepWinDivert: true);
            var (code, output) = Run("sc.exe",
                $"create {ServiceName} binPath= \"\\\"{winws}\\\" {winwsArgs}\" DisplayName= \"zapret\" start= auto");
            if (code != 0) { Log.Write("zapret sc create: " + output); return 1; }
            using (var key = Registry.LocalMachine.CreateSubKey($@"System\CurrentControlSet\Services\{ServiceName}"))
                key?.SetValue(StrategyValue, Path.GetFileNameWithoutExtension(strategyFile));
            var (startCode, startOutput) = Run("sc.exe", $"start {ServiceName}");
            if (startCode != 0) { Log.Write("zapret sc start: " + startOutput); return 1; }
            return 0;
        }
        catch (Exception e)
        {
            Log.Write("zapret elevated step: " + e);
            return 1;
        }
    }

    private static void RemoveServices(bool keepWinDivert = false)
    {
        Run("sc.exe", $"stop {ServiceName}");
        Run("sc.exe", $"delete {ServiceName}");
        foreach (var p in Process.GetProcessesByName("winws"))
        {
            try { p.Kill(); } catch { }
            p.Dispose();
        }
        if (keepWinDivert) return;
        foreach (var name in new[] { "WinDivert", "WinDivert14" })
        {
            Run("sc.exe", $"stop {name}");
            Run("sc.exe", $"delete {name}");
        }
    }

    private static (int Code, string Output) Run(string exe, string arguments)
    {
        using var p = Process.Start(new ProcessStartInfo(exe, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        var output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit(30_000);
        return (p.ExitCode, output);
    }

    // ------------------------------------------------------------------ open the real files

    /// <summary>Open the user's own service.bat (it asks for administrator rights itself).</summary>
    public static void OpenServiceBat(string folder) =>
        Process.Start(new ProcessStartInfo(Path.Combine(folder, "service.bat"))
        {
            UseShellExecute = true,
            WorkingDirectory = folder,
        });

    /// <summary>Run Tests: utils\test zapret.ps1, elevated like service.bat runs it.</summary>
    public static bool OpenTests(string folder)
    {
        var script = Path.Combine(folder, "utils", "test zapret.ps1");
        if (!File.Exists(script)) return false;
        try
        {
            Process.Start(new ProcessStartInfo("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\"")
            {
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = folder,
            });
            return true;
        }
        catch (Exception e) { Log.Write("zapret tests: " + e.Message); return false; }
    }
}
