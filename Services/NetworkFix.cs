using System.Diagnostics;

namespace Lagoon.Services;

/// <summary>
/// "Fix the internet" in honest steps: flush the DNS cache (no admin needed), then — only after the
/// user confirms and Windows shows its UAC prompt — winsock reset and IP release/renew. Every step
/// reports its real result; nothing runs silently, and the UI warns the connection drops for a minute.
/// </summary>
public static class NetworkFix
{
    public sealed record Step(string Name, bool NeedsAdmin, string Command);

    public static readonly Step[] Steps =
    [
        new("Сброс кэша DNS", false, "ipconfig /flushdns"),
        new("Сброс Winsock", true, "netsh winsock reset"),
        new("Сброс IP-адреса", true, "ipconfig /release & ipconfig /renew"),
    ];

    /// <summary>Did a step's output say it worked? (pure, unit-tested)</summary>
    public static bool Succeeded(string output, int exitCode) =>
        exitCode == 0 && !output.Contains("failed", StringComparison.OrdinalIgnoreCase)
                      && !output.Contains("ошибка", StringComparison.OrdinalIgnoreCase);

    /// <summary>The no-admin step: flush DNS. Returns a readable result line.</summary>
    public static string FlushDns()
    {
        var (output, code) = Run("ipconfig", "/flushdns", admin: false);
        return Succeeded(output, code)
            ? L.T("Кэш DNS сброшен.")
            : L.T("Кэш DNS сбросить не получилось.");
    }

    /// <summary>
    /// The admin steps in one elevated window (one UAC prompt, only after the user's confirmation).
    /// Returns null when the elevated process ran, or the reason it did not (UAC declined, etc.).
    /// </summary>
    public static string? AdminSteps()
    {
        try
        {
            var psi = new ProcessStartInfo("cmd.exe",
                "/c netsh winsock reset & ipconfig /release & ipconfig /renew")
            {
                UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
            };
            using var p = Process.Start(psi);
            if (p == null) return L.T("Не получилось запустить сброс сети.");
            p.WaitForExit(120000);
            return null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return L.T("Сброс сети отменён: Windows не получила разрешение администратора.");
        }
        catch (Exception e)
        {
            Log.Write("network fix: " + e.Message);
            return L.T("Не получилось сбросить сеть.");
        }
    }

    private static (string Output, int Code) Run(string exe, string args, bool admin)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false, RedirectStandardOutput = true,
                RedirectStandardError = true, CreateNoWindow = true,
            };
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("did not start");
            var output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit(30000);
            return (output, p.ExitCode);
        }
        catch (Exception e) { Log.Write("network fix step: " + e.Message); return ("", -1); }
    }
}
