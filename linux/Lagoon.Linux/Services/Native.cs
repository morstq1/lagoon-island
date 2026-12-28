using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Lagoon.Services;

/// <summary>
/// The window-system calls the island needs, Linux edition. Same names and
/// signatures as the Windows Native.cs so MainWindow compiles unchanged;
/// underneath: X11 (see <see cref="X11Native"/>) where X11 exists, and an
/// honest "no" where Wayland gives a client no such power (global hotkeys,
/// other windows' geometry, display affinity…). Constants keep their Win32
/// values because settings and callers speak in them.
/// </summary>
internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TOOLWINDOW = 0x80;
    public const int WM_HOTKEY = 0x0312;
    public const int WM_CLIPBOARDUPDATE = 0x031D;
    public const int WM_COMMAND = 0x0111;
    public const int WM_USER = 0x0400;
    public const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_NOREPEAT = 0x4000;

    /// <summary>No clipboard-change message on Linux: callers poll ClipboardService instead.</summary>
    public static bool AddClipboardFormatListener(IntPtr h) => false;
    public static bool RemoveClipboardFormatListener(IntPtr h) => false;

    public static bool SetForegroundWindow(IntPtr h)
    {
        if (!X11Native.IsWindow(h)) return false;
        X11Native.Activate(h);
        X11Native.Raise(h);
        return true;
    }

    /// <summary>SW_SHOW/SW_HIDE/SW_MINIMIZE…: only restore/activate is meaningful here.</summary>
    public static bool ShowWindow(IntPtr h, int cmd)
    {
        if (!X11Native.IsWindow(h)) return false;
        if (cmd != 0) X11Native.Activate(h);   // 0 = SW_HIDE: the WM owns that, we do not fake it
        return true;
    }

    public static bool LockWorkStation()
    {
        if (LinuxEnv.Run("loginctl", ["lock-session"], 3000).Ok) return true;
        return LinuxEnv.Run("xdg-screensaver", ["lock"], 3000).Ok;
    }

    public static bool IsWindow(IntPtr h) => X11Native.IsWindow(h);

    public static uint GetWindowThreadProcessId(IntPtr h, out uint pid)
    {
        pid = (uint)X11Native.WindowPid(h);
        return pid;
    }

    public static bool GetCursorPos(out POINT p)
    {
        bool ok = X11Native.CursorPos(out int x, out int y);
        p = new POINT { X = x, Y = y };
        return ok;
    }

    public static bool SetCursorPos(int x, int y)
    {
        if (!X11Native.Available) return false;
        X11Native.WarpCursor(x, y);
        return true;
    }

    public static IntPtr WindowFromPoint(POINT p)
    {
        // XQueryPointer reports the child under the real cursor; moving the
        // cursor to ask about another point would be rude, so only the
        // current position is answered truthfully.
        return GetCursorPos(out var now) && now.X == p.X && now.Y == p.Y
            ? X11Native.WindowUnderCursor() : IntPtr.Zero;
    }

    /// <summary>Tests: a left click where the cursor is (XTest).</summary>
    public static void MouseClick()
    {
        X11Native.FakeButton(1, true);
        X11Native.FakeButton(1, false);
    }

    /// <summary>Flatpak/Snap app id of a process ("" for an ordinary program) — the Store-package analogue.</summary>
    public static string PackageFamilyOf(int pid)
    {
        try
        {
            var environ = File.ReadAllText($"/proc/{pid}/environ");
            foreach (var part in environ.Split('\0'))
            {
                if (part.StartsWith("FLATPAK_ID=", StringComparison.Ordinal)) return part[11..];
                if (part.StartsWith("SNAP_NAME=", StringComparison.Ordinal)) return part[10..];
            }
        }
        catch { /* not our process / already gone */ }
        return "";
    }

    /// <summary>Is this key held down right now (whichever window has the keyboard)? X11 only.</summary>
    public static bool KeyDown(int vKey)
    {
        long keysym = VkToKeysym(vKey);
        return keysym != 0 && X11Native.KeyDown(keysym);
    }

    // The one Win32 style with a real Linux meaning: WS_EX_TRANSPARENT is the
    // X11 input shape (empty = clicks pass through, full = they land). Other
    // styles have no equivalent and are ignored.
    private static readonly Dictionary<IntPtr, int> ExStyles = new();
    public const int WS_EX_TRANSPARENT = 0x20;

    public static int GetWindowLong(IntPtr h, int i) =>
        i == GWL_EXSTYLE && ExStyles.TryGetValue(h, out var v) ? v : 0;

    public static int SetWindowLong(IntPtr h, int i, int v)
    {
        if (i != GWL_EXSTYLE || h == IntPtr.Zero) return 0;
        int old = GetWindowLong(h, i);
        ExStyles[h] = v;
        if ((v & WS_EX_TRANSPARENT) != (old & WS_EX_TRANSPARENT))
        {
            if ((v & WS_EX_TRANSPARENT) != 0) X11Native.SetClickThrough(h);
            else X11Native.ClearClickThrough(h);
        }
        return old;
    }

    /// <summary>
    /// Global hotkeys, for real: XGrabKey on X11, the GlobalShortcuts portal
    /// on Wayland (see <see cref="GlobalHotkeys"/>). False only when the
    /// combination is provably taken; presses arrive through
    /// <see cref="GlobalHotkeys.Pressed"/>.
    /// </summary>
    public static bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk) =>
        GlobalHotkeys.Register(id, mods & ~MOD_NOREPEAT, vk);
    public static bool UnregisterHotKey(IntPtr h, int id) => GlobalHotkeys.Unregister(id);

    public static IntPtr GetForegroundWindow() => X11Native.ActiveWindow();

    public static bool GetWindowRect(IntPtr h, out RECT r) => X11Native.WindowRect(h, out r);

    public static bool IsIconic(IntPtr h) => X11Native.IsIconic(h);

    /// <summary>Monitor handle = the window itself; GetMonitorInfo answers the whole screen.</summary>
    public static IntPtr MonitorFromWindow(IntPtr h, uint flags) => h;

    public static bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi)
    {
        var (w, h) = X11Native.ScreenSize;
        if (w <= 0) return false;
        mi.rcMonitor = new RECT { Left = 0, Top = 0, Right = w, Bottom = h };
        mi.rcWork = mi.rcMonitor;
        mi.dwFlags = 1;
        return true;
    }

    public static int GetClassName(IntPtr h, StringBuilder s, int n)
    {
        var cls = ClassName(h);
        s.Clear();
        s.Append(cls.Length > n - 1 ? cls[..(n - 1)] : cls);
        return s.Length;
    }

    public static int GetWindowText(IntPtr h, StringBuilder s, int n)
    {
        var text = WindowText(h);
        s.Clear();
        s.Append(text.Length > n - 1 ? text[..(n - 1)] : text);
        return s.Length;
    }

    public static IntPtr FindWindow(string? cls, string? title)
    {
        foreach (var w in X11Native.ClientList())
        {
            if (cls != null && !ClassName(w).Equals(cls, StringComparison.OrdinalIgnoreCase)) continue;
            if (title != null && !WindowText(w).Equals(title, StringComparison.OrdinalIgnoreCase)) continue;
            return w;
        }
        return IntPtr.Zero;
    }

    /// <summary>No Win32 messages on Linux; the island's own commands go through its IPC, not here.</summary>
    public static IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l) => IntPtr.Zero;
    public static IntPtr SendMessage(IntPtr h, int msg, int w, int l) => IntPtr.Zero;

    public static void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra)
    {
        long keysym = VkToKeysym(vk);
        if (keysym != 0) X11Native.FakeKey(keysym, (flags & 0x2) == 0);
    }

    /// <summary>Notification state: 0 = accepts notifications (there is no D3D-exclusive state to report).</summary>
    public static int SHQueryUserNotificationState(out int state) { state = 0; return 0; }

    /// <summary>Seconds since the user last touched the mouse or keyboard (XScreenSaver; 0 = unknown).</summary>
    public static double IdleSeconds()
    {
        long ms = X11Native.IdleMs();
        return ms < 0 ? 0 : ms / 1000.0;
    }

    /// <summary>"Exclude from capture" has no Linux equivalent; screen sharing is the compositor's call.</summary>
    public static bool SetWindowDisplayAffinity(IntPtr h, uint affinity) => false;
    public const uint WDA_EXCLUDEFROMCAPTURE = 0x11;
    public static bool GetWindowDisplayAffinity(IntPtr hwnd, out uint affinity) { affinity = 0; return false; }

    public static string ClassName(IntPtr h)
    {
        var (instance, cls) = X11Native.WindowClass(h);
        return cls.Length > 0 ? cls : instance;
    }

    public static string WindowText(IntPtr h) => X11Native.WindowTitle(h);

    /// <summary>
    /// True when a game / video / F11 browser covers the whole screen the island is on.
    /// X11: _NET_WM_STATE_FULLSCREEN or a foreground window the size of the screen.
    /// Wayland: unknowable for other apps — answers false.
    /// </summary>
    public static bool IsFullscreenAppActive(IntPtr ours)
    {
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == ours) return false;
        var cls = ClassName(fg);
        if (cls.Contains("gnome-shell", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("plasmashell", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("xfce4-panel", StringComparison.OrdinalIgnoreCase)
            || cls.Contains("Desktop", StringComparison.OrdinalIgnoreCase))
            return false;
        if (X11Native.IsFullscreen(fg)) return true;
        var (w, h) = X11Native.ScreenSize;
        return w > 0 && GetWindowRect(fg, out var r)
            && r.Left <= 0 && r.Top <= 0 && r.Right >= w && r.Bottom >= h;
    }

    public static bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags)
    {
        if (!X11Native.IsWindow(h)) return false;
        const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2;
        if ((flags & SWP_NOSIZE) != 0 && (flags & SWP_NOMOVE) == 0) X11Native.MoveWindow(h, x, y);
        else if ((flags & SWP_NOMOVE) == 0) X11Native.MoveResize(h, x, y, cx, cy);
        if (after == new IntPtr(-1)) KeepTopmost(h);
        return true;
    }

    /// <summary>Move a window in one step (x and y together, in physical pixels).</summary>
    public static void MoveTo(IntPtr h, int x, int y) => X11Native.MoveWindow(h, x, y);

    public static bool IsZoomed(IntPtr h) =>
        X11Native.WindowState(h).Any(s => s.Contains("MAXIMIZED", StringComparison.Ordinal));

    /// <summary>Is h somewhere above "other" in the window order?</summary>
    public static bool IsAbove(IntPtr h, IntPtr other)
    {
        var list = X11Native.ClientList();   // bottom → top
        int hi = list.IndexOf(h), oi = list.IndexOf(other);
        return hi >= 0 && oi >= 0 && hi > oi;
    }

    public static void KeepTopmost(IntPtr h) => X11Native.SetState(h, "_NET_WM_STATE_ABOVE", true);

    public static void PressKey(byte vk)
    {
        long keysym = VkToKeysym(vk);
        if (keysym == 0) return;
        X11Native.FakeKey(keysym, true);
        X11Native.FakeKey(keysym, false);
    }

    /// <summary>Windows virtual-key → X keysym, the keys the island actually sends.</summary>
    public static long VkToKeysym(int vk) => vk switch
    {
        >= 0x41 and <= 0x5A => vk + 0x20,          // A-Z → a-z
        >= 0x30 and <= 0x39 => vk,                  // 0-9
        0x08 => 0xFF08, 0x09 => 0xFF09, 0x0D => 0xFF0D, 0x1B => 0xFF1B, 0x20 => 0x20,
        0x21 => 0xFF55, 0x22 => 0xFF56, 0x23 => 0xFF57, 0x24 => 0xFF50,   // PgUp PgDn End Home
        0x25 => 0xFF51, 0x26 => 0xFF52, 0x27 => 0xFF53, 0x28 => 0xFF54,   // arrows
        0x2D => 0xFF63, 0x2E => 0xFFFF,             // Insert Delete
        0x13 => 0xFF13, 0x2C => 0xFF61,             // Pause, PrintScreen
        0x10 => 0xFFE1, 0x11 => 0xFFE3, 0x12 => 0xFFE9, 0x5B => 0xFFEB,   // Shift Ctrl Alt Super
        >= 0x70 and <= 0x87 => 0xFFBE + (vk - 0x70),                        // F1-F24
        0xBA => ';', 0xBB => '=', 0xBC => ',', 0xBD => '-', 0xBE => '.', 0xBF => '/',
        0xC0 => '`', 0xDB => '[', 0xDC => '\\', 0xDD => ']', 0xDE => '\'',
        0xB0 => 0x1008FF16, 0xB1 => 0x1008FF17,     // media next/prev
        0xB2 => 0x1008FF15, 0xB3 => 0x1008FF14,     // media stop/play-pause
        0xAD => 0x1008FF12, 0xAE => 0x1008FF11, 0xAF => 0x1008FF13,   // mute/vol-/vol+
        _ => 0,
    };

    // ------------------------------------------------------------------ Magnification API (MagCapture)
    // No Linux equivalent that excludes one window from a capture; MagCapture
    // is an honest stub there. The shapes stay so callers compile.

    [StructLayout(LayoutKind.Sequential)]
    public struct MAGIMAGEHEADER
    {
        public uint Width, Height;
        public Guid Format;
        public uint Stride, Offset;
        public UIntPtr Size;
    }

    public delegate bool MagScalingCallback(IntPtr hwnd, IntPtr src, MAGIMAGEHEADER srcHeader, IntPtr dst, MAGIMAGEHEADER dstHeader, RECT unclipped, RECT clipped, IntPtr dirty);

    public const int WS_EX_LAYERED = 0x80000, WS_POPUP = unchecked((int)0x80000000), WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000;
    public const int MW_FILTERMODE_EXCLUDE = 0;
    public static bool MagInitialize() => false;
    public static bool MagSetWindowSource(IntPtr hwnd, RECT rect) => false;
    public static bool MagSetWindowFilterList(IntPtr hwnd, int mode, int count, IntPtr[] list) => false;
    public static bool MagSetImageScalingCallback(IntPtr hwnd, MagScalingCallback cb) => false;

    public static IntPtr CreateWindowEx(int ex, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param) => IntPtr.Zero;
    public static bool DestroyWindow(IntPtr h) => false;
    public static IntPtr GetModuleHandle(string? name) => IntPtr.Zero;

    // ------------------------------------------------------------------ graphics cards

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    public const int DISPLAY_DEVICE_ATTACHED_TO_DESKTOP = 0x1, DISPLAY_DEVICE_PRIMARY_DEVICE = 0x4, DISPLAY_DEVICE_MIRRORING_DRIVER = 0x8;
    public static bool EnumDisplayDevices(string? device, uint index, ref DISPLAY_DEVICE dd, uint flags) => false;

    /// <summary>The graphics cards in the PC now (/sys/class/drm + lspci names), primary first.</summary>
    public static List<string> GraphicsCards() => SystemStats.GpuNames();

    // ------------------------------------------------------------------ where a process runs from

    /// <summary>The full path of a process's program, or "" (/proc/&lt;pid&gt;/exe).</summary>
    public static string ProcessPath(uint pid)
    {
        try { return File.ResolveLinkTarget($"/proc/{pid}/exe", returnFinalTarget: true)?.FullName ?? ""; }
        catch { return ""; }
    }
}
