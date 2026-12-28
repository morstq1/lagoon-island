namespace Lagoon.Services;

/// <summary>A rectangle in screen pixels.</summary>
public readonly record struct PxRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public bool Contains(double x, double y) => x >= Left && x < Right && y >= Top && y < Bottom;
}

/// <summary>
/// When the widgets stop drawing and polling: a full-screen game or video, the screen off or locked, the user's
/// "pause" in the tray — all of them at once; a widget hidden behind windows — that one alone. A paused widget keeps
/// its last picture; it only stops animating, so it is back at once when uncovered.
/// </summary>
public static class WidgetPause
{
    public static bool All(bool fullscreen, bool displayOff, bool locked, bool userPaused) => fullscreen || displayOff || locked || userPaused;

    /// <summary>
    /// Is the widget hidden by these windows (front to back, already without ours and the desktop)? Checked on a
    /// 5×5 grid of points: every one must be under some window. Windows that overlap only partly don't count.
    /// </summary>
    public static bool Covered(PxRect widget, IReadOnlyList<PxRect> windows)
    {
        if (widget.Width <= 0 || widget.Height <= 0 || windows.Count == 0) return false;
        for (int i = 0; i < 5; i++)
            for (int j = 0; j < 5; j++)
            {
                double x = widget.Left + (i + 0.5) * widget.Width / 5, y = widget.Top + (j + 0.5) * widget.Height / 5;
                bool under = false;
                foreach (var w in windows) if (w.Contains(x, y)) { under = true; break; }
                if (!under) return false;
            }
        return true;
    }

    // ------------------------------------------------------------------ the windows on screen

    /// <summary>
    /// The visible windows of other programs, as drawn (X11 _NET_CLIENT_LIST_STACKING,
    /// without ours, the desktop and panels). On Wayland other windows are not visible
    /// to a client, so the list is honestly empty and widgets never count as covered.
    /// </summary>
    public static List<PxRect> OtherWindows()
    {
        var list = new List<PxRect>();
        int ours = Environment.ProcessId;
        foreach (var h in X11Native.ClientList())
        {
            if (!X11Native.IsMapped(h) || Native.IsIconic(h)) continue;
            if (X11Native.WindowPid(h) == ours) continue;
            var types = X11Native.WindowType(h);
            if (types.Any(t => t.Contains("DESKTOP") || t.Contains("DOCK") || t.Contains("SPLASH"))) continue;
            if (!Native.GetWindowRect(h, out var r)) continue;
            var rect = new PxRect(r.Left, r.Top, r.Right, r.Bottom);
            if (rect.Width > 40 && rect.Height > 40) list.Add(rect);
        }
        return list;
    }

    public static PxRect RectOf(IntPtr hwnd) =>
        Native.GetWindowRect(hwnd, out var r) ? new PxRect(r.Left, r.Top, r.Right, r.Bottom) : default;

    // ------------------------------------------------------------------ the screen on or off

    /// <summary>Kept for API compatibility (the Windows display-state GUID).</summary>
    public static readonly Guid DisplayState = new("6FE69556-704A-47A0-8F24-C28D936FDA47");
    public const int WM_POWERBROADCAST = 0x0218, PBT_POWERSETTINGCHANGE = 0x8013;

    /// <summary>No power messages on Linux: poll <see cref="IsDisplayOff"/> instead.</summary>
    public static void WatchDisplay(IntPtr hwnd) { }

    /// <summary>There is no WM_POWERBROADCAST here; always null (see <see cref="IsDisplayOff"/>).</summary>
    public static bool? DisplayOff(IntPtr lParam) => null;

    /// <summary>Is the screen off (DPMS via xset; loginctl session idle as a fallback)?</summary>
    public static bool IsDisplayOff()
    {
        if (LinuxEnv.Has("xset"))
        {
            var r = LinuxEnv.Run("xset", ["q"], 3000);
            if (r.Ok && r.Out.Contains("Monitor is Off", StringComparison.OrdinalIgnoreCase)) return true;
            if (r.Ok && r.Out.Contains("Monitor is On", StringComparison.OrdinalIgnoreCase)) return false;
        }
        return false;
    }
}
