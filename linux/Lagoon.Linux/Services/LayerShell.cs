namespace Lagoon.Services;

/// <summary>
/// Where the island window can honestly live on this session.
///
/// wlr-layer-shell is the right protocol for a pill on wlroots compositors
/// (Sway, Hyprland, labwc…): anchored to an edge, above everything, with an
/// input region. Avalonia 11.2 has no native Wayland backend, though — its
/// window is an X11/XWayland toplevel, and a layer surface cannot be made
/// out of a toplevel after the fact. Replacing the whole UI stack to get one
/// would lose far more quality than it gains, so Lagoon detects the session,
/// says plainly what it can and cannot do, and uses the best real fallback:
/// X11 (full control: position, topmost, XShape input region, global keys),
/// XWayland on wlroots/KDE (position and topmost usually honoured), and
/// GNOME Wayland (the compositor may place the window itself).
/// </summary>
internal static class LayerShell
{
    public enum Session { X11, WaylandWlroots, WaylandKde, WaylandGnome, WaylandOther, Unknown }

    public static Session Current
    {
        get
        {
            if (!LinuxEnv.IsWayland)
                return LinuxEnv.IsX11 ? Session.X11 : Session.Unknown;
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SWAYSOCK"))
                || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HYPRLAND_INSTANCE_SIGNATURE"))
                || LinuxEnv.Desktop.Contains("sway", StringComparison.OrdinalIgnoreCase)
                || LinuxEnv.Desktop.Contains("Hyprland", StringComparison.OrdinalIgnoreCase)
                || LinuxEnv.Desktop.Contains("labwc", StringComparison.OrdinalIgnoreCase)
                || LinuxEnv.Desktop.Contains("wayfire", StringComparison.OrdinalIgnoreCase)
                || LinuxEnv.Desktop.Contains("river", StringComparison.OrdinalIgnoreCase))
                return Session.WaylandWlroots;
            if (LinuxEnv.IsKde) return Session.WaylandKde;
            if (LinuxEnv.IsGnome) return Session.WaylandGnome;
            return Session.WaylandOther;
        }
    }

    /// <summary>The compositor speaks wlr-layer-shell (even though Avalonia cannot use it yet).</summary>
    public static bool CompositorHasLayerShell => Current == Session.WaylandWlroots;

    /// <summary>Can Lagoon place its window and keep it on top here?</summary>
    public static bool PlacementHonoured => Current is Session.X11 or Session.WaylandWlroots or Session.WaylandKde;

    /// <summary>One honest sentence for Settings → Check (Russian source, localised by the caller).</summary>
    public static string StatusText => Current switch
    {
        Session.X11 => "X11: остров сам ставит себя сверху по центру, держится поверх окон и пропускает клики мимо пилюли (XShape).",
        Session.WaylandWlroots => "Wayland (wlroots): композитор умеет layer-shell, но у Avalonia нет родного Wayland-окна, поэтому остров живёт как XWayland-окно поверх остальных; положение обычно соблюдается.",
        Session.WaylandKde => "Wayland (KDE): остров — XWayland-окно поверх остальных; положение обычно соблюдается, layer-shell Avalonia не умеет.",
        Session.WaylandGnome => "Wayland (GNOME): композитор сам решает, где окну стоять, и layer-shell не поддерживает — остров может оказаться не сверху по центру. Полноценно — сессия X11.",
        Session.WaylandOther => "Wayland: остров — XWayland-окно; положение и «поверх всех» на усмотрение композитора.",
        _ => "Сессия не определена: остров ставит себя как обычное окно.",
    };
}
