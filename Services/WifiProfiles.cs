using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Lagoon.Services;

/// <summary>
/// Saved Wi-Fi networks and their keys, read through Windows' own netsh.
/// Passwords are shown only on an explicit click, never logged, never saved.
/// </summary>
public static partial class WifiProfiles
{
    public static List<string> ParseProfileList(string netshOutput)
    {
        var names = new List<string>();
        foreach (string line in netshOutput.Split('\n'))
        {
            // "    All User Profile     : HomeNet" / "    Все профили пользователей : HomeNet"
            int colon = line.IndexOf(':');
            if (colon < 0) continue;
            string left = line[..colon];
            if (!left.Contains("Profile", StringComparison.OrdinalIgnoreCase) &&
                !left.Contains("профил", StringComparison.OrdinalIgnoreCase)) continue;
            string name = line[(colon + 1)..].Trim();
            if (name.Length > 0 && !names.Contains(name)) names.Add(name);
        }
        return names;
    }

    /// <summary>The saved key from `netsh wlan show profile name=X key=clear`, or null (open network / refused).</summary>
    public static string? ParseKey(string netshOutput)
    {
        foreach (string line in netshOutput.Split('\n'))
        {
            int colon = line.IndexOf(':');
            if (colon < 0) continue;
            string left = line[..colon];
            if (left.Contains("Key Content", StringComparison.OrdinalIgnoreCase) ||
                left.Contains("Содержимое ключа", StringComparison.OrdinalIgnoreCase))
            {
                string key = line[(colon + 1)..].Trim();
                return key.Length > 0 ? key : null;
            }
        }
        return null;
    }

    public static string? ParseSecurity(string netshOutput)
    {
        foreach (string line in netshOutput.Split('\n'))
        {
            int colon = line.IndexOf(':');
            if (colon < 0) continue;
            string left = line[..colon];
            if (left.Contains("Authentication", StringComparison.OrdinalIgnoreCase) ||
                left.Contains("Проверка подлинности", StringComparison.OrdinalIgnoreCase))
            {
                string v = line[(colon + 1)..].Trim();
                if (v.Contains("WEP", StringComparison.OrdinalIgnoreCase)) return "WEP";
                if (v.Contains("Open", StringComparison.OrdinalIgnoreCase) ||
                    v.Contains("Открытая", StringComparison.OrdinalIgnoreCase)) return "nopass";
                return "WPA";
            }
        }
        return null;
    }

    private static async Task<string> NetshAsync(string args)
    {
        var psi = new ProcessStartInfo("netsh", args)
        {
            RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
        };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("netsh");
        string output = await p.StandardOutput.ReadToEndAsync();
        await p.WaitForExitAsync();
        return output;
    }

    public static async Task<List<string>> ListAsync() =>
        ParseProfileList(await NetshAsync("wlan show profiles"));

    public static async Task<(string? Key, string Security)> KeyAsync(string ssid)
    {
        string output = await NetshAsync($"wlan show profile name=\"{ssid.Replace("\"", "")}\" key=clear");
        return (ParseKey(output), ParseSecurity(output) ?? "WPA");
    }
}
