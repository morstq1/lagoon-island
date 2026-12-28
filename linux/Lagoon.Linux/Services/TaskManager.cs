using System.Diagnostics;

namespace Lagoon.Services;

/// <summary>
/// The island's own task manager data: a process snapshot with honest CPU% (delta of processor
/// time over wall time, divided by core count), grouping apps with windows first, background
/// processes after, same-name processes folded into one group with sums. Window titles come
/// from X11 (Wayland hides other apps' windows — titles are empty there, honestly).
/// </summary>
public static class TaskManager
{
    public sealed record Proc(int Pid, string Name, string Title, string Path, double Cpu,
        long Mem, int Session, bool HasWindow, bool IsSelf, string Priority);

    public sealed record Group(string Name, IReadOnlyList<Proc> Items, double Cpu, long Mem,
        bool IsApp, string Title, string Path)
    {
        public int Count => Items.Count;
    }

    public enum SortKey { Name, Cpu, Mem }

    /// <summary>CPU percent of the whole machine: processor-time delta over wall delta and cores.</summary>
    public static double CpuPercent(TimeSpan cpuDelta, TimeSpan wallDelta, int cores)
    {
        if (wallDelta <= TimeSpan.Zero || cores <= 0 || cpuDelta <= TimeSpan.Zero) return 0;
        return Math.Clamp(cpuDelta.TotalMilliseconds / wallDelta.TotalMilliseconds / cores * 100.0, 0, 100);
    }

    public static string FormatMem(long bytes)
    {
        if (bytes < 1024L * 1024) return $"{bytes / 1024.0:0} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / 1048576.0:0} MB";
        return $"{bytes / 1073741824.0:0.0} GB";
    }

    /// <summary>Processes the session cannot live without: ending them logs you out or worse.</summary>
    private static readonly HashSet<string> Critical = new(StringComparer.OrdinalIgnoreCase)
    {
        "systemd", "init", "kthreadd", "dbus-daemon", "dbus-broker", "Xorg", "Xwayland",
        "gnome-shell", "kwin_wayland", "kwin_x11", "systemd-logind", "systemd-udevd",
    };

    /// <summary>Killable in theory, painful in practice: warn hard.</summary>
    private static readonly HashSet<string> Painful = new(StringComparer.OrdinalIgnoreCase)
    {
        "plasmashell", "xfce4-panel", "pipewire", "wireplumber", "pulseaudio",
        "NetworkManager", "wpa_supplicant", "gnome-session-binary", "ksmserver",
    };

    public static bool IsCritical(Proc p) => p.Pid <= 1 || Critical.Contains(p.Name);
    public static bool IsPainful(Proc p) => p.IsSelf || Painful.Contains(p.Name);

    /// <summary>Fold same-name processes into groups; apps (any visible window) before background.</summary>
    public static List<Group> GroupUp(IEnumerable<Proc> procs, SortKey sort, bool descending, string query)
    {
        var q = query.Trim();
        var filtered = procs.Where(p => q.Length == 0
            || p.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
            || p.Title.Contains(q, StringComparison.OrdinalIgnoreCase));
        var groups = filtered
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var items = g.OrderByDescending(p => p.Cpu).ThenByDescending(p => p.Mem).ToList();
                var titled = items.FirstOrDefault(p => p.Title.Length > 0);
                return new Group(items[0].Name, items, items.Sum(p => p.Cpu), items.Sum(p => p.Mem),
                    items.Any(p => p.HasWindow), titled?.Title ?? "",
                    items.FirstOrDefault(p => p.Path.Length > 0)?.Path ?? "");
            })
            .ToList();
        Comparison<Group> by = sort switch
        {
            SortKey.Cpu => (a, b) => a.Cpu.CompareTo(b.Cpu),
            SortKey.Mem => (a, b) => a.Mem.CompareTo(b.Mem),
            _ => (a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase),
        };
        groups.Sort((a, b) =>
        {
            int app = b.IsApp.CompareTo(a.IsApp);          // apps first, always
            if (app != 0) return app;
            int c = by(a, b);
            return descending ? -c : c;
        });
        return groups;
    }

    // ------------------------------------------------------------------ snapshot

    private static readonly Dictionary<int, (TimeSpan Cpu, DateTime At)> Prev = new();
    private static readonly Dictionary<int, string> PathCache = new();
    private static readonly object Gate = new();

    /// <summary>One snapshot; call from a background thread. First call reports CPU 0 (no delta yet).</summary>
    public static List<Proc> Snapshot()
    {
        int self = Environment.ProcessId;
        int cores = Math.Max(1, Environment.ProcessorCount);
        var now = DateTime.UtcNow;
        var list = new List<Proc>();
        var seen = new HashSet<int>();
        var titles = WindowTitles();
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                int pid = p.Id;
                seen.Add(pid);
                var cpuTime = Safe(() => p.TotalProcessorTime, TimeSpan.Zero);
                double cpu = 0;
                lock (Gate)
                {
                    if (Prev.TryGetValue(pid, out var prev))
                        cpu = CpuPercent(cpuTime - prev.Cpu, now - prev.At, cores);
                    Prev[pid] = (cpuTime, now);
                }
                string title = titles.TryGetValue(pid, out var tt) ? tt : "";
                bool hasWindow = title.Length > 0;
                string path;
                lock (Gate) PathCache.TryGetValue(pid, out path!);
                if (path == null)
                {
                    path = Native.ProcessPath((uint)pid);
                    lock (Gate) { if (PathCache.Count > 1024) PathCache.Clear(); PathCache[pid] = path; }
                }
                list.Add(new Proc(pid, Safe(() => p.ProcessName, "?"), title, path, cpu,
                    Safe(() => p.WorkingSet64, 0L), Safe(() => p.SessionId, -1), hasWindow,
                    pid == self, Safe(() => p.PriorityClass.ToString(), "")));
            }
            catch { /* process died mid-enumeration */ }
            finally { p.Dispose(); }
        }
        lock (Gate)
        {
            foreach (var pid in Prev.Keys.Where(k => !seen.Contains(k)).ToList()) Prev.Remove(pid);
            foreach (var pid in PathCache.Keys.Where(k => !seen.Contains(k)).ToList()) PathCache.Remove(pid);
        }
        return list;
    }

    private static T Safe<T>(Func<T> f, T fallback) { try { return f(); } catch { return fallback; } }

    private static Dictionary<int, string> WindowTitles()
    {
        var map = new Dictionary<int, string>();
        if (!X11Native.Available) return map;
        foreach (var w in X11Native.ClientList())
        {
            int pid = X11Native.WindowPid(w);
            if (pid <= 0) continue;
            var title = X11Native.WindowTitle(w);
            if (title.Length > 0 && !map.ContainsKey(pid)) map[pid] = title;
        }
        return map;
    }

    /// <summary>End a process (SIGTERM first — apps get to save). Null on success, error text otherwise.</summary>
    public static string? Kill(int pid)
    {
        if (pid <= 1) return L.T("Этот процесс завершать нельзя");
        if (LinuxEnv.Signal(pid, LinuxEnv.SigTerm)) return null;
        try
        {
            using var p = Process.GetProcessById(pid);
            p.Kill();   // SIGKILL on Unix
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    [System.Runtime.InteropServices.DllImport("libc", SetLastError = true)]
    private static extern int setpriority(int which, int who, int prio);

    public static string? SetPriority(int pid, ProcessPriorityClass level)
    {
        // Windows priority classes -> nice values (PRIO_PROCESS = 0)
        int nice = level switch
        {
            ProcessPriorityClass.Idle => 19,
            ProcessPriorityClass.BelowNormal => 10,
            ProcessPriorityClass.Normal => 0,
            ProcessPriorityClass.AboveNormal => -5,
            ProcessPriorityClass.High => -10,
            ProcessPriorityClass.RealTime => -20,
            _ => 0,
        };
        if (setpriority(0, pid, nice) == 0) return null;
        int err = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
        return err == 13
            ? L.T("Повышение приоритета требует прав администратора")
            : $"setpriority: errno {err}";
    }

    /// <summary>Total network bytes received+sent across real adapters, for the header graph.</summary>
    public static long NetBytesTotal()
    {
        long total = 0;
        try
        {
            foreach (var nic in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up
                    || nic.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                var s = nic.GetIPv4Statistics();
                total += s.BytesReceived + s.BytesSent;
            }
        }
        catch { }
        return total;
    }
}
