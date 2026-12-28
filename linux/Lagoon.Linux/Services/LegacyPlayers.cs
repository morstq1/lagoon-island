namespace Lagoon.Services;

/// <summary>
/// Players that don't always report to MPRIS (Audacious/QMMP/DeaDBeeF with
/// their MPRIS plugin off, the Yandex Music window): read from their X11
/// window titles, controlled through playerctl when they do answer, else the
/// XF86 media keys. On Wayland other windows' titles are not visible, so
/// Detect honestly finds nothing there.
/// </summary>
public static class LegacyPlayers
{
    public sealed record Track(string App, string Artist, string Title, bool Playing);

    private static readonly (string Class, string App, string Playerctl)[] Known =
    [
        ("audacious", "Audacious", "audacious"),
        ("qmmp", "Qmmp", "qmmp"),
        ("deadbeef", "DeaDBeeF", "deadbeef"),
        ("yandex", "Яндекс Музыка", "yandex-music"),
    ];

    public static Track? Detect()
    {
        if (!X11Native.Available) return null;
        foreach (var w in X11Native.ClientList())
        {
            var cls = Native.ClassName(w).ToLowerInvariant();
            var known = Known.FirstOrDefault(k => cls.Contains(k.Class));
            if (known.App == null) continue;
            var title = Native.WindowText(w).Trim();
            if (title.Length == 0) continue;
            bool paused = title.Contains("[Paused]", StringComparison.OrdinalIgnoreCase)
                || title.Contains("(paused)", StringComparison.OrdinalIgnoreCase);
            title = System.Text.RegularExpressions.Regex.Replace(title, @"^\d+\.\s*", "");
            foreach (var suffix in new[] { " - Audacious", " - Qmmp", " - DeaDBeeF", " - Яндекс Музыка", " - Yandex Music", "[Paused]", "[Stopped]" })
                title = title.Replace(suffix, "", StringComparison.OrdinalIgnoreCase);
            title = title.Trim();
            if (title.Length == 0 || title.Equals(known.App, StringComparison.OrdinalIgnoreCase)) continue;
            if (known.App == "Яндекс Музыка")
            {
                int cut = title.IndexOf(". Слушать", StringComparison.Ordinal);
                if (cut > 0) title = title[..cut];
                var i = title.IndexOf(" — ", StringComparison.Ordinal);
                if (i < 0) i = title.IndexOf(" - ", StringComparison.Ordinal);
                return i > 0
                    ? new Track(known.App, title[(i + 3)..].Trim(), title[..i].Trim(), !paused)
                    : new Track(known.App, "", title, !paused);
            }
            var (artist, song) = Split(title);
            return new Track(known.App, artist, song, !paused);
        }
        return null;
    }

    private static (string, string) Split(string s)
    {
        var i = s.IndexOf(" - ", StringComparison.Ordinal);
        return i > 0 ? (s[..i].Trim(), s[(i + 3)..].Trim()) : ("", s);
    }

    private static void Control(Track t, string playerctlCommand, byte mediaKey)
    {
        var known = Known.FirstOrDefault(k => k.App == t.App);
        if (known.Playerctl != null && LinuxEnv.Has("playerctl")
            && LinuxEnv.Run("playerctl", ["-p", known.Playerctl, playerctlCommand], 3000).Ok)
            return;
        Native.PressKey(mediaKey);
    }

    public static void PlayPause(Track t) => Control(t, "play-pause", 0xB3);
    public static void Next(Track t) => Control(t, "next", 0xB0);
    public static void Previous(Track t) => Control(t, "previous", 0xB1);
}
