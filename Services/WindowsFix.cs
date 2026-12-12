using System.Diagnostics;

namespace Lagoon.Services;

/// <summary>
/// Quick fixes for Windows glitches: restart Explorer (the taskbar/desktop shell) and the audio
/// service. Explorer restarts without admin rights; the audio service usually needs them, and the
/// refusal is reported honestly instead of pretending it worked.
/// </summary>
public static class WindowsFix
{
    /// <summary>Kill explorer.exe and start it again. Open Explorer windows close — the UI warns first.</summary>
    public static bool RestartExplorer()
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("explorer"))
            {
                try { p.Kill(); p.WaitForExit(3000); } catch { /* already gone */ }
                p.Dispose();
            }
            Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
            return true;
        }
        catch (Exception e) { Log.Write("restart explorer: " + e.Message); return false; }
    }

    /// <summary>
    /// Restart the Windows Audio service (Audiosrv) via sc.exe. Returns null on success, or the
    /// readable reason (usually: needs administrator rights).
    /// </summary>
    public static string? RestartAudio()
    {
        var stop = RunSc("stop", "Audiosrv");
        if (stop != null && !stop.Contains("1062"))   // 1062 = not started, fine, start it below
            return stop;
        return RunSc("start", "Audiosrv");
    }

    private static string? RunSc(string verb, string service)
    {
        try
        {
            var psi = new ProcessStartInfo("sc.exe", $"{verb} {service}")
            {
                UseShellExecute = false, RedirectStandardOutput = true,
                RedirectStandardError = true, CreateNoWindow = true,
            };
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("sc.exe did not start");
            var output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit(15000);
            if (output.Contains("FAILED 5") || output.Contains("Access is denied"))
                return L.T("Windows отказала: перезапуск службы звука требует прав администратора.");
            if (output.Contains("FAILED"))
            {
                var line = output.Split('\n').FirstOrDefault(l => l.Contains("FAILED"))?.Trim();
                return L.F("Служба звука не перезапустилась ({0}).", line ?? "?");
            }
            return null;
        }
        catch (Exception e)
        {
            Log.Write("restart audio: " + e.Message);
            return L.T("Не получилось перезапустить службу звука.");
        }
    }
}
