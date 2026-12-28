using System.IO;

namespace Lagoon.Services;

/// <summary>
/// Start with the desktop session: a .desktop file in ~/.config/autostart
/// (the freedesktop way every Linux desktop honours, per user, no root).
/// </summary>
public static class Autostart
{
    private static string FilePath => Path.Combine(
        Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } c && Path.IsPathRooted(c)
            ? c : Path.Combine(LinuxEnv.Home, ".config"),
        "autostart", "lagoon.desktop");

    private static string Command => LinuxEnv.SelfExe;

    public static bool IsEnabled
    {
        get
        {
            try
            {
                if (!File.Exists(FilePath)) return false;
                var text = File.ReadAllText(FilePath);
                if (text.Contains("X-GNOME-Autostart-enabled=false", StringComparison.OrdinalIgnoreCase)) return false;
                if (text.Contains("Hidden=true", StringComparison.OrdinalIgnoreCase)) return false;
                return text.Contains(Command, StringComparison.Ordinal);
            }
            catch { return false; }
        }
    }

    public static void Set(bool enabled)
    {
        try
        {
            if (!enabled)
            {
                if (File.Exists(FilePath)) File.Delete(FilePath);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, $"""
                [Desktop Entry]
                Type=Application
                Name=Lagoon
                Comment=Dynamic island
                Exec="{Command}"
                Terminal=false
                X-GNOME-Autostart-enabled=true
                """);
        }
        catch (Exception e) { Log.Write("autostart: " + e.Message); }
    }
}
