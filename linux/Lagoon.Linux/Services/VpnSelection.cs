namespace Lagoon.Services;

/// <summary>
/// Which VPN the control-centre tile acts on: the pure choice, with no disk or process work in it,
/// so it can be tested. <see cref="ControlCenter"/> feeds it the .desktop entries it found and the
/// NetworkManager profiles it read; the user's pick lives in <see cref="Settings"/>
/// (<see cref="Settings.VpnAppName"/> / <see cref="Settings.VpnAppPath"/> /
/// <see cref="Settings.VpnProfile"/>).
///
/// A VPN app (Sota, Happ…) keeps its servers to itself — there is no API to switch them from
/// outside — so for an app the tile can only open it. A NetworkManager VPN profile is different:
/// nmcli connects it by name, so the profile (the server) is a real choice here.
/// </summary>
public static class VpnSelection
{
    /// <summary>An installed VPN app: the name the tile shows, and the shortcut or file to open.</summary>
    public sealed record App(string Name, string Path);

    /// <summary>
    /// The app the tile will open. <see cref="FellBack"/>: the user picked something that is no
    /// longer there, so this is the Auto answer instead — the UI says so rather than pretending.
    /// </summary>
    public sealed record Pick(App? App, bool FellBack);

    /// <summary>What a click on the tile does.</summary>
    public enum Mode { None, App, Profile }

    // Known VPN clients, in Auto priority order (the first one found wins, as before), each with
    // the spellings its .desktop entry goes by. New names go at the end, so Auto keeps
    // answering what it answered for the apps that were already known.
    private static readonly (string Name, string[] Aliases)[] Known =
    [
        ("Happ", ["Happ"]),
        ("Hiddify", ["Hiddify"]),
        ("v2rayN", ["v2rayN"]),
        ("AmneziaVPN", ["AmneziaVPN", "Amnezia VPN"]),
        ("Amnezia", ["Amnezia"]),
        ("Outline", ["Outline"]),
        ("WireGuard", ["WireGuard"]),
        ("NekoRay", ["NekoRay"]),
        ("Nekobox", ["Nekobox"]),
        ("Throne", ["Throne"]),
        ("Clash Verge", ["Clash Verge"]),
        ("Karing", ["Karing"]),
        ("Streisand", ["Streisand"]),
        ("Proton VPN", ["Proton VPN"]),
        ("Windscribe", ["Windscribe"]),
        ("Mullvad VPN", ["Mullvad VPN"]),
        ("Cloudflare WARP", ["Cloudflare WARP"]),
        ("Sota VPN", ["Sota VPN", "SotaVPN"]),
        ("Sota", ["Sota"]),
        ("IVPN", ["IVPN"]),
        ("AirVPN", ["AirVPN", "Eddie"]),
        ("RiseupVPN", ["RiseupVPN", "Riseup VPN"]),
        ("OpenVPN Connect", ["OpenVPN Connect"]),
        ("Psiphon", ["Psiphon"]),
    ];

    /// <summary>The file name of a path, without its folder or extension ("…\Sota VPN.lnk" → "Sota VPN").</summary>
    public static string NameForPath(string path)
    {
        var name = path[(path.LastIndexOfAny(['\\', '/']) + 1)..];
        var dot = name.LastIndexOf('.');
        return dot > 0 ? name[..dot] : name;
    }

    private static bool Matches(string shortcutName, string alias)
    {
        if (shortcutName.Contains("uninstall", StringComparison.OrdinalIgnoreCase)) return false;
        // the name itself, or one component of a reverse-DNS .desktop id
        // ("org.amnezia.AmneziaVPN", "io.github.MullvadVPN" style)
        foreach (var part in shortcutName.Split(['.', '_', '-'], StringSplitOptions.RemoveEmptyEntries))
            if (part.StartsWith(alias.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)
                && (part.Length == alias.Replace(" ", "").Length
                    || !char.IsLetterOrDigit(part[alias.Replace(" ", "").Length])))
                return true;
        return shortcutName.StartsWith(alias, StringComparison.OrdinalIgnoreCase)
            // a word boundary after the name: "Sota VPN" and "Happ (1)" match, "Sotavento" does not
            && (shortcutName.Length == alias.Length || !char.IsLetterOrDigit(shortcutName[alias.Length]));
    }

    /// <summary>
    /// The known VPN apps among these shortcut paths, one per app, in Auto priority order.
    /// Two spellings of one app ("Sota VPN" / "Sota") never list the same shortcut twice.
    /// </summary>
    public static List<App> MatchInstalled(IEnumerable<string> shortcutPaths)
    {
        var links = shortcutPaths.ToList();
        var found = new List<App>();
        foreach (var (name, aliases) in Known)
        {
            var hit = links.FirstOrDefault(l => aliases.Any(a => Matches(NameForPath(l), a))
                                                && found.All(f => !f.Path.Equals(l, StringComparison.OrdinalIgnoreCase)));
            if (hit != null) found.Add(new App(name, hit));
        }
        return found;
    }

    /// <summary>
    /// The user's pick over Auto: a chosen file of their own (<paramref name="chosenPath"/>, when
    /// it still exists) or a chosen known app by name beats the first found; a pick that has
    /// disappeared falls back to Auto and says so in <see cref="Pick.FellBack"/>.
    /// </summary>
    public static Pick Choose(IReadOnlyList<App> installed, string? chosenName, string? chosenPath, bool chosenFileExists)
    {
        var auto = installed.Count > 0 ? installed[0] : null;
        if (!string.IsNullOrWhiteSpace(chosenPath))
        {
            if (chosenFileExists)
            {
                var name = string.IsNullOrWhiteSpace(chosenName) ? NameForPath(chosenPath) : chosenName;
                return new Pick(new App(name, chosenPath), FellBack: false);
            }
            return new Pick(auto, FellBack: true);
        }
        if (!string.IsNullOrWhiteSpace(chosenName))
        {
            var hit = installed.FirstOrDefault(a => a.Name.Equals(chosenName, StringComparison.OrdinalIgnoreCase));
            return hit != null ? new Pick(hit, FellBack: false) : new Pick(auto, FellBack: true);
        }
        return new Pick(auto, FellBack: false);
    }

    /// <summary>The Windows profile (server) to connect: the chosen one, else the first; a vanished choice falls back.</summary>
    public static (string? Name, bool FellBack) ChooseProfile(IReadOnlyList<string> profiles, string? chosen)
    {
        if (profiles.Count == 0) return (null, !string.IsNullOrWhiteSpace(chosen));
        if (string.IsNullOrWhiteSpace(chosen)) return (profiles[0], false);
        var hit = profiles.FirstOrDefault(p => p.Equals(chosen, StringComparison.OrdinalIgnoreCase));
        return hit != null ? (hit, false) : (profiles[0], true);
    }

    /// <summary>
    /// A hand-picked app that is still there is what the tile opens, Windows profiles or not —
    /// the user said so explicitly. Auto (or a pick that fell back) keeps the old order:
    /// a Windows profile first, then the first app found, then nothing to open.
    /// </summary>
    public static Mode EffectiveMode(bool manual, bool fellBack, int profileCount, bool hasApp) =>
        manual && !fellBack ? Mode.App
        : profileCount > 0 ? Mode.Profile
        : hasApp ? Mode.App
        : Mode.None;
}
