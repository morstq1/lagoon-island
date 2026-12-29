using System.IO;

namespace Lagoon.Services;

/// <summary>
/// "Clean desktop": the desktop icons are hidden so only the wallpaper, the
/// island and the dock remain. GNOME: gsettings show-desktop-icons (and the
/// Desktop Icons NG extension's show-home); KDE: the folder-view containment
/// is left alone (no safe switch) — icons there honestly stay; XFCE:
/// xfconf desktop-icons style. The panel/taskbar stays as the user has it,
/// exactly as on Windows. Nothing is deleted; switching off restores.
/// </summary>
public static class CleanDesktop
{
    /// <summary>Panel auto-hide where the desktop exposes it (GNOME dash-to-dock); false elsewhere.</summary>
    public static bool TaskbarAutoHide
    {
        get
        {
            if (!LinuxEnv.Has("gsettings")) return false;
            var r = LinuxEnv.Run("gsettings",
                ["get", "org.gnome.shell.extensions.dash-to-dock", "dock-fixed"], 3000);
            return r.Ok && r.Out.Trim().Equals("false", StringComparison.OrdinalIgnoreCase);
        }
        set
        {
            if (!LinuxEnv.Has("gsettings")) return;
            LinuxEnv.Run("gsettings",
                ["set", "org.gnome.shell.extensions.dash-to-dock", "dock-fixed", value ? "false" : "true"], 3000);
            LinuxEnv.Run("gsettings",
                ["set", "org.gnome.shell.extensions.dash-to-dock", "autohide", value ? "true" : "false"], 3000);
        }
    }

    public static bool IconsVisible
    {
        get
        {
            if (LinuxEnv.Has("gsettings"))
            {
                var r = LinuxEnv.Run("gsettings", ["get", "org.gnome.desktop.background", "show-desktop-icons"], 3000);
                if (r.Ok) return !r.Out.Trim().Equals("false", StringComparison.OrdinalIgnoreCase);
            }
            if (LinuxEnv.Has("xfconf-query"))
            {
                var r = LinuxEnv.Run("xfconf-query",
                    ["-c", "xfce4-desktop", "-p", "/desktop-icons/style"], 3000);
                if (r.Ok && int.TryParse(r.Out.Trim(), out int style)) return style != 0;
            }
            return true;   // KDE and others: no switch we can read, assume shown
        }
        set
        {
            if (LinuxEnv.Has("gsettings"))
            {
                LinuxEnv.Run("gsettings", ["set", "org.gnome.desktop.background",
                    "show-desktop-icons", value ? "true" : "false"], 3000);
                // Desktop Icons NG (Ubuntu) draws them instead on many installs
                LinuxEnv.Run("gsettings", ["set", "org.gnome.shell.extensions.ding",
                    "show-home", value ? "true" : "false"], 3000);
            }
            if (LinuxEnv.Has("xfconf-query"))
                LinuxEnv.Run("xfconf-query",
                    ["-c", "xfce4-desktop", "-p", "/desktop-icons/style", "-s", value ? "2" : "0"], 3000);
            if (LinuxEnv.IsKde)
                Log.Write("clean desktop: KDE folder-view icons have no safe on/off switch; left as they are");
        }
    }

    /// <summary>
    /// Turn the mode on or off. When switching off, the icons go back to how the user had them
    /// (<paramref name="iconsWereVisible"/>), not to some default. The panel stays untouched.
    /// </summary>
    public static void Apply(bool on, bool taskbarWasAutoHide, bool iconsWereVisible)
    {
        // gsettings writes in the background: never hold the UI thread
        Task.Run(() =>
        {
            try { IconsVisible = !on && iconsWereVisible; }
            catch (Exception e) { Log.Write("clean desktop: " + e.Message); }
        });
    }
}
