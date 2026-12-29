namespace Lagoon.Services;

/// <summary>What the island does with one mirrored notification.</summary>
public enum NotifyVerdict
{
    /// <summary>Show it (toast and the edge flash).</summary>
    Show,
    /// <summary>Quiet hours: no toast, no flash — only the unread counter grows.</summary>
    Quiet,
    /// <summary>A muted app: ignored altogether, not even counted.</summary>
    Muted,
}

/// <summary>
/// The user's notification rules (pure, unit-tested): quiet hours, muted apps, and the colour
/// an app flashes the island's edge with. Which apps are mirrored at all (messengers only or
/// everyone) stays the older MirrorAllApps switch.
/// </summary>
public static class NotificationRules
{
    /// <summary>Is <paramref name="now"/> inside the quiet window [fromHour, toHour)? It may wrap past midnight; equal hours = no window.</summary>
    public static bool InQuietHours(DateTime now, int fromHour, int toHour)
    {
        fromHour = ((fromHour % 24) + 24) % 24;
        toHour = ((toHour % 24) + 24) % 24;
        if (fromHour == toHour) return false;
        int h = now.Hour;
        return fromHour < toHour ? h >= fromHour && h < toHour : h >= fromHour || h < toHour;
    }

    /// <summary>
    /// A muted entry matches when it appears in the app's name or the name in it (the settings
    /// hold what the user saw — "Telegram Desktop" — while a blinking taskbar button only
    /// gives the process name, "Telegram").
    /// </summary>
    public static bool IsMuted(string? app, IEnumerable<string>? muted)
    {
        if (string.IsNullOrWhiteSpace(app) || muted == null) return false;
        string a = app.Trim();
        foreach (var m in muted)
        {
            if (string.IsNullOrWhiteSpace(m)) continue;
            string t = m.Trim();
            if (a.Contains(t, StringComparison.OrdinalIgnoreCase) || t.Contains(a, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    public static NotifyVerdict Decide(string? app, DateTime now, bool quietOn, int quietFrom, int quietTo, IEnumerable<string>? muted)
    {
        if (IsMuted(app, muted)) return NotifyVerdict.Muted;
        if (quietOn && InQuietHours(now, quietFrom, quietTo)) return NotifyVerdict.Quiet;
        return NotifyVerdict.Show;
    }

    /// <summary>
    /// What a mirrored notification says on the island (3.1.0). With "only the app, no
    /// text" on, neither the sender nor the message shows — just which app it came from;
    /// the kept copy on Home gets the same words, so nothing leaks there either.
    /// </summary>
    public static (string Title, string Body) Display(string? app, string? title, string? body, bool hideText)
    {
        string a = string.IsNullOrWhiteSpace(app) ? L.T("Сообщение") : app.Trim();
        if (hideText) return (a, L.T("Новое сообщение"));
        string t = string.IsNullOrWhiteSpace(title) ? a : title.Trim();
        string b = string.IsNullOrWhiteSpace(body) ? a : body.Trim();
        return (t, b);
    }

    // the brands people recognise by colour; the edge flash uses the app's own icon colour
    // first when Windows gives a logo, this is for when it doesn't (and for blinking buttons)
    private static readonly (string Token, string Hex)[] BrandColors =
    [
        ("telegram", "#2AABEE"), ("ayugram", "#2AABEE"), ("kotatogram", "#2AABEE"), ("64gram", "#2AABEE"),
        ("discord", "#5865F2"), ("whatsapp", "#25D366"), ("viber", "#7360F2"), ("signal", "#3A76F0"),
        ("slack", "#E01E5A"), ("teams", "#6264A7"), ("skype", "#00AFF0"), ("vk", "#0077FF"),
        ("zoom", "#2D8CFF"), ("element", "#0DBD8B"), ("max", "#7C5CFF"),
        ("spotify", "#1DB954"), ("steam", "#66C0F4"), ("outlook", "#0078D4"), ("mail", "#0078D4"),
        ("chrome", "#F9AB00"), ("firefox", "#FF7139"), ("edge", "#0C88C7"), ("yandex", "#FC3F1D"),
        ("youtube", "#FF0033"), ("twitch", "#9146FF"), ("github", "#E6EDF3"),
    ];

    private static readonly string[] Palette =
        ["#0A84FF", "#30D158", "#FF9F0A", "#FF375F", "#BF5AF2", "#64D2FF", "#FFD60A", "#FF6482"];

    /// <summary>The app's colour as "#RRGGBB": its brand colour, else a stable colour from its name.</summary>
    public static string AppColorHex(string? app)
    {
        string a = (app ?? "").Trim().ToLowerInvariant();
        if (a.Length > 0)
            foreach (var (token, hex) in BrandColors)
                if (a.Contains(token)) return hex;
        // FNV-1a: the same app always flashes the same colour
        uint hash = 2166136261;
        foreach (char c in a) { hash ^= c; hash *= 16777619; }
        return Palette[(int)(hash % (uint)Palette.Length)];
    }
}
