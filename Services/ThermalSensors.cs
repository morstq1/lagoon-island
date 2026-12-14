using System.Runtime.InteropServices;

namespace Lagoon.Services;

/// <summary>
/// What Windows honestly tells a program without administrator rights and without a vendor driver
/// about heat — and nothing more:
///
/// - GPU temperature and fan: the display driver's performance data (WDDM 2.7+), the same source
///   Task Manager uses — see <see cref="GpuSensor"/>.
/// - CPU temperature: there is no such API. The real core sensors sit behind privileged MSR /
///   vendor-driver access, and WMI's MSAcpi_ThermalZoneTemperature usually needs administrator
///   rights and is often empty. The one unprivileged source is the documented performance
///   counter "\Thermal Zone Information(*)\Temperature" — the ACPI thermal zone near the CPU,
///   in kelvin. That is what is read here, and the UI calls it a thermal zone, not the CPU.
///   Many machines report no zone at all, or a placeholder; implausible values are dropped and
///   the UI then says plainly that Windows does not give the temperature without admin/driver.
/// - CPU fan speed: no unprivileged source at all; the UI says so instead of showing a zero.
///
/// Read from a background thread, and only while the System page is open.
/// </summary>
public static class ThermalZone
{
    private static readonly object Gate = new();
    private static IntPtr _query, _counter;
    private static long _retryAt;   // TickCount64: when a failed open may be tried again

    /// <summary>Pure: a thermal-zone counter value (kelvin) as °C, or null when it cannot be a
    /// real reading — 0, the 273.15 K placeholder, a frozen ACPI stub, or nonsense.</summary>
    public static double? KelvinToCelsius(double kelvin)
    {
        double celsius = kelvin - 273.15;
        return celsius is > 5 and < 120 ? celsius : null;
    }

    /// <summary>Pure: the hottest plausible zone of a counter reading, or null when none is plausible.</summary>
    public static double? Hottest(IEnumerable<double> kelvinValues)
    {
        double? hottest = null;
        foreach (var k in kelvinValues)
            if (KelvinToCelsius(k) is { } c) hottest = Math.Max(hottest ?? double.MinValue, c);
        return hottest;
    }

    /// <summary>The hottest ACPI thermal zone in °C, or null when Windows reports none.</summary>
    public static double? Read()
    {
        lock (Gate)
        {
            try
            {
                if (_counter == IntPtr.Zero)
                {
                    if (Environment.TickCount64 < _retryAt) return null;
                    if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0 ||
                        PdhAddEnglishCounter(_query, @"\Thermal Zone Information(*)\Temperature", IntPtr.Zero, out _counter) != 0)
                    {
                        // no thermal zones on this machine (common): do not hammer PDH every poll,
                        // but ask again in a minute in case the driver was still starting
                        _retryAt = Environment.TickCount64 + 60_000;
                        if (_query != IntPtr.Zero) PdhCloseQuery(_query);
                        _query = _counter = IntPtr.Zero;
                        return null;
                    }
                }
                if (PdhCollectQueryData(_query) != 0) return null;
                return Hottest(ReadArray(_counter));
            }
            catch (Exception ex)
            {
                Log.Write("thermal zone: " + ex.GetType().Name + ": " + ex.Message);
                return null;
            }
        }
    }

    /// <summary>Every instance of the wildcard counter (one per ACPI zone).</summary>
    private static List<double> ReadArray(IntPtr counter)
    {
        var values = new List<double>();
        uint size = 0;
        int r = PdhGetFormattedCounterArray(counter, PDH_FMT_DOUBLE, ref size, out var count, IntPtr.Zero);
        if (r != PDH_MORE_DATA || size == 0) return values;
        var buf = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(counter, PDH_FMT_DOUBLE, ref size, out count, buf) != 0) return values;
            int item = Marshal.SizeOf<PDH_FMT_COUNTERVALUE_ITEM>();
            for (int i = 0; i < count; i++)
            {
                var it = Marshal.PtrToStructure<PDH_FMT_COUNTERVALUE_ITEM>(buf + i * item);
                if (it.Value.CStatus == 0) values.Add(it.Value.Value);
            }
            return values;
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    // ------------------------------------------------------------------ PDH

    private const uint PDH_FMT_DOUBLE = 0x00000200;
    private const int PDH_MORE_DATA = unchecked((int)0x800007D2);

    [StructLayout(LayoutKind.Sequential)]
    private struct PDH_FMT_COUNTERVALUE { public uint CStatus; public double Value; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PDH_FMT_COUNTERVALUE_ITEM { public IntPtr Name; public PDH_FMT_COUNTERVALUE Value; }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern int PdhOpenQuery(string? source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern int PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] private static extern int PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern int PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr buffer);
    [DllImport("pdh.dll")] private static extern int PdhCloseQuery(IntPtr query);
}
