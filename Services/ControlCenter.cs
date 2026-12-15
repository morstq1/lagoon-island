using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Windows.Devices.Radios;
using Windows.Networking.Connectivity;

namespace Lagoon.Services;

/// <summary>
/// The quick toggles of the control centre: Wi-Fi and Bluetooth radios, "airplane" (all radios),
/// Windows VPN connections and power. Everything runs with the user's rights, no admin needed.
/// </summary>
public static class ControlCenter
{
    // ------------------------------------------------------------------ radios

    private static bool _accessAsked;

    private static async Task<IReadOnlyList<Radio>> RadiosAsync()
    {
        if (!_accessAsked)
        {
            _accessAsked = true;
            try { await Radio.RequestAccessAsync(); } catch { /* no radios to ask about */ }
        }
        try { return await Radio.GetRadiosAsync(); }
        catch { return []; }
    }

    /// <summary>null = this PC has no such radio.</summary>
    public static async Task<bool?> IsOnAsync(RadioKind kind)
    {
        var radios = (await RadiosAsync()).Where(r => r.Kind == kind).ToList();
        return radios.Count == 0 ? null : radios.Any(r => r.State == RadioState.On);
    }

    public static async Task<bool> SetAsync(RadioKind kind, bool on)
    {
        bool ok = false;
        foreach (var r in (await RadiosAsync()).Where(r => r.Kind == kind))
        {
            try { ok |= await r.SetStateAsync(on ? RadioState.On : RadioState.Off) == RadioAccessStatus.Allowed; }
            catch (Exception e) { Log.Write($"radio {kind}: {e.Message}"); }
        }
        return ok;
    }

    /// <summary>"Airplane": every radio off; turning it off brings them back.</summary>
    public static async Task<bool?> AirplaneAsync()
    {
        var radios = (await RadiosAsync()).Where(r => r.Kind is RadioKind.WiFi or RadioKind.Bluetooth or RadioKind.MobileBroadband).ToList();
        return radios.Count == 0 ? null : radios.All(r => r.State != RadioState.On);
    }

    public static async Task SetAirplaneAsync(bool on)
    {
        foreach (var kind in new[] { RadioKind.WiFi, RadioKind.Bluetooth, RadioKind.MobileBroadband })
            await SetAsync(kind, !on);
    }

    // ------------------------------------------------------------------ network

    /// <summary>Name of the network we're online through (Wi-Fi name or "Ethernet"), or null when offline.</summary>
    public static string? NetworkName()
    {
        try
        {
            var p = NetworkInformation.GetInternetConnectionProfile();
            if (p == null || p.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.None) return null;
            return p.IsWlanConnectionProfile ? p.WlanConnectionProfileDetails?.GetConnectedSsid() ?? p.ProfileName : p.ProfileName;
        }
        catch { return null; }
    }

    // ------------------------------------------------------------------ VPN (built-in Windows VPN profiles)

    /// <summary>VPN profiles the user created in Windows settings (rasphone phone book).</summary>
    public static List<string> VpnProfiles()
    {
        var names = new List<string>();
        foreach (var pbk in new[]
                 {
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Network\Connections\Pbk\rasphone.pbk"),
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Network\Connections\Pbk\rasphone.pbk"),
                 })
        {
            try
            {
                if (!File.Exists(pbk)) continue;
                foreach (Match m in Regex.Matches(File.ReadAllText(pbk), @"^\[(.+)\]\s*$", RegexOptions.Multiline))
                    if (!names.Contains(m.Groups[1].Value)) names.Add(m.Groups[1].Value);
            }
            catch { /* an unreadable phonebook */ }
        }
        return names;
    }

    private static string Rasdial(string args)
    {
        try
        {
            // rasdial speaks the OEM code page; the provider is registered here, on first
            // use, instead of on the island's start path
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            var psi = new ProcessStartInfo("rasdial.exe", args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                StandardOutputEncoding = System.Text.Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage),
            };
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(20000);
            return output;
        }
        catch { return ""; }
    }

    /// <summary>The connected VPN profile, if any.</summary>
    public static string? ConnectedVpn()
    {
        var profiles = VpnProfiles();
        if (profiles.Count == 0) return null;
        var output = Rasdial("");
        return profiles.FirstOrDefault(n => output.Contains(n, StringComparison.OrdinalIgnoreCase));
    }

    public static Task<bool> ConnectVpnAsync(string name) => Task.Run(() =>
    {
        Rasdial($"\"{name}\"");
        return ConnectedVpn() == name;
    });

    public static Task DisconnectVpnAsync(string name) => Task.Run(() => Rasdial($"\"{name}\" /disconnect"));

    // VPN apps that don't create a Windows VPN profile (proxy / TUN clients): the tile opens them
    // instead, and the server is picked inside the app — there is no API to switch it from here.
    // Which one (Auto, the user's pick, a pick that vanished) is VpnSelection's pure logic.
    private static List<VpnSelection.App> _vpnApps = [];
    private static DateTime _vpnAppsAt;
    private static readonly object VpnAppsLock = new();

    /// <summary>
    /// Every known VPN client found by its Start-menu / desktop shortcut, in Auto priority order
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
                var roots = new[] { Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                                    Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) };
                var links = roots.Where(Directory.Exists)
                    .SelectMany(r => { try { return Directory.EnumerateFiles(r, "*.lnk", SearchOption.AllDirectories); } catch { return []; } })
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

    public static void OpenVpnApp(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });

    /// <summary>Windows' own VPN page (for adding a profile or for third-party VPN apps).</summary>
    public static void OpenVpnSettings() => Process.Start(new ProcessStartInfo("ms-settings:network-vpn") { UseShellExecute = true });

    // ------------------------------------------------------------------ power

    public static void Sleep() => System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend, false, false);

    public static void Restart() => Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 0") { UseShellExecute = false, CreateNoWindow = true });

    public static void ShutDown() => Process.Start(new ProcessStartInfo("shutdown.exe", "/s /t 0") { UseShellExecute = false, CreateNoWindow = true });

    /// <summary>Battery percent and charging, or null on a desktop PC.</summary>
    public static (int Percent, bool Charging)? Battery()
    {
        var s = System.Windows.Forms.SystemInformation.PowerStatus;
        if (s.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) || s.BatteryLifePercent > 1.0f) return null;
        return ((int)Math.Round(s.BatteryLifePercent * 100), s.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online);
    }
}
