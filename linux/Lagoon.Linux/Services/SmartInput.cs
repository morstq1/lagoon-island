namespace Lagoon.Services;

/// <summary>
/// Smart input's pure decisions (unit-tested): where it must never type
/// (terminals, password managers, Lagoon itself), what the last fix was and
/// how Pause undoes it. The typing itself lives in <see cref="LayoutSwitcher"/>
/// (X11 only — Wayland gives no client the keyboard of other programs).
/// </summary>
public static class SmartInput
{
    // Window classes (X11 WM_CLASS, lower case) of terminals: a "fix" there can
    // rewrite a command, so smart input never touches them.
    private static readonly string[] TerminalClasses =
    [
        "gnome-terminal", "org.gnome.terminal", "org.gnome.console", "kgx", "ptyxis",
        "konsole", "org.kde.konsole", "xfce4-terminal", "mate-terminal", "lxterminal",
        "tilix", "terminator", "alacritty", "kitty", "wezterm", "org.wezfurlong.wezterm",
        "foot", "st", "xterm", "urxvt", "rxvt", "eterm", "terminology", "blackbox",
        "com.raggesilver.blackbox", "pantheon-terminal", "io.elementary.terminal",
        "deepin-terminal", "qterminal", "cool-retro-term", "hyper", "tabby", "waveterm",
        "ghostty", "com.mitchellh.ghostty", "rio", "contour", "extraterm",
    ];

    // Password managers / pinentry: never type there either.
    private static readonly string[] SecretClasses =
    [
        "pinentry", "keepass", "gnome-keyring", "bitwarden", "1password",
        "org.keepassxc.keepassxc", "keepassxc", "seahorse", "kwallet",
    ];

    internal static bool IsTerminalClass(string instance, string cls) =>
        Matches(instance, TerminalClasses) || Matches(cls, TerminalClasses);

    internal static bool IsSecretClass(string instance, string cls) =>
        Matches(instance, SecretClasses) || Matches(cls, SecretClasses);

    private static bool Matches(string value, string[] classes)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var v = value.Trim().ToLowerInvariant();
        return classes.Any(c => v == c || v.Contains(c, StringComparison.Ordinal));
    }

    /// <summary>One smart-input fix, remembered so Pause can put the typed text back.</summary>
    public sealed record Fix(string Typed, string Fixed, char Boundary, bool LayoutSwitched, long AtMs)
    {
        /// <summary>Pause only undoes a fresh fix: after this long the text is the user's history.</summary>
        public const long UndoWindowMs = 15_000;

        public bool CanUndo(long nowMs) => nowMs - AtMs is >= 0 and <= UndoWindowMs;

        /// <summary>Backspaces to erase the fix (the fixed word and its boundary, already on screen).</summary>
        public int UndoBackspaces => Fixed.Length + 1;

        /// <summary>What to type instead: the word as it was typed, then the boundary again.</summary>
        public string UndoText => Boundary == '\0' ? Typed : Typed + Boundary;
    }
}
