namespace Lagoon.Services;

/// <summary>
/// A global shortcut as stored in the settings: "Ctrl+Alt+I", "Alt+Space", "Ctrl+Shift+F5" ("" = off).
/// Pure text ↔ (modifiers, virtual key) logic, so it can be unit-tested.
/// Global registration on Linux goes through the desktop environment (see
/// Native.RegisterHotKey — honestly unsupported in-process on Wayland).
/// </summary>
public readonly record struct Hotkey(uint Mods, uint Vk)
{
    // modifier bits (Win = Super/Meta on Linux)
    public const uint Alt = 0x1, Control = 0x2, Shift = 0x4, Win = 0x8;

    /// <summary>"Ctrl+Alt+I" — modifiers always in Ctrl, Alt, Shift, Win order.</summary>
    public string Format()
    {
        var parts = new List<string>(5);
        if ((Mods & Control) != 0) parts.Add("Ctrl");
        if ((Mods & Alt) != 0) parts.Add("Alt");
        if ((Mods & Shift) != 0) parts.Add("Shift");
        if ((Mods & Win) != 0) parts.Add("Win");
        parts.Add(Hotkeys.KeyName(Vk));
        return string.Join("+", parts);
    }

    public override string ToString() => Format();

    /// <summary>
    /// Reads a stored shortcut. At least one modifier is required (a bare letter taken globally would
    /// break typing everywhere), the key itself must not be a modifier, Esc or a lock key.
    /// </summary>
    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return false;
        uint mods = 0;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            uint mod = parts[i].ToLowerInvariant() switch
            {
                "ctrl" or "control" => Control,
                "alt" => Alt,
                "shift" => Shift,
                "win" or "windows" or "meta" or "super" => Win,
                _ => 0,
            };
            if (mod == 0 || (mods & mod) != 0) return false;
            mods |= mod;
        }
        if (!Hotkeys.TryKeyCode(parts[^1], out uint vk) || !IsUsable(mods, vk)) return false;
        hotkey = new Hotkey(mods, vk);
        return true;
    }

    /// <summary>Can this captured press become a shortcut at all?</summary>
    public static bool IsUsable(uint mods, uint vk) =>
        mods != 0 && (mods & ~(Alt | Control | Shift | Win)) == 0 && Hotkeys.IsBindableKey(vk);
}

public static class Hotkeys
{
    /// <summary>The command bar's spare shortcut while it sits on Alt+Space (see RegisterCommandHotkey).</summary>
    public static readonly Hotkey CommandBackup = new(Hotkey.Control | Hotkey.Alt, 0x20);

    /// <summary>
    /// Every combination an action really takes: its own, plus the command bar's Ctrl+Alt+Space spare
    /// while the command bar is on Alt+Space. An empty or unreadable value takes nothing.
    /// </summary>
    public static IEnumerable<Hotkey> Effective(string actionId, string? value)
    {
        if (!Hotkey.TryParse(value, out var hk)) yield break;
        yield return hk;
        if (actionId == "command" && hk == new Hotkey(Hotkey.Alt, 0x20)) yield return CommandBackup;
    }

    /// <summary>
    /// The id of another action already using <paramref name="candidate"/> (the command bar's spare
    /// counts too, on both sides), or null when the combination is free. Turning a shortcut off
    /// (empty candidate) never conflicts.
    /// </summary>
    public static string? FindConflict(string actionId, string? candidate,
        IEnumerable<(string Id, string? Value)> others)
    {
        var mine = Effective(actionId, candidate).ToHashSet();
        if (mine.Count == 0) return null;
        foreach (var (id, value) in others)
        {
            if (id == actionId) continue;
            if (Effective(id, value).Any(mine.Contains)) return id;
        }
        return null;
    }

    /// <summary>The canonical spelling of a stored value ("control+alt+i" → "Ctrl+Alt+I"), "" when off/unreadable.</summary>
    public static string Normalize(string? value) =>
        Hotkey.TryParse(value, out var hk) ? hk.Format() : "";

    // ------------------------------------------------------------------ key names

    private static readonly Dictionary<uint, string> Names = BuildNames();
    private static readonly Dictionary<string, uint> Codes = BuildCodes();

    private static Dictionary<uint, string> BuildNames()
    {
        var names = new Dictionary<uint, string>
        {
            [0x08] = "Backspace", [0x09] = "Tab", [0x0D] = "Enter", [0x13] = "Pause",
            [0x20] = "Space", [0x21] = "PageUp", [0x22] = "PageDown", [0x23] = "End",
            [0x24] = "Home", [0x25] = "Left", [0x26] = "Up", [0x27] = "Right", [0x28] = "Down",
            [0x2C] = "PrintScreen", [0x2D] = "Insert", [0x2E] = "Delete",
            [0x6A] = "Num*", [0x6B] = "Num+", [0x6D] = "Num-", [0x6E] = "Num.", [0x6F] = "Num/",
            [0xBA] = ";", [0xBB] = "=", [0xBC] = ",", [0xBD] = "-", [0xBE] = ".", [0xBF] = "/",
            [0xC0] = "`", [0xDB] = "[", [0xDC] = "\\", [0xDD] = "]", [0xDE] = "'",
        };
        for (uint i = 0; i < 10; i++) names[0x30 + i] = i.ToString();
        for (uint i = 0; i < 26; i++) names[0x41 + i] = ((char)('A' + i)).ToString();
        for (uint i = 0; i < 10; i++) names[0x60 + i] = "Num" + i;
        for (uint i = 1; i <= 24; i++) names[0x6F + i] = "F" + i;
        return names;
    }

    private static Dictionary<string, uint> BuildCodes()
    {
        var codes = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        foreach (var (vk, name) in Names) codes[name] = vk;
        // spellings people (and older settings) may use
        codes["Esc"] = 0x1B;   // parsed, then refused by IsBindableKey: Esc cancels the capture
        codes["Return"] = 0x0D;
        codes["PgUp"] = 0x21;
        codes["PgDn"] = 0x22;
        codes["Del"] = 0x2E;
        codes["Ins"] = 0x2D;
        codes["Plus"] = 0xBB;
        codes["Minus"] = 0xBD;
        codes["Comma"] = 0xBC;
        codes["Period"] = 0xBE;
        codes["Slash"] = 0xBF;
        codes["Backslash"] = 0xDC;
        codes["Semicolon"] = 0xBA;
        codes["Apostrophe"] = 0xDE;
        codes["Quote"] = 0xDE;
        codes["Grave"] = 0xC0;
        codes["Tilde"] = 0xC0;
        codes["NumpadMultiply"] = 0x6A;
        codes["NumpadAdd"] = 0x6B;
        codes["NumpadSubtract"] = 0x6D;
        codes["NumpadDecimal"] = 0x6E;
        codes["NumpadDivide"] = 0x6F;
        for (uint i = 0; i < 10; i++) codes["Numpad" + i] = 0x60 + i;
        return codes;
    }

    /// <summary>The name shown for a virtual key ("I", "Space", "F5", ";"); unknown keys keep their code.</summary>
    public static string KeyName(uint vk) =>
        Names.TryGetValue(vk, out var name) ? name : "VK" + vk.ToString("X2");

    public static bool TryKeyCode(string name, out uint vk)
    {
        if (Codes.TryGetValue(name.Trim(), out vk)) return true;
        vk = 0;
        // the "VKxx" spelling KeyName falls back to, so any captured key survives a round trip
        return name.Length == 4 && name.StartsWith("VK", StringComparison.OrdinalIgnoreCase) &&
               uint.TryParse(name.AsSpan(2), System.Globalization.NumberStyles.HexNumber, null, out vk);
    }

    /// <summary>Keys a shortcut may end on: not a modifier, not Esc, not Caps/Num/Scroll Lock, not the Win/Menu keys.</summary>
    public static bool IsBindableKey(uint vk) => vk switch
    {
        0 => false,
        0x10 or 0x11 or 0x12 => false,          // Shift, Ctrl, Alt themselves
        0x1B => false,                          // Esc cancels the capture
        0x14 or 0x90 or 0x91 => false,          // Caps Lock, Num Lock, Scroll Lock
        0x5B or 0x5C or 0x5D => false,          // Win, Win, Menu
        >= 0xA0 and <= 0xA5 => false,           // left/right Shift, Ctrl, Alt
        _ => true,
    };
}
