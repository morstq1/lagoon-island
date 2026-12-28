using System.IO;

namespace Lagoon.Services;

/// <summary>
/// CPU (/proc/stat), GPU and RAM (/proc/meminfo) load. Sample from a
/// background thread. GPU: nvidia-smi for NVIDIA, amdgpu's gpu_busy_percent
/// in sysfs for AMD; Intel iGPUs expose no busy counter without root
/// (intel_gpu_top needs CAP_PERFMON), so there the load honestly reads 0
/// while the name and temperature still show.
/// </summary>
public sealed class SystemStats : IDisposable
{
    public sealed record Snapshot(double Cpu, double Gpu, double Ram, double RamUsedGb, double RamTotalGb, string GpuName);

    private long _cpuTotal, _cpuIdle;
    private string _gpuName = "";
    private bool _opened;

    public Snapshot? Last { get; private set; }

    public Snapshot Sample()
    {
        if (!_opened) { _opened = true; _gpuName = GpuNames().FirstOrDefault() ?? ""; ReadCpu(); }
        double cpu = ReadCpu();
        double gpu = GpuLoad();
        var (totalGb, availGb) = ReadMem();
        double ram = totalGb > 0 ? (totalGb - availGb) / totalGb * 100 : 0;
        Last = new Snapshot(Math.Clamp(cpu, 0, 100), Math.Clamp(gpu, 0, 100), ram,
            Math.Max(0, totalGb - availGb), totalGb, _gpuName);
        return Last;
    }

    private double ReadCpu()
    {
        try
        {
            var line = File.ReadLines("/proc/stat").FirstOrDefault(l => l.StartsWith("cpu ", StringComparison.Ordinal));
            if (line == null) return 0;
            var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(long.Parse).ToArray();
            // user nice system idle iowait irq softirq steal …
            long idle = f[3] + (f.Length > 4 ? f[4] : 0);
            long total = f.Sum();
            long dTotal = total - _cpuTotal, dIdle = idle - _cpuIdle;
            _cpuTotal = total; _cpuIdle = idle;
            return dTotal > 0 ? (1 - (double)dIdle / dTotal) * 100 : 0;
        }
        catch { return 0; }
    }

    private static (double TotalGb, double AvailGb) ReadMem()
    {
        double total = 0, avail = 0;
        try
        {
            foreach (var line in File.ReadLines("/proc/meminfo"))
            {
                if (line.StartsWith("MemTotal:", StringComparison.Ordinal)) total = Kb(line);
                else if (line.StartsWith("MemAvailable:", StringComparison.Ordinal)) avail = Kb(line);
                if (total > 0 && avail > 0) break;
            }
        }
        catch { /* no /proc here */ }
        return (total / 1048576.0, avail / 1048576.0);
        static double Kb(string line) =>
            double.TryParse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1], out var v) ? v : 0;
    }

    // ------------------------------------------------------------------ GPU

    private double _gpuCache;
    private DateTime _gpuAt;

    private double GpuLoad()
    {
        if (DateTime.UtcNow - _gpuAt < TimeSpan.FromSeconds(1)) return _gpuCache;
        _gpuAt = DateTime.UtcNow;
        _gpuCache = NvidiaLoad() ?? AmdLoad() ?? 0;
        return _gpuCache;
    }

    private static double? NvidiaLoad()
    {
        if (!LinuxEnv.Has("nvidia-smi")) return null;
        var r = LinuxEnv.Run("nvidia-smi",
            ["--query-gpu=utilization.gpu", "--format=csv,noheader,nounits"], 4000);
        if (!r.Ok) return null;
        var values = r.Out.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => double.TryParse(l.Trim(), out var v) ? v : (double?)null)
            .Where(v => v.HasValue).Select(v => v!.Value).ToList();
        return values.Count > 0 ? values.Max() : null;
    }

    private static double? AmdLoad()
    {
        try
        {
            double? best = null;
            foreach (var card in Directory.EnumerateDirectories("/sys/class/drm", "card*"))
            {
                var file = Path.Combine(card, "device", "gpu_busy_percent");
                if (File.Exists(file) && double.TryParse(File.ReadAllText(file).Trim(), out var v))
                    best = Math.Max(best ?? 0, v);
            }
            return best;
        }
        catch { return null; }
    }

    /// <summary>GPU temperature in °C (hottest card), or null when no sensor answers.</summary>
    internal static double? GpuTemperature()
    {
        if (LinuxEnv.Has("nvidia-smi"))
        {
            var r = LinuxEnv.Run("nvidia-smi",
                ["--query-gpu=temperature.gpu", "--format=csv,noheader,nounits"], 4000);
            if (r.Ok)
            {
                var values = r.Out.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                    .Select(l => double.TryParse(l.Trim(), out var v) ? v : (double?)null)
                    .Where(v => v is > 5 and < 150).Select(v => v!.Value).ToList();
                if (values.Count > 0) return values.Max();
            }
        }
        try
        {
            double? hottest = null;
            foreach (var hwmon in Directory.EnumerateDirectories("/sys/class/hwmon"))
            {
                var nameFile = Path.Combine(hwmon, "name");
                if (!File.Exists(nameFile)) continue;
                var name = File.ReadAllText(nameFile).Trim();
                if (name is not ("amdgpu" or "i915" or "xe" or "nouveau")) continue;
                foreach (var temp in Directory.EnumerateFiles(hwmon, "temp*_input"))
                    if (double.TryParse(File.ReadAllText(temp).Trim(), out var milli))
                    {
                        double t = milli / 1000.0;
                        if (t is > 5 and < 150) hottest = Math.Max(hottest ?? 0, t);
                    }
            }
            return hottest;
        }
        catch { return null; }
    }

    /// <summary>Graphics card names, the one driving the main screen first (lspci, sysfs vendor fallback).</summary>
    internal static List<string> GpuNames()
    {
        var names = new List<string>();
        if (LinuxEnv.Has("lspci"))
        {
            var r = LinuxEnv.Run("lspci", [], 4000);
            if (r.Ok)
                foreach (var line in r.Out.Split('\n'))
                {
                    if (!line.Contains("VGA compatible controller", StringComparison.Ordinal)
                        && !line.Contains("3D controller", StringComparison.Ordinal)
                        && !line.Contains("Display controller", StringComparison.Ordinal)) continue;
                    var name = line[(line.IndexOf(": ", StringComparison.Ordinal) + 2)..].Trim();
                    // "NVIDIA Corporation GA104 [GeForce RTX 3070]" → "GeForce RTX 3070"
                    int bracket = name.IndexOf('[');
                    if (bracket >= 0 && name.EndsWith(']')) name = name[(bracket + 1)..^1];
                    name = name.Replace(" Corporation", "").Replace("Advanced Micro Devices, Inc. [AMD/ATI]", "AMD").Trim();
                    if (name.Length > 0 && !names.Contains(name)) names.Add(name);
                }
        }
        if (names.Count == 0)
        {
            try
            {
                foreach (var card in Directory.EnumerateDirectories("/sys/class/drm", "card*"))
                {
                    var vendorFile = Path.Combine(card, "device", "vendor");
                    if (!File.Exists(vendorFile)) continue;
                    var name = File.ReadAllText(vendorFile).Trim().ToLowerInvariant() switch
                    {
                        "0x10de" => "NVIDIA",
                        "0x1002" => "AMD Radeon",
                        "0x8086" => "Intel Graphics",
                        _ => "",
                    };
                    if (name.Length > 0 && !names.Contains(name)) names.Add(name);
                }
            }
            catch { /* no drm here */ }
        }
        // a discrete card first, the integrated one after (as on Windows)
        return names.OrderBy(n => n.Contains("Intel", StringComparison.OrdinalIgnoreCase) ? 1 : 0).ToList();
    }

    public void Dispose() { }
}
