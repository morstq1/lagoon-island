namespace Lagoon.Services;

/// <summary>
/// "Do not disturb": switches notification banners off for a while and always
/// puts the old value back. GNOME: gsettings show-banners; KDE: the
/// DoNotDisturb plasma setting via kwriteconfig; dunst/mako through their
/// own controls. The previous value is remembered in Settings.RestoreToasts.
/// </summary>
public static class FocusMode
{
    public static DateTime? Until { get; private set; }
    public static bool IsOn => Until.HasValue && Until > DateTime.Now;

    public static void Start(TimeSpan duration)
    {
        Until = DateTime.Now + duration;
        // gsettings & friends run in the background: on the UI thread a slow
        // D-Bus froze the whole island
        Task.Run(() =>
        {
            var s = Settings.Current;
            if (string.IsNullOrEmpty(s.RestoreToasts))
            {
                s.RestoreToasts = BannersOn() ? "1" : "0";
                s.Save();
            }
            SetBanners(false);
        });
    }

    public static void End()
    {
        Until = null;
        Task.Run(() =>
        {
            var s = Settings.Current;
            if (string.IsNullOrEmpty(s.RestoreToasts)) return;
            SetBanners(s.RestoreToasts != "0");
            s.RestoreToasts = "";
            s.Save();
        });
    }

    /// <summary>After a crash the old value is still in settings - put it back on start.</summary>
    public static void RecoverAfterCrash()
    {
        if (!string.IsNullOrEmpty(Settings.Current.RestoreToasts)) End();
    }

    public static void Tick()
    {
        if (Until.HasValue && Until <= DateTime.Now) End();
    }

    private static bool BannersOn()
    {
        if (LinuxEnv.Has("gsettings"))
        {
            var r = LinuxEnv.Run("gsettings", ["get", "org.gnome.desktop.notifications", "show-banners"], 3000);
            if (r.Ok) return !r.Out.Trim().Equals("false", StringComparison.OrdinalIgnoreCase);
        }
        return true;
    }

    private static void SetBanners(bool on)
    {
        try
        {
            if (LinuxEnv.Has("gsettings"))
                LinuxEnv.Run("gsettings", ["set", "org.gnome.desktop.notifications", "show-banners", on ? "true" : "false"], 3000);
            if (LinuxEnv.Has("dunstctl"))
                LinuxEnv.Run("dunstctl", ["set-paused", on ? "false" : "true"], 3000);
            if (LinuxEnv.Has("makoctl"))
                LinuxEnv.Run("makoctl", ["mode", "-s", on ? "default" : "do-not-disturb"], 3000);
            var kwrite = LinuxEnv.FirstOf("kwriteconfig6", "kwriteconfig5");
            if (kwrite != null)
            {
                LinuxEnv.Run(kwrite, ["--file", "plasmanotifyrc", "--group", "DoNotDisturb",
                    "--key", "Until", on ? "" : DateTime.Now.AddHours(12).ToString("yyyy-MM-ddTHH:mm:ss")], 3000);
            }
        }
        catch (Exception ex) { Log.Write("focus mode: " + ex.GetType().Name + ": " + ex.Message); }
    }
}
