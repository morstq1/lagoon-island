using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Lagoon.Services;

/// <summary>Outcome of a pin attempt; Error is the Win32 code when it failed (0 = ok).</summary>
public readonly record struct PinResult(bool Ok, int Error)
{
    public static PinResult Success => new(true, 0);
    public static PinResult Fail(int error) => new(false, error);
}

/// <summary>
/// Pure geometry for the pin frame: eight thin strips (a 3px core and a soft
/// 6px glow outside it) hugging the pinned window's visible bounds. Strips
/// that would fall off the monitor (a maximized window) are clamped inside
/// its edge instead, so the frame stays visible. Kept separate from the
/// window plumbing so it can be unit-tested without a desktop.
/// </summary>
internal static class PinFrameGeometry
{
    public readonly record struct Rect(int Left, int Top, int Right, int Bottom)
    {
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    public const int Core = 3;
    public const int Glow = 6;

    /// <summary>The 8 strip rectangles: 4 core strips, then 4 glow strips.</summary>
    public static Rect[] Strips(Rect window, Rect monitor)
    {
        int l = window.Left, t = window.Top, r = window.Right, b = window.Bottom;
        // a strip outside the monitor would be invisible: put it just inside
        // the window's edge on that side instead
        int coreL = l - Core >= monitor.Left ? l - Core : l;
        int coreT = t - Core >= monitor.Top ? t - Core : t;
        int coreR = r + Core <= monitor.Right ? r : r - Core;
        int coreB = b + Core <= monitor.Bottom ? b : b - Core;
        int glowL = coreL - Glow >= monitor.Left ? coreL - Glow : coreL + Core;
        int glowT = coreT - Glow >= monitor.Top ? coreT - Glow : coreT + Core;
        int glowR = coreR + Core + Glow <= monitor.Right ? coreR + Core : coreR - Glow;
        int glowB = coreB + Core + Glow <= monitor.Bottom ? coreB + Core : coreB - Glow;
        return
        [
            new(coreL, coreT, coreR + Core, coreT + Core),          // core top
            new(coreL, coreB, coreR + Core, coreB + Core),          // core bottom
            new(coreL, t, coreL + Core, b),                         // core left
            new(coreR, t, coreR + Core, b),                         // core right
            new(glowL, glowT, glowR + Glow, glowT + Glow),          // glow top
            new(glowL, glowB, glowR + Glow, glowB + Glow),          // glow bottom
            new(glowL, coreT, glowL + Glow, coreB + Core),          // glow left
            new(glowR, coreT, glowR + Glow, coreB + Core),          // glow right
        ];
    }
}

/// <summary>
/// One window pinned above all the others (morstq: «закрепить одно окно поверх
/// других чтобы оно не закрывалось само когда тыкаешь не на это окно, пусть
/// закрепленное окно будет подсвечиваться темой островка, обычно светло
/// синий»). The window gets HWND_TOPMOST, so clicking elsewhere never covers
/// it, and a click-through frame in the island theme's accent colour hugs it.
///
/// The frame is eight thin strip windows, not one full-size transparent
/// window: the first version covered the whole pinned window with a layered
/// WPF window plus a DropShadowEffect and re-positioned it every 60 ms,
/// which saturated the island's UI thread (the island lagged and its hover
/// open/close stuttered) while the glow was clipped by the frame's own
/// bounds and barely visible. Now nothing is touched while the pinned
/// window sits still: a WinEvent hook reports moves, a slow safety tick
/// only checks, and SetWindowPos runs solely when the rectangle actually
/// changed. The topmost flag is likewise re-asserted only when something
/// actually took it away, instead of a z-order war with the island every
/// half second.
/// </summary>
public sealed class PinnedWindow
{
    private const int WS_EX_TOPMOST = 0x8;
    private const int WS_EX_TRANSPARENT = 0x20;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private static readonly IntPtr HwndTopmost = new(-1);
    private static readonly IntPtr HwndNotTopmost = new(-2);
    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10,
        SWP_NOOWNERZORDER = 0x200, SWP_SHOWWINDOW = 0x40;

    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint EVENT_OBJECT_DESTROY = 0x8001;
    private const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    private const uint WINEVENT_OUTOFCONTEXT = 0;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, uint attr, out Native.RECT rect, int size);

    private delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);

    private readonly DispatcherTimer _safety = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly List<Window> _strips = [];
    private readonly WinEventProc _hookProc;
    private readonly List<IntPtr> _hooks = [];
    private bool _wasTopmost;
    private bool _stripsShown;
    private PinFrameGeometry.Rect _lastRect;
    private bool _hasRect;

    public IntPtr Handle { get; private set; }
    public bool IsPinned => Handle != IntPtr.Zero;
    public string Title => IsPinned ? Native.WindowText(Handle) : "";

    /// <summary>The pin went away by itself (the window closed).</summary>
    public event Action? Released;

    public PinnedWindow()
    {
        _hookProc = OnWinEvent;
        _safety.Tick += (_, _) => SafetyTick();
    }

    /// <summary>The top-level window a handle belongs to (a child or owned popup pins its owner).</summary>
    public static IntPtr RootWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return IntPtr.Zero;
        var root = GetAncestor(hwnd, 2);   // GA_ROOT
        return root != IntPtr.Zero ? root : hwnd;
    }

    /// <summary>Pin this window (replacing any current pin) and show the accent frame.</summary>
    public PinResult Pin(IntPtr hwnd, Color accent)
    {
        hwnd = RootWindow(hwnd);
        if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd)) return PinResult.Fail(1400);   // ERROR_INVALID_WINDOW_HANDLE
        if (Handle == hwnd) { SetAccent(accent); return PinResult.Success; }
        Unpin(restore: true);
        _wasTopmost = (Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;
        if (!SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0,
                SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOOWNERZORDER))
            return PinResult.Fail(Marshal.GetLastWin32Error());
        if ((Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) & WS_EX_TOPMOST) == 0)
            return PinResult.Fail(Marshal.GetLastWin32Error());
        Handle = hwnd;
        _hasRect = false;
        ShowStrips(accent);
        // one hook per event: a single min..max range would also deliver
        // every event in between, which is exactly the spam we are removing
        foreach (var ev in new[] { EVENT_SYSTEM_FOREGROUND, EVENT_OBJECT_DESTROY, EVENT_OBJECT_LOCATIONCHANGE })
        {
            var hook = SetWinEventHook(ev, ev, IntPtr.Zero, _hookProc, 0, 0, WINEVENT_OUTOFCONTEXT);
            if (hook != IntPtr.Zero) _hooks.Add(hook);
        }
        _safety.Start();
        PlaceStrips(force: true);
        return PinResult.Success;
    }

    /// <summary>Take the pin off; the window keeps its own topmost state from before the pin.</summary>
    public void Unpin() => Unpin(restore: true);

    private void Unpin(bool restore)
    {
        _safety.Stop();
        foreach (var hook in _hooks) UnhookWinEvent(hook);
        _hooks.Clear();
        if (Handle != IntPtr.Zero && restore && Native.IsWindow(Handle) && !_wasTopmost)
            SetWindowPos(Handle, HwndNotTopmost, 0, 0, 0, 0,
                SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        Handle = IntPtr.Zero;
        _hasRect = false;
        _stripsShown = false;
        foreach (var strip in _strips) strip.Close();
        _strips.Clear();
    }

    /// <summary>The island theme changed: the frame follows its accent.</summary>
    public void SetAccent(Color accent)
    {
        for (int i = 0; i < _strips.Count; i++)
            _strips[i].Background = new SolidColorBrush(accent);
    }

    private void ShowStrips(Color accent)
    {
        for (int i = 0; i < 8; i++)
        {
            var strip = new Window
            {
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush(accent),
                Opacity = i < 4 ? 0.95 : 0.35,   // core, then glow
                ShowInTaskbar = false,
                ShowActivated = false,
                Topmost = true,
                IsHitTestVisible = false,
                Focusable = false,
                Width = 1,
                Height = 1,
                Left = -100,
                Top = -100,
            };
            strip.SourceInitialized += (_, _) =>
            {
                // clicks pass through onto whatever is under the frame, and
                // it never takes focus or shows in Alt+Tab
                var h = new WindowInteropHelper(strip).Handle;
                int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
                Native.SetWindowLong(h, Native.GWL_EXSTYLE,
                    ex | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
            };
            strip.Show();
            _strips.Add(strip);
        }
        _stripsShown = true;
    }

    private void OnWinEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (Handle == IntPtr.Zero || idObject != 0) return;   // OBJID_WINDOW only
        if (ev == EVENT_OBJECT_DESTROY && hwnd == Handle)
        {
            Unpin(restore: false);   // the window is gone: nothing to restore
            Released?.Invoke();
        }
        else if (ev == EVENT_OBJECT_LOCATIONCHANGE && hwnd == Handle)
        {
            PlaceStrips(force: false);
        }
        else if (ev == EVENT_SYSTEM_FOREGROUND)
        {
            // something else came forward: lift the frame back over the pinned
            // window (once per foreground change, not on a timer)
            RaiseStrips();
        }
    }

    private void SafetyTick()
    {
        if (Handle == IntPtr.Zero) return;
        if (!Native.IsWindow(Handle))
        {
            Unpin(restore: false);
            Released?.Invoke();
            return;
        }
        // some apps strip the topmost flag: put it back only when it is gone
        if ((Native.GetWindowLong(Handle, Native.GWL_EXSTYLE) & WS_EX_TOPMOST) == 0)
            SetWindowPos(Handle, HwndTopmost, 0, 0, 0, 0,
                SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        PlaceStrips(force: false);
    }

    /// <summary>The window's visible bounds (DWM frame, without the invisible resize border).</summary>
    private bool VisibleRect(out PinFrameGeometry.Rect rect)
    {
        rect = default;
        if (DwmGetWindowAttribute(Handle, 9, out var r, Marshal.SizeOf<Native.RECT>()) != 0
            && !Native.GetWindowRect(Handle, out r))
            return false;
        rect = new PinFrameGeometry.Rect(r.Left, r.Top, r.Right, r.Bottom);
        return rect.Width > 0 && rect.Height > 0;
    }

    private void PlaceStrips(bool force)
    {
        if (Handle == IntPtr.Zero || _strips.Count == 0) return;
        if (Native.IsIconic(Handle))
        {
            if (_stripsShown)
            {
                foreach (var strip in _strips) strip.Hide();
                _stripsShown = false;
                _hasRect = false;
            }
            return;
        }
        if (!VisibleRect(out var rect)) return;
        if (!force && _hasRect && _stripsShown && rect == _lastRect) return;   // nothing moved: touch nothing
        _lastRect = rect;
        _hasRect = true;

        var monitor = new PinFrameGeometry.Rect(int.MinValue / 2, int.MinValue / 2, int.MaxValue / 2, int.MaxValue / 2);
        var mon = Native.MonitorFromWindow(Handle, 2);   // MONITOR_DEFAULTTONEAREST
        var mi = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
        if (mon != IntPtr.Zero && Native.GetMonitorInfo(mon, ref mi))
            monitor = new PinFrameGeometry.Rect(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom);

        var strips = PinFrameGeometry.Strips(rect, monitor);
        for (int i = 0; i < _strips.Count && i < strips.Length; i++)
        {
            var s = strips[i];
            var hwnd = new WindowInteropHelper(_strips[i]).Handle;
            SetWindowPos(hwnd, HwndTopmost, s.Left, s.Top, s.Width, s.Height,
                SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_SHOWWINDOW);
        }
        _stripsShown = true;
    }

    private void RaiseStrips()
    {
        if (!_stripsShown) return;
        foreach (var strip in _strips)
        {
            var hwnd = new WindowInteropHelper(strip).Handle;
            SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0,
                SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        }
    }
}
