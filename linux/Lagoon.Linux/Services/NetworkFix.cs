namespace Lagoon.Services;

/// <summary>
/// "Fix the internet" in honest steps: flush the DNS cache (no admin), then —
/// only after the user confirms and pkexec asks for the password — restart
/// NetworkManager and re-acquire the address. Every step reports its real
/// result; nothing runs silently, and the UI warns the connection drops.
/// </summary>
public static class NetworkFix
{
    public sealed record Step(string Name, bool NeedsAdmin, string Command);

    public static readonly Step[] Steps =
    [
        new("Сброс кэша DNS", false, "resolvectl flush-caches"),
        new("Перезапуск NetworkManager", true, "systemctl restart NetworkManager"),
        new("Сброс IP-адреса", true, "nmcli networking off && nmcli networking on"),
    ];

    /// <summary>Did a step's output say it worked? (pure, unit-tested)</summary>
    public static bool Succeeded(string output, int exitCode) =>
        exitCode == 0 && !output.Contains("failed", StringComparison.OrdinalIgnoreCase)
                      && !output.Contains("ошибка", StringComparison.OrdinalIgnoreCase);

    /// <summary>The no-admin step: flush DNS. Returns a readable result line.</summary>
    public static string FlushDns()
    {
        if (LinuxEnv.Has("resolvectl"))
        {
            var r = LinuxEnv.Run("resolvectl", ["flush-caches"], 15000);
            if (Succeeded(r.Out + r.Err, r.Code)) return L.T("Кэш DNS сброшен.");
        }
        if (LinuxEnv.Has("systemd-resolve"))
        {
            var r = LinuxEnv.Run("systemd-resolve", ["--flush-caches"], 15000);
            if (Succeeded(r.Out + r.Err, r.Code)) return L.T("Кэш DNS сброшен.");
        }
        if (LinuxEnv.Has("nscd"))
        {
            var r = LinuxEnv.Run("nscd", ["-i", "hosts"], 15000);
            if (Succeeded(r.Out + r.Err, r.Code)) return L.T("Кэш DNS сброшен.");
        }
        return L.T("Кэш DNS сбросить не получилось.");
    }

    /// <summary>
    /// The admin steps in one pkexec prompt (only after the user's
    /// confirmation). Null when it ran, or the reason it did not.
    /// </summary>
    public static string? AdminSteps()
    {
        if (!LinuxEnv.Has("pkexec"))
            return L.T("Не получилось запустить сброс сети.") + " (pkexec)";
        try
        {
            var p = LinuxEnv.StartElevated(
                ["sh", "-c", "systemctl restart NetworkManager; sleep 2; nmcli networking off; sleep 1; nmcli networking on"]);
            if (p == null) return L.T("Не получилось запустить сброс сети.");
            if (!p.WaitForExit(120000)) return L.T("Сброс сети отменён: не получено разрешение администратора.");
            return p.ExitCode == 0 ? null
                : L.T("Сброс сети отменён: не получено разрешение администратора.");
        }
        catch (Exception e)
        {
            Log.Write("network fix: " + e.Message);
            return L.T("Не получилось сбросить сеть.");
        }
    }
}
