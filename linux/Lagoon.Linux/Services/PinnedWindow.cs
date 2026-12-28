using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Lagoon.Services;

/// <summary>Outcome of a pin attempt; Error is a code when it failed (0 = ok, 1400 = no such window).</summary>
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
            new(coreL, coreT, coreR + Core, coreT + Core),
            new(coreL, coreB, coreR + Core, coreB + Core),
            new(coreL, t, coreL + Core, b),
            new(coreR, t, coreR + Core, b),
            new(glowL, glowT, glowR + Glow, glowT + Glow),
            new(glowL, glowB, glowR + Glow, glowB + Glow),
            new(glowL, coreT, glowL + Glow, coreB + Core),
            new(glowR, coreT, glowR + Glow, coreB + Core),
        ];
    }
}

/// <summary>
/// One window pinned above all the others: _NET_WM_STATE_ABOVE on X11 (wmctrl
/// as a fallback), so clicking elsewhere never covers it, and a click-through
/// frame in the island theme's accent colour hugs it. On Wayland a client
/// cannot raise another app's window — Pin honestly fails there.
/// The frame is eight thin strip windows; a 500 ms safety tick follows moves
/// and re-asserts the above state only when something took it away.
/// </summary>
public sealed class PinnedWindow
{
    private readonly DispatcherTimer _safety = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly List<Window> _strips = [];
    private bool _wasAbove;
    private bool _stripsShown;
    private PinFrameGeometry.Rect _lastRect;
    private bool _hasRect;

    public IntPtr Handle { get; private set; }
    public bool IsPinned => Handle != IntPtr.Zero;
    public string Title => IsPinned ? Native.WindowText(Handle) : "";

    /// <summary>The pin went away by itself (the window closed).</summary>
    public event Action? Released;

    public PinnedWindow() => _safety.Tick += (_, _) => SafetyTick();

    /// <summary>The top-level window a handle belongs to (climb the X11 parent chain).</summary>
    public static IntPtr RootWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return IntPtr.Zero;
        var clients = X11Native.ClientList();
        var cur = hwnd;
        for (int i = 0; i < 32; i++)
        {
            if (clients.Contains(cur)) return cur;
            var parent = X11Native.Parent(cur);
            if (parent == IntPtr.Zero) return cur;
            cur = parent;
        }
        return cur;
    }

    /// <summary>Pin this window (replacing any current pin) and show the accent frame.</summary>
    public PinResult Pin(IntPtr hwnd, Color accent)
    {
        hwnd = RootWindow(hwnd);
        if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd)) return PinResult.Fail(1400);
        if (!X11Native.Available) return PinResult.Fail(50);   // Wayland: not ours to raise
        if (Handle == hwnd) { SetAccent(accent); return PinResult.Success; }
        Unpin(restore: true);
        _wasAbove = X11Native.IsAbove(hwnd);
        X11Native.SetState(hwnd, "_NET_WM_STATE_ABOVE", true);
        if (!X11Native.IsAbove(hwnd) && LinuxEnv.Has("wmctrl"))
            LinuxEnv.Run("wmctrl", ["-i", "-r", "0x" + hwnd.ToInt64().ToString("x"), "-b", "add,above"], 4000);
        Handle = hwnd;
        _hasRect = false;
        ShowStrips(accent);
        _safety.Start();
        PlaceStrips(force: true);
        return PinResult.Success;
    }

    /// <summary>Take the pin off; the window keeps its own above state from before the pin.</summary>
    public void Unpin() => Unpin(restore: true);

    private void Unpin(bool restore)
    {
        _safety.Stop();
        if (Handle != IntPtr.Zero && restore && Native.IsWindow(Handle) && !_wasAbove)
            X11Native.SetState(Handle, "_NET_WM_STATE_ABOVE", false);
        Handle = IntPtr.Zero;
        _hasRect = false;
        _stripsShown = false;
        foreach (var strip in _strips) strip.Close();
        _strips.Clear();
    }

    /// <summary>The island theme changed: the frame follows its accent.</summary>
    public void SetAccent(Color accent)
    {
        foreach (var strip in _strips)
            strip.Background = new SolidColorBrush(accent);
    }

    private void ShowStrips(Color accent)
    {
        for (int i = 0; i < 8; i++)
            _strips.Add(StripWindow.Create(accent, i < 4 ? 0.95 : 0.35));
        _stripsShown = true;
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
        if (!X11Native.IsAbove(Handle))
            X11Native.SetState(Handle, "_NET_WM_STATE_ABOVE", true);
        PlaceStrips(force: false);
    }

    private bool VisibleRect(out PinFrameGeometry.Rect rect)
    {
        rect = default;
        if (!Native.GetWindowRect(Handle, out var r)) return false;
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
        if (!force && _hasRect && _stripsShown && rect == _lastRect) return;
        _lastRect = rect;
        _hasRect = true;
        if (!_stripsShown) foreach (var strip in _strips) strip.Show();

        var monitor = new PinFrameGeometry.Rect(int.MinValue / 2, int.MinValue / 2, int.MaxValue / 2, int.MaxValue / 2);
        var mon = Monitors.All().FirstOrDefault(m =>
            rect.Left >= m.Bounds.X && rect.Left < m.Bounds.Right);
        if (mon != null)
            monitor = new PinFrameGeometry.Rect(mon.Bounds.X, mon.Bounds.Y, mon.Bounds.Right, mon.Bounds.Bottom);

        var strips = PinFrameGeometry.Strips(rect, monitor);
        for (int i = 0; i < _strips.Count && i < strips.Length; i++)
        {
            var s = strips[i];
            StripWindow.Place(_strips[i], s.Left, s.Top, s.Width, s.Height);
        }
        _stripsShown = true;
    }
}

/// <summary>One click-through topmost strip window (pin frame, reading-mode dim).</summary>
internal static class StripWindow
{
    public static Window Create(Color color, double opacity)
    {
        var w = new Window
        {
            SystemDecorations = SystemDecorations.None,
            CanResize = false,
            Background = new SolidColorBrush(color),
            Opacity = opacity,
            ShowInTaskbar = false,
            ShowActivated = false,
            Topmost = true,
            IsHitTestVisible = false,
            Focusable = false,
            Width = 1,
            Height = 1,
            Position = new PixelPoint(-100, -100),
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
        };
        w.Opened += (_, _) =>
        {
            var h = w.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (h != IntPtr.Zero)
            {
                X11Native.SetClickThrough(h);
                X11Native.SetState(h, "_NET_WM_STATE_ABOVE", true);
            }
        };
        w.Show();
        return w;
    }

    /// <summary>Place a strip by physical pixels.</summary>
    public static void Place(Window w, int x, int y, int width, int height)
    {
        double scale = Math.Max(0.1, w.RenderScaling);
        w.Position = new PixelPoint(x, y);
        w.Width = Math.Max(0, width / scale);
        w.Height = Math.Max(0, height / scale);
        var h = w.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (h != IntPtr.Zero) X11Native.MoveResize(h, x, y, Math.Max(1, width), Math.Max(1, height));
    }
}
