using System.Diagnostics;

namespace Lagoon.Services;

/// <summary>
/// Programs Lagoon works alongside (Settings → Supported programs). The honest rule
/// for every entry: Lagoon only watches whether the program runs — it never reads
/// what the program sees, and where there is no public protocol it says so instead
/// of pretending to integrate.
/// </summary>
public static class SupportedApps
{
    /// <summary>Axel Keys: fixes layout and typos as you type, system-wide.</summary>
    public const string AxelName = "Axel Keys";
    public const string AxelReleasesUrl = "https://github.com/ARTEMKOPIK/axel-keys/releases";

    /// <summary>Process names (no .exe) Axel Keys runs under.</summary>
    internal static readonly string[] AxelProcessNames = ["AxelKeys", "axel-keys", "Axel Keys"];

    /// <summary>Is this process name Axel Keys? Case-insensitive, .exe tolerated.</summary>
    internal static bool IsAxelProcess(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return false;
        string name = processName.Trim();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        return AxelProcessNames.Any(p => string.Equals(p, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Should Lagoon's own layout/typo fixing stand down? Only when the user left the
    /// Axel Keys hint on and Axel Keys is actually running — two fixers on one word
    /// would change it twice.
    /// </summary>
    internal static bool OwnFixingPaused(bool hintOn, bool axelRunning) => hintOn && axelRunning;

    private static readonly object Gate = new();
    private static bool _axelRunning;
    private static DateTime _axelCheckedAt = DateTime.MinValue;

    /// <summary>
    /// Is Axel Keys running right now? A live process check, cached for two seconds
    /// so the keyboard hook can ask on every word without enumerating processes.
    /// </summary>
    public static bool AxelRunning()
    {
        lock (Gate)
        {
            if ((DateTime.UtcNow - _axelCheckedAt).TotalSeconds < 2) return _axelRunning;
            _axelCheckedAt = DateTime.UtcNow;
            _axelRunning = AxelProcessNames.Any(name =>
            {
                try
                {
                    var found = Process.GetProcessesByName(name);
                    foreach (var p in found) p.Dispose();
                    return found.Length > 0;
                }
                catch { return false; }
            });
            return _axelRunning;
        }
    }

    /// <summary>Forget the cached answer (the settings page asks again after a toggle).</summary>
    public static void InvalidateAxelCache()
    {
        lock (Gate) _axelCheckedAt = DateTime.MinValue;
    }
}
