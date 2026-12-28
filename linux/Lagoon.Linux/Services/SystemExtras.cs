using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;

namespace Lagoon.Services;

/// <summary>
/// What the network is doing: the whole computer's speed (interface counters) and which
/// programs hold open connections right now (/proc/net/tcp + fd socket inodes, own processes).
/// </summary>
public static class NetworkMonitor
{
    public sealed record Totals(long Received, long Sent);
    public sealed record ProgramUse(string Name, int Connections);

    public static Totals ReadTotals()
    {
        long rx = 0, tx = 0;
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            try { var s = nic.GetIPStatistics(); rx += s.BytesReceived; tx += s.BytesSent; }
            catch { /* an adapter that went away mid-read */ }
        }
        return new(rx, tx);
    }

    /// <summary>Bytes a second between two readings.</summary>
    public static (double Down, double Up) Speed(Totals before, Totals after, double seconds) =>
        seconds <= 0 ? (0, 0) : (Math.Max(0, after.Received - before.Received) / seconds,
                                 Math.Max(0, after.Sent - before.Sent) / seconds);

    /// <summary>Programs with established TCP connections, most connections first.</summary>
    public static List<ProgramUse> Programs() => Group(EstablishedPids(), PidName);

    public static List<ProgramUse> Group(IEnumerable<int> pids, Func<int, string?> nameOf) =>
        pids.GroupBy(p => p)
            .Select(g => new ProgramUse(nameOf(g.Key) ?? "", g.Count()))
            .Where(p => p.Name.Length > 0)
            .GroupBy(p => p.Name)
            .Select(g => new ProgramUse(g.Key, g.Sum(p => p.Connections)))
            .OrderByDescending(p => p.Connections).ThenBy(p => p.Name)
            .ToList();

    private static string? PidName(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return p.ProcessName; }
        catch { return null; }
    }

    /// <summary>
    /// Pids with established TCP connections: /proc/net/tcp{,6} rows in state
    /// 01 give socket inodes; /proc/&lt;pid&gt;/fd symlinks socket:[inode] give
    /// the owners (only own processes are readable without root — honest).
    /// </summary>
    private static List<int> EstablishedPids()
    {
        var inodes = new HashSet<string>();
        foreach (var file in new[] { "/proc/net/tcp", "/proc/net/tcp6" })
        {
            try
            {
                foreach (var line in File.ReadLines(file).Skip(1))
                {
                    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length > 9 && parts[3] == "01") inodes.Add(parts[9]);
                }
            }
            catch { /* no proc net */ }
        }
        var pids = new List<int>();
        if (inodes.Count == 0) return pids;
        foreach (var procDir in Directory.EnumerateDirectories("/proc"))
        {
            if (!int.TryParse(Path.GetFileName(procDir), out int pid)) continue;
            try
            {
                foreach (var fd in Directory.EnumerateFiles(Path.Combine(procDir, "fd")))
                {
                    var target = new FileInfo(fd).LinkTarget;
                    if (target != null && target.StartsWith("socket:[", StringComparison.Ordinal)
                        && inodes.Contains(target[8..^1]))
                        pids.Add(pid);
                }
            }
            catch { /* other user's process */ }
        }
        return pids;
    }
}

/// <summary>
/// Big files in the user's own folders, for the disk cleanup card. Nothing is deleted by itself: the island
/// shows the list and deletes only what the user confirms, to the Recycle Bin. System folders are never scanned.
/// </summary>
public static class DiskScan
{
    public sealed record BigFile(string Path, long Size, DateTime Changed);

    public static string[] UserFolders() =>
    [
        LinuxEnv.DownloadsDir,
        LinuxEnv.DesktopDir,
        LinuxEnv.DocumentsDir,
        LinuxEnv.PicturesDir,
        LinuxEnv.VideosDir,
    ];

    /// <summary>The biggest files (at least <paramref name="minBytes"/>) across the folders, biggest first.</summary>
    public static List<BigFile> Biggest(IEnumerable<string> folders, long minBytes, int max = 30)
    {
        var found = new List<BigFile>();
        foreach (var folder in folders.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(folder)) continue;
            try
            {
                foreach (var f in Directory.EnumerateFiles(folder, "*", new EnumerationOptions
                         { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                {
                    try
                    {
                        var info = new FileInfo(f);
                        if (info.Length >= minBytes) found.Add(new(f, info.Length, info.LastWriteTime));
                    }
                    catch { /* vanished or locked mid-scan */ }
                }
            }
            catch (Exception ex) { Log.Write("disk scan: " + ex.GetType().Name); }
        }
        return found.OrderByDescending(f => f.Size).Take(max).ToList();
    }

    public static string SizeText(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} ГБ",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0} МБ",
        _ => $"{Math.Max(1, bytes >> 10)} КБ",
    };

    /// <summary>To the Trash (undoable, freedesktop spec), never a hard delete.</summary>
    public static bool Recycle(string path)
    {
        try
        {
            if (LinuxEnv.Has("gio"))
                return LinuxEnv.Run("gio", ["trash", "--", path], 15000).Code == 0 && !File.Exists(path) && !Directory.Exists(path);
            if (LinuxEnv.Has("trash-put"))
                return LinuxEnv.Run("trash-put", ["--", path], 15000).Code == 0 && !File.Exists(path);
            return TrashManual(path);
        }
        catch (Exception ex) { Log.Write("disk recycle: " + ex.GetType().Name); return false; }
    }

    private static bool TrashManual(string path)
    {
        var trash = Path.Combine(
            Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } d ? d
                : Path.Combine(LinuxEnv.Home, ".local", "share"), "Trash");
        var files = Path.Combine(trash, "files");
        var info = Path.Combine(trash, "info");
        Directory.CreateDirectory(files);
        Directory.CreateDirectory(info);
        string name = Path.GetFileName(path.TrimEnd('/'));
        string dest = Path.Combine(files, name);
        for (int i = 1; File.Exists(dest) || Directory.Exists(dest); i++)
            dest = Path.Combine(files, $"{Path.GetFileNameWithoutExtension(name)}.{i}{Path.GetExtension(name)}");
        File.WriteAllText(Path.Combine(info, Path.GetFileName(dest) + ".trashinfo"),
            "[Trash Info]\nPath=" + Uri.EscapeDataString(Path.GetFullPath(path)).Replace("%2F", "/")
            + "\nDeletionDate=" + DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss") + "\n");
        if (Directory.Exists(path)) Directory.Move(path, dest);
        else File.Move(path, dest);
        return true;
    }
}
