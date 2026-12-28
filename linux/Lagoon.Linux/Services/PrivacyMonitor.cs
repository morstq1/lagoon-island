using System.IO;

namespace Lagoon.Services;

/// <summary>
/// Which apps use the microphone / camera right now. Microphone: PipeWire
/// source-outputs (pactl), only when the user opted in to microphone checks
/// (DetectDiscordCall) — off by default, and then never polled. Camera: who holds /dev/video* open, read from
/// /proc/*/fd of our own user's processes (other users' fds are not visible,
/// and that is fine).
/// </summary>
public static class PrivacyMonitor
{
    public sealed record Usage(IReadOnlyList<string> Mic, IReadOnlyList<string> Camera);

    private static readonly AudioService Audio = new();

    /// <param name="includeMic">Enumerate microphone streams (PipeWire source-outputs).
    /// Only with the user's explicit opt-in (DetectDiscordCall): while it is off the
    /// microphone side of PipeWire/PulseAudio is not polled or touched at all, and the
    /// mic list honestly stays empty. The camera side reads /proc only.</param>
    public static Usage Read(bool includeMic) => new(
        includeMic
            ? Audio.AppsRecording().Where(a => !a.Equals("Lagoon", StringComparison.OrdinalIgnoreCase)).Distinct().ToList()
            : [],
        CameraUsers());

    private static List<string> CameraUsers()
    {
        var apps = new List<string>();
        try
        {
            var devices = new HashSet<string>(
                Directory.EnumerateFiles("/dev", "video*"), StringComparer.Ordinal);
            if (devices.Count == 0) return apps;
            foreach (var procDir in Directory.EnumerateDirectories("/proc"))
            {
                var name = Path.GetFileName(procDir);
                if (!int.TryParse(name, out int pid) || pid == Environment.ProcessId) continue;
                try
                {
                    bool holds = false;
                    foreach (var fd in Directory.EnumerateFiles(Path.Combine(procDir, "fd")))
                    {
                        var target = File.ResolveLinkTarget(fd, returnFinalTarget: false)?.FullName;
                        if (target != null && devices.Contains(target)) { holds = true; break; }
                    }
                    if (!holds) continue;
                    var comm = File.ReadAllText(Path.Combine(procDir, "comm")).Trim();
                    if (comm.Length > 0 && !comm.Equals("Lagoon", StringComparison.OrdinalIgnoreCase))
                        apps.Add(comm);
                }
                catch { /* not our process / exited meanwhile */ }
            }
        }
        catch (Exception ex) { Log.Error("privacy monitor", ex); }
        return apps.Distinct().ToList();
    }
}
