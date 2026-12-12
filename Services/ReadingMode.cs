using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Lagoon.Services;

/// <summary>
/// Reading mode: everything except the active window is dimmed by four
/// click-through strips around it (the same trick as the pin frame).
/// They follow the window through WinEvent hooks - no polling, no lag.
/// The island itself is never dimmed: its window counts as "active" too.
/// </summary>
public sealed class ReadingMode : IDisposable
{
    private readonly List<Window> _strips = [];
    private readonly IntPtr _island;
    private WinEventProc? _proc;
    private readonly List<IntPtr> _hooks = [];
    public bool IsOn { get; private set; }
    public double Dim { get; set; } = 0.55;

    public ReadingMode(IntPtr island) => _island = island;

    public void Toggle() { if (IsOn) Stop(); else Start(); }

    public void Start()
    {
        if (IsOn) return;
        IsOn = true;
        for (int i = 0; i < 4; i++)
        {
            var w = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true,
                Background = new SolidColorBrush(Color.FromArgb((byte)(Dim * 255), 0, 0, 0)),
                ShowInTaskbar = false, Topmost = true, Focusable = false,
                Width = 10, Height = 10, Left = -100, Top = -100,
            };
            w.SourceInitialized += (_, _) =>
            {
                var hwnd = new WindowInteropHelper(w).Handle;
                int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
                SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
            };
            w.Show();
            _strips.Add(w);
        }
        _proc = OnWinEvent;
        foreach (uint ev in new[] { EVENT_SYSTEM_FOREGROUND, EVENT_OBJECT_LOCATIONCHANGE })
        {
            var hook = SetWinEventHook(ev, ev, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT);
            if (hook != IntPtr.Zero) _hooks.Add(hook);
        }
        Layout();
    }

    public void Stop()
    {
        IsOn = false;
        foreach (var hook in _hooks) UnhookWinEvent(hook);
        _hooks.Clear();
        foreach (var w in _strips) w.Close();
        _strips.Clear();
    }

    public void RefreshDim()
    {
        foreach (var w in _strips)
            w.Background = new SolidColorBrush(Color.FromArgb((byte)(Dim * 255), 0, 0, 0));
    }

    private void OnWinEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (!IsOn) return;
        // location changes fire for every window; only the foreground one matters
        if (ev == EVENT_OBJECT_LOCATIONCHANGE && hwnd != GetForegroundWindow()) return;
        Application.Current?.Dispatcher.BeginInvoke(Layout);
    }

    /// <summary>Four strips: above, below, left, right of the active window, across the whole virtual screen.</summary>
    public static Rect[] Strips(Rect screen, Rect active)
    {
        double x = Math.Clamp(active.Left, screen.Left, screen.Right);
        double y = Math.Clamp(active.Top, screen.Top, screen.Bottom);
        double r = Math.Clamp(active.Right, screen.Left, screen.Right);
        double b = Math.Clamp(active.Bottom, screen.Top, screen.Bottom);
        return
        [
            new Rect(screen.Left, screen.Top, screen.Width, Math.Max(0, y - screen.Top)),
            new Rect(screen.Left, b, screen.Width, Math.Max(0, screen.Bottom - b)),
            new Rect(screen.Left, y, Math.Max(0, x - screen.Left), Math.Max(0, b - y)),
            new Rect(r, y, Math.Max(0, screen.Right - r), Math.Max(0, b - y)),
        ];
    }

    private void Layout()
    {
        if (!IsOn || _strips.Count < 4) return;
        var fg = GetForegroundWindow();
        Rect active;
        if (fg == IntPtr.Zero || fg == _island || !GetWindowRect(fg, out var rc))
        {
            // island itself is active (or nothing is): dim nothing
            foreach (var w in _strips) { w.Width = 0; w.Height = 0; }
            return;
        }
        active = new Rect(rc.Left, rc.Top, rc.Right - rc.Left, rc.Bottom - rc.Top);
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        // window rects are in physical pixels, WPF positions in DIPs
        var source = PresentationSource.FromVisual(_strips[0]);
        double scale = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1;
        active = new Rect(active.Left * scale, active.Top * scale, active.Width * scale, active.Height * scale);
        var rects = Strips(screen, active);
        for (int i = 0; i < 4; i++)
        {
            var w = _strips[i];
            w.Left = rects[i].Left; w.Top = rects[i].Top;
            w.Width = Math.Max(0, rects[i].Width); w.Height = Math.Max(0, rects[i].Height);
        }
    }

    public void Dispose() => Stop();

    private delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003, EVENT_OBJECT_LOCATIONCHANGE = 0x800B, WINEVENT_OUTOFCONTEXT = 0;
    private const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
}
