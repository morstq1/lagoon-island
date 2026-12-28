namespace Lagoon.Services;

/// <summary>
/// Quick fixes for desktop glitches: restart the shell (panel/desktop) and
/// the audio server. Honest per desktop: KDE/XFCE shells restart cleanly;
/// GNOME Shell cannot restart on Wayland without logging out, so it says so.
/// </summary>
public static class WindowsFix
{
    /// <summary>Restart the desktop shell. False when this desktop has no safe way.</summary>
    public static bool RestartExplorer()
    {
        try
        {
            if (LinuxEnv.IsKde)
            {
                LinuxEnv.Run(LinuxEnv.Has("kquitapp6") ? "kquitapp6" : "kquitapp5", ["plasmashell"], 10000);
                return LinuxEnv.StartDetached(LinuxEnv.Has("kstart") ? "kstart" : "plasmashell",
                    LinuxEnv.Has("kstart") ? ["plasmashell"] : []) != null;
            }
            if (LinuxEnv.Desktop.Contains("xfce", StringComparison.OrdinalIgnoreCase))
                return LinuxEnv.Run("xfce4-panel", ["-r"], 10000).Code == 0;
            if (LinuxEnv.IsGnome && LinuxEnv.IsX11 && LinuxEnv.Has("gnome-shell"))
            {
                // X11 only: replace the shell in place
                return LinuxEnv.StartDetached("gnome-shell", ["--replace"]) != null;
            }
            Log.Write("restart shell: no safe way on " + LinuxEnv.Desktop + (LinuxEnv.IsWayland ? " (Wayland)" : ""));
            return false;
        }
        catch (Exception e) { Log.Write("restart shell: " + e.Message); return false; }
    }

    /// <summary>
    /// Restart the audio server (PipeWire/WirePlumber or PulseAudio) as the
    /// user — no admin needed. Null on success, readable reason otherwise.
    /// </summary>
    public static string? RestartAudio()
    {
        if (LinuxEnv.Has("systemctl"))
        {
            var pw = LinuxEnv.Run("systemctl", ["--user", "restart", "pipewire", "wireplumber"], 30000);
            if (pw.Code == 0) return null;
            var pa = LinuxEnv.Run("systemctl", ["--user", "restart", "pulseaudio"], 30000);
            if (pa.Code == 0) return null;
            Log.Write("restart audio: " + (pw.Err + pa.Err).Trim());
        }
        if (LinuxEnv.Has("pulseaudio") && LinuxEnv.Run("pulseaudio", ["-k"], 10000).Code == 0)
            return null;   // autospawn brings it back
        return L.T("Не получилось перезапустить службу звука.");
    }

    /// <summary>
    /// The Win+Ctrl+Shift+B sequence from Windows, kept as a pure function
    /// (unit-tested there). Linux has no equivalent: RestartGraphicsDriver
    /// honestly returns false instead of faking a driver restart.
    /// </summary>
    internal static (ushort Vk, bool Up, bool Extended)[] GraphicsDriverKeys() =>
    [
        (0x5B, false, true),    // Win down (extended key)
        (0x11, false, false),   // Ctrl down
        (0x10, false, false),   // Shift down
        (0x42, false, false),   // B down
        (0x42, true, false),    // B up
        (0x10, true, false),    // Shift up
        (0x11, true, false),    // Ctrl up
        (0x5B, true, true),     // Win up
    ];

    /// <summary>
    /// No Linux equivalent of Win+Ctrl+Shift+B exists (the compositor owns
    /// the GPU session; restarting it logs you out). Always false, honestly.
    /// </summary>
    public static bool RestartGraphicsDriver()
    {
        Log.Write("restart graphics driver: no Linux equivalent");
        return false;
    }
}
