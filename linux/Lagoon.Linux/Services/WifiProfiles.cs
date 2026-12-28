using System.Text.RegularExpressions;

namespace Lagoon.Services;

/// <summary>
/// Saved Wi-Fi networks and their keys, read through NetworkManager (nmcli).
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

    private static async Task<string> NmcliAsync(params string[] args)
    {
        if (!LinuxEnv.Has("nmcli")) return "";
        var r = await LinuxEnv.RunAsync("nmcli", args, 15000);
        return r.Code == 0 ? r.Out : "";
    }

    /// <summary>Saved Wi-Fi connection names from NetworkManager.</summary>
    public static async Task<List<string>> ListAsync()
    {
        var output = await NmcliAsync("-t", "-f", "NAME,TYPE", "connection", "show");
        var names = new List<string>();
        foreach (var line in output.Split('\n'))
        {
            var parts = ControlCenter.SplitNmcli(line.Trim());
            if (parts.Length == 2 && parts[1] == "802-11-wireless" && parts[0].Length > 0 && !names.Contains(parts[0]))
                names.Add(parts[0]);
        }
        return names;
    }

    public static async Task<(string? Key, string Security)> KeyAsync(string ssid)
    {
        // -s shows secrets (polkit may ask); the key is returned to the caller only
        var key = (await NmcliAsync("-s", "-g", "802-11-wireless-security.psk", "connection", "show", ssid)).Trim();
        var mgmt = (await NmcliAsync("-g", "802-11-wireless-security.key-mgmt", "connection", "show", ssid)).Trim();
        string security = mgmt switch
        {
            "" => key.Length > 0 ? "WPA" : "nopass",
            "none" => "WEP",
            "wpa-psk" or "wpa-eap" or "sae" => "WPA",
            _ => "WPA",
        };
        return (key.Length > 0 ? key : null, security);
    }
}
