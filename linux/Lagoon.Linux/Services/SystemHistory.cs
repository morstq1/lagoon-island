using System.Diagnostics;

namespace Lagoon.Services;

/// <summary>The last values of one measurement, oldest first, at most <see cref="Capacity"/> of them.</summary>
public sealed class Series(int capacity)
{
    private readonly double[] _values = new double[capacity];
    private int _start, _count;

    public int Capacity => capacity;
    public int Count => _count;

    public void Add(double v)
    {
        if (_count < capacity) _values[(_start + _count++) % capacity] = v;
        else { _values[_start] = v; _start = (_start + 1) % capacity; }
    }

    public double[] ToArray()
    {
        var a = new double[_count];
        for (int i = 0; i < _count; i++) a[i] = _values[(_start + i) % capacity];
        return a;
    }

    public double Last => _count == 0 ? 0 : _values[(_start + _count - 1) % capacity];
}

/// <summary>
/// The system widget's two minutes of history (a sample every 2 s): CPU, GPU, memory (%), network (bytes/s),
/// GPU temperature (°C, when the driver tells it).
/// </summary>
public sealed class SystemHistory
{
    public const int Samples = 60;
    public Series Cpu { get; } = new(Samples);
    public Series Gpu { get; } = new(Samples);
    public Series Ram { get; } = new(Samples);
    public Series NetDown { get; } = new(Samples);
    public Series NetUp { get; } = new(Samples);
    public Series GpuTemp { get; } = new(Samples);
}

/// <summary>
/// "Overheating" only when it really is: the GPU at 90 °C or more for half a minute. It clears below 85 °C, so a
/// temperature hovering at the line doesn't make the warning blink.
/// </summary>
public sealed class OverheatWatch
{
    public const double Hot = 90, Cool = 85;
    public static readonly TimeSpan Hold = TimeSpan.FromSeconds(30);
    private DateTime? _hotSince;

    public bool Warning { get; private set; }

    /// <summary>A new reading; true when the warning has just started (to tell the island once).</summary>
    public bool Update(double? celsius, DateTime now)
    {
        if (celsius is not { } t) { _hotSince = null; Warning = false; return false; }
        if (Warning) { if (t < Cool) { Warning = false; _hotSince = null; } return false; }
        if (t < Hot) { _hotSince = null; return false; }
        _hotSince ??= now;
        if (now - _hotSince.Value < Hold) return false;
        Warning = true;
        return true;
    }
}

/// <summary>
/// The GPU's temperature and fan: nvidia-smi for NVIDIA (temperature, and the fan as a
/// percentage — NVIDIA does not give RPM through nvidia-smi), the amdgpu/i915/xe/nouveau
/// hwmon sensor in sysfs for AMD/Intel (temperature and fan*_input RPM). Either is null
/// when no adapter reports it — a stopped 0-RPM fan is indistinguishable from no fan
/// sensor, so 0 is reported as "not told", never shown as a real zero.
/// </summary>
public static class GpuSensor
{
    public sealed record Reading(double? Temperature, int? FanRpm, int? FanPercent);

    private static double? _cache;
    private static DateTime _cacheAt;

    public static double? Temperature()
    {
        if (DateTime.UtcNow - _cacheAt < TimeSpan.FromSeconds(2)) return _cache;
        _cacheAt = DateTime.UtcNow;
        try { _cache = SystemStats.GpuTemperature(); }
        catch (Exception ex) { Log.Write("gpu temperature: " + ex.Message); _cache = null; }
        return _cache;
    }

    /// <summary>The hottest adapter's temperature with its fan (background thread).</summary>
    public static Reading Read()
    {
        try
        {
            if (LinuxEnv.Has("nvidia-smi"))
            {
                var r = LinuxEnv.Run("nvidia-smi",
                    ["--query-gpu=temperature.gpu,fan.speed", "--format=csv,noheader,nounits"], 4000);
                if (r.Ok && ParseNvidiaSmi(r.Out) is { Temperature: not null } reading) return reading;
            }
            return ParseHwmon(ThermalSensors.ReadHwmon());
        }
        catch (Exception ex)
        {
            Log.Write("gpu sensor: " + ex.GetType().Name + ": " + ex.Message);
            return new Reading(null, null, null);
        }
    }

    /// <summary>Pure: nvidia-smi "temperature, fan%" lines ("[N/A]" = not reported).</summary>
    public static Reading ParseNvidiaSmi(string text)
    {
        double? hottest = null;
        int? fanPercent = null;
        foreach (var raw in text.Split('\n'))
        {
            var parts = raw.Split(',');
            if (parts.Length == 0) continue;
            if (!double.TryParse(parts[0].Trim(), out double t) || t is not (> 5 and < 150)) continue;
            int? fan = null;
            if (parts.Length > 1 && int.TryParse(parts[1].Trim(), out int f) && f is > 0 and <= 100) fan = f;
            if (hottest == null || t > hottest) { hottest = t; fanPercent = fan; }
        }
        return new Reading(hottest, null, fanPercent);
    }

    /// <summary>Pure: GPU temperature/fan out of hwmon devices (amdgpu, i915, xe, nouveau).</summary>
    public static Reading ParseHwmon(IEnumerable<ThermalSensors.Hwmon> devices)
    {
        double? hottest = null;
        int? fan = null;
        foreach (var dev in devices)
        {
            if (dev.Name is not ("amdgpu" or "i915" or "xe" or "nouveau" or "nvidia")) continue;
            foreach (var (file, text) in dev.Files)
            {
                if (!double.TryParse(text.Trim(), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double value)) continue;
                if (file.StartsWith("temp", StringComparison.Ordinal) && file.EndsWith("_input", StringComparison.Ordinal)
                    && ThermalSensors.MilliToCelsius(value) is { } t)
                    hottest = Math.Max(hottest ?? 0, t);
                else if (file.StartsWith("fan", StringComparison.Ordinal) && file.EndsWith("_input", StringComparison.Ordinal)
                    && ThermalSensors.PlausibleFan(value) is { } rpm)
                    fan = Math.Max(fan ?? 0, rpm);
            }
        }
        return new Reading(hottest, fan, null);
    }
}

/// <summary>Which programs load the processor most: CPU time used between two looks, per program name.</summary>
public sealed class CpuTop
{
    private Dictionary<int, (string Name, TimeSpan Cpu)> _last = new();
    private DateTime _lastAt;

    public sealed record Entry(string Name, double Percent);

    /// <summary>Program names with their share of all cores since the previous call, biggest first.</summary>
    public List<Entry> Sample(int n)
    {
        var now = DateTime.UtcNow;
        var current = new Dictionary<int, (string, TimeSpan)>();
        foreach (var p in Process.GetProcesses())
        {
            try { current[p.Id] = (p.ProcessName, p.TotalProcessorTime); }
            catch { /* system or protected: no access */ }
            finally { p.Dispose(); }
        }
        var result = new List<Entry>();
        if (_lastAt != default)
            result = Top(_last, current, (now - _lastAt).TotalSeconds, Environment.ProcessorCount, n);
        _last = current; _lastAt = now;
        return result;
    }

    /// <summary>Pure: the share of all cores each program name took between two snapshots.</summary>
    public static List<Entry> Top(IReadOnlyDictionary<int, (string Name, TimeSpan Cpu)> before, IReadOnlyDictionary<int, (string Name, TimeSpan Cpu)> after,
                                  double seconds, int cores, int n)
    {
        if (seconds <= 0 || cores <= 0) return [];
        var byName = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (pid, (name, cpu)) in after)
        {
            if (name is "Idle" or "System Idle Process") continue;
            if (!before.TryGetValue(pid, out var b) || b.Name != name) continue;   // new, or the id was reused
            double used = (cpu - b.Cpu).TotalSeconds;
            if (used <= 0) continue;
            byName[name] = byName.GetValueOrDefault(name) + used;
        }
        return byName.Select(kv => new Entry(kv.Key, Math.Min(100, kv.Value / seconds / cores * 100)))
                     .OrderByDescending(e => e.Percent).Take(n).ToList();
    }
}
