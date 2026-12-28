using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Lagoon.Services;

/// <summary>
/// Reading mode: everything except the active window is dimmed by four
/// click-through strips around it (the same trick as the pin frame).
/// They follow the foreground window by polling it twice a second on X11;
/// on Wayland other windows are invisible to us, so nothing is dimmed.
/// The island itself is never dimmed: its window counts as "active" too.
/// </summary>
public sealed class ReadingMode : IDisposable
{
    private readonly List<Window> _strips = [];
    private readonly IntPtr _island;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    public bool IsOn { get; private set; }
    public double Dim { get; set; } = 0.55;

    public ReadingMode(IntPtr island)
    {
        _island = island;
        _timer.Tick += (_, _) => Layout();
    }

    public void Toggle() { if (IsOn) Stop(); else Start(); }

    public void Start()
    {
        if (IsOn) return;
        IsOn = true;
        for (int i = 0; i < 4; i++)
            _strips.Add(StripWindow.Create(Color.FromArgb((byte)(Dim * 255), 0, 0, 0), 1));
        _timer.Start();
        Layout();
    }

    public void Stop()
    {
        IsOn = false;
        _timer.Stop();
        foreach (var w in _strips) w.Close();
        _strips.Clear();
    }

    public void RefreshDim()
    {
        foreach (var w in _strips)
            w.Background = new SolidColorBrush(Color.FromArgb((byte)(Dim * 255), 0, 0, 0));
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
        var fg = Native.GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == _island || !Native.GetWindowRect(fg, out var rc))
        {
            foreach (var w in _strips) StripWindow.Place(w, -100, -100, 0, 0);
            return;
        }
        var active = new Rect(rc.Left, rc.Top, rc.Right - rc.Left, rc.Bottom - rc.Top);
        var vs = Monitors.VirtualScreen();
        var screen = new Rect(vs.X, vs.Y, vs.Width, vs.Height);
        var rects = Strips(screen, active);
        for (int i = 0; i < 4; i++)
            StripWindow.Place(_strips[i], (int)rects[i].X, (int)rects[i].Y,
                (int)Math.Max(0, rects[i].Width), (int)Math.Max(0, rects[i].Height));
    }

    public void Dispose() => Stop();
}
