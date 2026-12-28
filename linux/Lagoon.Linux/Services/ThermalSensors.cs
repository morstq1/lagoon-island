namespace Lagoon.Services;

/// <summary>
/// Heat, as Linux honestly reports it without root — /sys/class/hwmon:
///
/// - CPU temperature: the coretemp (Intel) / k10temp / zenpower (AMD) / cpu_thermal
///   (ARM) sensor. The package/Tctl reading is preferred over a single core; when only
///   cores report, the hottest core is shown and the UI calls it that.
/// - Fans: fan*_input of the motherboard sensors (nct6775, it87, dell_smm, thinkpad…).
///   A stopped fan reads 0 and is indistinguishable from no fan — reported as "not told",
///   never shown as a real zero.
/// - GPU temperature and fan: <see cref="GpuSensor"/> (nvidia-smi / amdgpu hwmon).
///
/// What no sensor reports is null and the UI says "нет данных" plainly — never a fake
/// number. Read from a background thread, only while the System page is open.
/// The parsing is pure over (file name → contents) maps so it can be unit-tested
/// without hardware.
/// </summary>
public static class ThermalSensors
{
    public sealed record Reading(double? CpuTemperature, bool CpuIsPackage, int? FanRpm);

    private static readonly string[] CpuSensors = ["coretemp", "k10temp", "zenpower", "cpu_thermal", "acpitz"];
    private static readonly string[] GpuSensors = ["amdgpu", "i915", "xe", "nouveau", "nvidia"];

    /// <summary>Pure: a hwmon temp*_input value (millidegrees) as °C, or null when it cannot
    /// be a real reading — 0, a frozen stub, or nonsense.</summary>
    public static double? MilliToCelsius(double milli)
    {
        double celsius = milli / 1000.0;
        return celsius is > 5 and < 130 ? celsius : null;
    }

    /// <summary>Pure: is this fan value a real reading, or "nothing to say" (0 / nonsense)?</summary>
    public static int? PlausibleFan(double rpm) => rpm is > 0 and < 30000 ? (int)Math.Round(rpm) : null;

    /// <summary>One hwmon device as read from sysfs: its driver name and its files.</summary>
    public sealed record Hwmon(string Name, IReadOnlyDictionary<string, string> Files);

    /// <summary>
    /// Pure: the CPU temperature and the fastest fan out of a set of hwmon devices.
    /// Package/Tctl labels win for the CPU; GPU sensors are not CPU sensors and their
    /// fans belong to the GPU reading, not this one.
    /// </summary>
    public static Reading Parse(IEnumerable<Hwmon> devices)
    {
        double? package = null, hottestCore = null;
        int? fan = null;
        foreach (var dev in devices)
        {
            bool isCpu = CpuSensors.Contains(dev.Name, StringComparer.OrdinalIgnoreCase);
            bool isGpu = GpuSensors.Contains(dev.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var (file, text) in dev.Files)
            {
                if (!double.TryParse(text.Trim(), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double value)) continue;
                if (isCpu && file.StartsWith("temp", StringComparison.Ordinal) && file.EndsWith("_input", StringComparison.Ordinal))
                {
                    if (MilliToCelsius(value) is not { } t) continue;
                    string label = dev.Files.TryGetValue(file[..^6] + "_label", out var l) ? l.Trim() : "";
                    if (IsPackageLabel(label)) package = Math.Max(package ?? 0, t);
                    else hottestCore = Math.Max(hottestCore ?? 0, t);
                }
                else if (!isGpu && file.StartsWith("fan", StringComparison.Ordinal) && file.EndsWith("_input", StringComparison.Ordinal))
                {
                    if (PlausibleFan(value) is { } rpm) fan = Math.Max(fan ?? 0, rpm);
                }
            }
        }
        return new Reading(package ?? hottestCore, package != null, fan);
    }

    /// <summary>Pure: does this temp label name the whole package (not one core)?</summary>
    public static bool IsPackageLabel(string label) =>
        label.Contains("Package", StringComparison.OrdinalIgnoreCase)
        || label.Contains("Tctl", StringComparison.OrdinalIgnoreCase)
        || label.Contains("Tdie", StringComparison.OrdinalIgnoreCase)
        || label.Contains("CPU", StringComparison.OrdinalIgnoreCase);

    /// <summary>Read /sys/class/hwmon now (background thread). Missing/unreadable = no data.</summary>
    public static Reading Read()
    {
        try { return Parse(ReadHwmon()); }
        catch (Exception ex) { Log.Write("thermal sensors: " + ex.GetType().Name + ": " + ex.Message); return new Reading(null, false, null); }
    }

    internal static List<Hwmon> ReadHwmon()
    {
        var devices = new List<Hwmon>();
        if (!Directory.Exists("/sys/class/hwmon")) return devices;
        foreach (var dir in Directory.EnumerateDirectories("/sys/class/hwmon"))
        {
            try
            {
                var nameFile = Path.Combine(dir, "name");
                if (!File.Exists(nameFile)) continue;
                var files = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var pattern in new[] { "temp*_input", "temp*_label", "fan*_input" })
                    foreach (var file in Directory.EnumerateFiles(dir, pattern))
                    {
                        try { files[Path.GetFileName(file)] = File.ReadAllText(file); }
                        catch { /* a sensor that needs root / went away: no data, honestly */ }
                    }
                devices.Add(new Hwmon(File.ReadAllText(nameFile).Trim(), files));
            }
            catch { /* device went away mid-read */ }
        }
        return devices;
    }
}
