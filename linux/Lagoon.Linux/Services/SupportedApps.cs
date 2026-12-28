using System.IO;

namespace Lagoon.Services;

/// <summary>
/// Companion programs Lagoon knows how to live next to (Settings → Supported
/// programs). There is no protocol between Lagoon and any of them and Lagoon
/// never reads their text: the only integration is politeness — while Axel
/// Keys is running, Lagoon's own auto-layout stands down so the two never
/// fight over the same word. Detection is a process-name look in /proc,
/// cached for a few seconds.
/// </summary>
public static class SupportedApps
{
    public sealed record Companion(string Id, string Name, string Url, string[] ProcessNames, string About);

    public static readonly Companion AxelKeys = new(
        "axel-keys", "Axel Keys",
        "https://github.com/ARTEMKOPIK/axel-keys/releases",
        ["AxelKeys", "axel-keys", "Axel Keys"],
        "Умный ввод для Linux: исправляет раскладку и опечатки. Пока Axel Keys запущен, остров ставит свою автораскладку на паузу, чтобы они не спорили за одно слово.");

    public static readonly Companion[] All = [AxelKeys];

    private static long _axelCheckedAt;
    private static bool _axelRunning;

    /// <summary>Is a process with one of these names running? (comm / exe file name, case-insensitive.)</summary>
    internal static bool NameMatches(string processName, IEnumerable<string> wanted) =>
        wanted.Any(w => string.Equals(processName.Trim(), w, StringComparison.OrdinalIgnoreCase));

    public static bool IsRunning(Companion app)
    {
        if (app.Id == AxelKeys.Id && Environment.TickCount64 - _axelCheckedAt < 4000)
            return _axelRunning;
        bool running = ScanProcesses(app.ProcessNames);
        if (app.Id == AxelKeys.Id)
        {
            _axelRunning = running;
            _axelCheckedAt = Environment.TickCount64;
        }
        return running;
    }

    public static bool AxelRunning => IsRunning(AxelKeys);

    private static bool ScanProcesses(string[] names)
    {
        try
        {
            foreach (var dir in Directory.EnumerateDirectories("/proc"))
            {
                var leaf = Path.GetFileName(dir);
                if (!int.TryParse(leaf, out int pid) || pid == Environment.ProcessId) continue;
                string comm;
                try { comm = File.ReadAllText(Path.Combine(dir, "comm")).Trim(); }
                catch { continue; }
                if (NameMatches(comm, names)) return true;
                // comm is truncated to 15 chars by the kernel; the exe name is whole
                try
                {
                    var exe = File.ResolveLinkTarget(Path.Combine(dir, "exe"), returnFinalTarget: true)?.Name;
                    if (exe != null && NameMatches(exe, names)) return true;
                }
                catch { /* another user's process */ }
            }
        }
        catch { /* no /proc to read: honestly unknown, treated as not running */ }
        return false;
    }
}
