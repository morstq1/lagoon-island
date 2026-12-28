using System.IO;

namespace Lagoon.Services;

/// <summary>A radio the control centre can switch (Windows.Devices.Radios.RadioKind on Windows).</summary>
public enum RadioKind { WiFi, Bluetooth, MobileBroadband, Other }

/// <summary>
/// The quick toggles of the control centre: Wi-Fi and Bluetooth radios,
/// "airplane" (all radios, via rfkill), NetworkManager VPN connections and
/// power. Everything runs with the user's rights through nmcli /
/// bluetoothctl / rfkill / systemctl; a missing tool answers null/false
/// honestly instead of pretending.
/// </summary>
public static class ControlCenter
{
    // ------------------------------------------------------------------ radios

    /// <summary>null = this PC has no such radio (or no tool to ask).</summary>
    public static async Task<bool?> IsOnAsync(RadioKind kind) => await Task.Run(() => IsOn(kind));

    private static bool? IsOn(RadioKind kind) => kind switch
    {
        RadioKind.WiFi => WifiOn(),
        RadioKind.Bluetooth => BluetoothOn(),
        RadioKind.MobileBroadband => RfkillOn("wwan"),
        _ => null,
    };

    private static bool? WifiOn()
    {
        if (LinuxEnv.Has("nmcli"))
        {
            var r = LinuxEnv.Run("nmcli", ["radio", "wifi"], 4000);
            if (r.Ok) return r.Out.Trim().Equals("enabled", StringComparison.OrdinalIgnoreCase);
        }
        return RfkillOn("wlan");
    }

    private static bool? BluetoothOn()
    {
        if (LinuxEnv.Has("bluetoothctl"))
        {
            var r = LinuxEnv.Run("bluetoothctl", ["show"], 4000);
            if (r.Ok && r.Out.Contains("Powered:", StringComparison.Ordinal))
                return r.Out.Contains("Powered: yes", StringComparison.Ordinal);
            if (r.Err.Contains("No default controller", StringComparison.OrdinalIgnoreCase)) return null;
        }
        return RfkillOn("bluetooth");
    }

    /// <summary>rfkill state for a radio type; null when there is no such device.</summary>
    internal static bool? RfkillOn(string type) => ParseRfkill(
        LinuxEnv.Has("rfkill") ? LinuxEnv.Run("rfkill", ["list", type], 4000).Out : "", type);

    /// <summary>Parse `rfkill list` output (pure, unit-tested). Null = no device of that type.</summary>
    internal static bool? ParseRfkill(string text, string type)
    {
        bool found = false, anyOn = false;
        bool? soft = null, hard = null;
        void Flush()
        {
            if (soft == false && hard == false) anyOn = true;
            soft = hard = null;
        }
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            // device header "0: phy0: Wireless LAN" (rfkill list <type> already filtered by type)
            if (System.Text.RegularExpressions.Regex.IsMatch(line, @"^\d+:\s"))
            {
                Flush();
                found = true;
            }
            else if (line.StartsWith("Soft blocked:", StringComparison.OrdinalIgnoreCase))
                soft = line.Contains("yes", StringComparison.OrdinalIgnoreCase);
            else if (line.StartsWith("Hard blocked:", StringComparison.OrdinalIgnoreCase))
                hard = line.Contains("yes", StringComparison.OrdinalIgnoreCase);
        }
        Flush();
        return found ? anyOn : null;
    }

    public static async Task<bool> SetAsync(RadioKind kind, bool on) => await Task.Run(() => Set(kind, on));

    private static bool Set(RadioKind kind, bool on)
    {
        bool ok = false;
        switch (kind)
        {
            case RadioKind.WiFi when LinuxEnv.Has("nmcli"):
                ok = LinuxEnv.Run("nmcli", ["radio", "wifi", on ? "on" : "off"], 8000).Ok;
                break;
            case RadioKind.Bluetooth when LinuxEnv.Has("bluetoothctl"):
                ok = LinuxEnv.Run("bluetoothctl", ["power", on ? "on" : "off"], 8000).Ok;
                break;
        }
        if (!ok && LinuxEnv.Has("rfkill"))
        {
            var type = kind switch { RadioKind.WiFi => "wlan", RadioKind.Bluetooth => "bluetooth", RadioKind.MobileBroadband => "wwan", _ => "" };
            if (type.Length > 0)
                ok = LinuxEnv.Run("rfkill", [on ? "unblock" : "block", type], 8000).Ok;
        }
        if (!ok) Log.Write($"radio {kind}: could not switch {(on ? "on" : "off")}");
        return ok;
    }

    /// <summary>"Airplane": every radio off (rfkill block all); turning it off brings them back.</summary>
    public static async Task<bool?> AirplaneAsync() => await Task.Run(() =>
    {
        var states = new[] { RadioKind.WiFi, RadioKind.Bluetooth, RadioKind.MobileBroadband }
            .Select(IsOn).Where(s => s.HasValue).ToList();
        return states.Count == 0 ? (bool?)null : states.All(s => s == false);
    });

    public static async Task SetAirplaneAsync(bool on)
    {
        if (LinuxEnv.Has("rfkill"))
        {
            await LinuxEnv.RunAsync("rfkill", [on ? "block" : "unblock", "all"], 8000);
            return;
        }
        foreach (var kind in new[] { RadioKind.WiFi, RadioKind.Bluetooth, RadioKind.MobileBroadband })
            await SetAsync(kind, !on);
    }

    // ------------------------------------------------------------------ network

    /// <summary>Name of the network we're online through (Wi-Fi name or "Ethernet"), or null when offline.</summary>
    public static string? NetworkName()
    {
        if (!LinuxEnv.Has("nmcli")) return null;
        var r = LinuxEnv.Run("nmcli", ["-t", "-f", "TYPE,STATE,CONNECTION", "device"], 4000);
        if (!r.Ok) return null;
        string? ethernet = null;
        foreach (var line in r.Out.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var f = SplitNmcli(line);
            if (f.Length < 3 || f[1] != "connected") continue;
            if (f[0] == "wifi") return f[2];
            if (f[0] == "ethernet") ethernet ??= f[2].Length > 0 ? f[2] : "Ethernet";
        }
        return ethernet;
    }

    /// <summary>nmcli -t escapes ':' and '\' with a backslash (pure, unit-tested).</summary>
    internal static string[] SplitNmcli(string line)
    {
        var fields = new List<string>();
        var cur = new System.Text.StringBuilder();
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '\\' && i + 1 < line.Length) { cur.Append(line[++i]); continue; }
            if (line[i] == ':') { fields.Add(cur.ToString()); cur.Clear(); continue; }
            cur.Append(line[i]);
        }
        fields.Add(cur.ToString());
        return fields.ToArray();
    }

    // ------------------------------------------------------------------ VPN (NetworkManager profiles)

    /// <summary>VPN / WireGuard profiles NetworkManager knows (nmcli connection).</summary>
    public static List<string> VpnProfiles() => NmConnections()
        .Where(c => c.Type is "vpn" or "wireguard").Select(c => c.Name).ToList();

    private sealed record NmConnection(string Name, string Type, bool Active);

    private static List<NmConnection> NmConnections()
    {
        var list = new List<NmConnection>();
        if (!LinuxEnv.Has("nmcli")) return list;
        var r = LinuxEnv.Run("nmcli", ["-t", "-f", "NAME,TYPE,ACTIVE", "connection", "show"], 6000);
        if (!r.Ok) return list;
        foreach (var line in r.Out.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var f = SplitNmcli(line);
            if (f.Length >= 3) list.Add(new NmConnection(f[0], f[1], f[2] == "yes"));
        }
        return list;
    }

    /// <summary>The connected VPN profile, if any.</summary>
    public static string? ConnectedVpn() =>
        NmConnections().FirstOrDefault(c => c.Active && c.Type is "vpn" or "wireguard")?.Name;

    public static async Task<bool> ConnectVpnAsync(string name)
    {
        var r = await LinuxEnv.RunAsync("nmcli", ["connection", "up", "id", name], 60000);
        if (!r.Ok) Log.Write("vpn connect: " + r.Err.Trim());
        return ConnectedVpn() == name;
    }

    public static async Task DisconnectVpnAsync(string name)
    {
        var r = await LinuxEnv.RunAsync("nmcli", ["connection", "down", "id", name], 30000);
        if (!r.Ok) Log.Write("vpn disconnect: " + r.Err.Trim());
    }

    // VPN apps that don't create a NetworkManager profile (proxy / TUN clients): the tile opens them
    // instead, and the server is picked inside the app — there is no API to switch it from here.
    private static List<VpnSelection.App> _vpnApps = [];
    private static DateTime _vpnAppsAt;
    private static readonly object VpnAppsLock = new();

    /// <summary>
    /// Every known VPN client found by its .desktop entry, in Auto priority order
    /// (re-checked every minute; <paramref name="force"/> re-checks now, for the settings list).
    /// </summary>
    public static List<VpnSelection.App> InstalledVpnApps(bool force = false)
    {
        lock (VpnAppsLock)
        {
            if (!force && DateTime.UtcNow - _vpnAppsAt < TimeSpan.FromMinutes(1)) return _vpnApps;
            _vpnAppsAt = DateTime.UtcNow;
            try
            {
                var links = AppIndex.DesktopDirs().Where(Directory.Exists)
                    .SelectMany(r => { try { return Directory.EnumerateFiles(r, "*.desktop", SearchOption.AllDirectories); } catch { return []; } })
                    .ToList();
                _vpnApps = VpnSelection.MatchInstalled(links);
            }
            catch (Exception ex) { Log.Write("vpn: find apps: " + ex.GetType().Name + ": " + ex.Message); }
            return _vpnApps;
        }
    }

    /// <summary>The Auto VPN app: the first known client found, if any.</summary>
    public static (string Name, string Path)? VpnApp() =>
        InstalledVpnApps() is [var first, ..] ? (first.Name, first.Path) : null;

    /// <summary>The app the tile opens for this pick (Settings.VpnAppName / VpnAppPath), Auto when it is gone.</summary>
    public static VpnSelection.Pick ChosenVpnApp(string? chosenName, string? chosenPath, bool force = false) =>
        VpnSelection.Choose(InstalledVpnApps(force), chosenName, chosenPath,
                            !string.IsNullOrWhiteSpace(chosenPath) && File.Exists(chosenPath));

    public static void OpenVpnApp(string path) => AppIndex.Launch(path);

    /// <summary>The desktop's own network/VPN settings (for adding a profile).</summary>
    public static void OpenVpnSettings()
    {
        if (LinuxEnv.StartDetached("nm-connection-editor", []) != null) return;
        if (LinuxEnv.StartDetached("gnome-control-center", ["network"]) != null) return;
        if (LinuxEnv.StartDetached("systemsettings", ["kcm_networkmanagement"]) != null) return;
        Log.Write("vpn settings: no nm-connection-editor / control centre found");
    }

    // ------------------------------------------------------------------ power

    public static void Sleep() => Power("suspend");
    public static void Restart() => Power("reboot");
    public static void ShutDown() => Power("poweroff");

    private static void Power(string verb)
    {
        if (LinuxEnv.Run("systemctl", [verb], 8000).Ok) return;
        LinuxEnv.Run("loginctl", [verb], 8000);
    }

    /// <summary>Battery percent and charging, or null on a desktop PC (/sys/class/power_supply).</summary>
    public static (int Percent, bool Charging)? Battery()
    {
        try
        {
            foreach (var dir in Directory.EnumerateDirectories("/sys/class/power_supply"))
            {
                if (ReadTrim(Path.Combine(dir, "type")) != "Battery") continue;
                if (!int.TryParse(ReadTrim(Path.Combine(dir, "capacity")), out int percent)) continue;
                var status = ReadTrim(Path.Combine(dir, "status"));
                return (Math.Clamp(percent, 0, 100), status is "Charging" or "Full");
            }
        }
        catch { /* no power_supply here */ }
        return null;
    }

    private static string ReadTrim(string path)
    {
        try { return File.ReadAllText(path).Trim(); } catch { return ""; }
    }
}
