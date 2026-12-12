using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace Lagoon.Services;

/// <summary>
/// What the network is doing. Windows does not give per-program byte counts without admin rights or a
/// driver, so this shows the honest parts: the whole computer's speed (interface counters) and which
/// programs hold open connections right now (the TCP table, readable by anyone).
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

    // GetExtendedTcpTable (iphlpapi): every TCP connection with its owner's pid, no admin needed.
    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int ipVersion, int tableClass, int reserved);

    private const int AfInet = 2, TcpTableOwnerPidAll = 5, StateEstablished = 5;

    private static List<int> EstablishedPids()
    {
        var pids = new List<int>();
        int size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, false, AfInet, TcpTableOwnerPidAll, 0);
        if (size <= 0) return pids;
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (GetExtendedTcpTable(buffer, ref size, false, AfInet, TcpTableOwnerPidAll, 0) != 0) return pids;
            int count = Marshal.ReadInt32(buffer);
            // MIB_TCPROW_OWNER_PID: state, local addr, local port, remote addr, remote port, pid (6 × 4 bytes)
            for (int i = 0; i < count; i++)
            {
                int row = 4 + i * 24;
                if (Marshal.ReadInt32(buffer, row) == StateEstablished)
                    pids.Add(Marshal.ReadInt32(buffer, row + 20));
            }
        }
        catch (Exception ex) { Log.Write("network: tcp table: " + ex.GetType().Name); }
        finally { Marshal.FreeHGlobal(buffer); }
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
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + @"\Downloads",
        Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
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

    /// <summary>To the Recycle Bin (undoable), never a hard delete. False when Windows refused.</summary>
    public static bool Recycle(string path)
    {
        var op = new ShFileOp
        {
            Func = FoDelete,
            From = path + "\0\0",
            Flags = FofAllowUndo | FofNoConfirmation | FofSilent,
        };
        try { return SHFileOperation(ref op) == 0 && !File.Exists(path); }
        catch (Exception ex) { Log.Write("disk recycle: " + ex.GetType().Name); return false; }
    }

    private const uint FoDelete = 3;
    private const ushort FofSilent = 0x0004, FofNoConfirmation = 0x0010, FofAllowUndo = 0x0040;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileOp
    {
        public IntPtr Hwnd;
        public uint Func;
        [MarshalAs(UnmanagedType.LPWStr)] public string From;
        [MarshalAs(UnmanagedType.LPWStr)] public string? To;
        public ushort Flags;
        public bool AnyAborted;
        public IntPtr NameMappings;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Title;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref ShFileOp op);
}
