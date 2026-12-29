using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Lagoon.Services;

namespace Lagoon.Views;

/// <summary>
/// Seasonal snow over the whole desktop (3.1.0): one transparent, click-through,
/// never-activated window across all monitors, flakes drawn in code. Light on the CPU:
/// a capped flake count, ~30 fps (10 in Lite graphics, fewer flakes), and the timer
/// stops entirely while the window is hidden. It never takes a click or the focus.
/// </summary>
public sealed class DesktopSnowWindow : Window
{
    private sealed class Flake
    {
        public double X, Y, R, Fall, Sway, Phase, Alpha;
    }

    private readonly List<Flake> _flakes = [];
    private readonly Random _rng = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render);
    private DateTime _last = DateTime.UtcNow;
    private bool _lite;

    /// <summary>Lite graphics: fewer flakes, a slower clock.</summary>
    public bool Lite
    {
        get => _lite;
        set
        {
            if (_lite == value) return;
            _lite = value;
            _timer.Interval = TimeSpan.FromMilliseconds(_lite ? 100 : 33);
            Seed();
        }
    }

    public DesktopSnowWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        IsHitTestVisible = false;
        Title = "Lagoon snow";
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
        _timer.Interval = TimeSpan.FromMilliseconds(33);
        _timer.Tick += (_, _) => Step();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { _last = DateTime.UtcNow; Seed(); _timer.Start(); }
            else _timer.Stop();
        };
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            // click-through + tool window + never activates: the desktop stays fully usable
            int ex = Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE);
            Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE,
                ex | Native.WS_EX_TOOLWINDOW | 0x00000020 /* WS_EX_TRANSPARENT */ | 0x08000000 /* WS_EX_NOACTIVATE */);
        };
    }

    private void Seed()
    {
        int want = _lite ? 45 : 130;
        double w = Math.Max(100, Width), h = Math.Max(100, Height);
        while (_flakes.Count > want) _flakes.RemoveAt(_flakes.Count - 1);
        while (_flakes.Count < want)
            _flakes.Add(new Flake
            {
                X = _rng.NextDouble() * w,
                Y = _rng.NextDouble() * h,
                R = 1.1 + _rng.NextDouble() * 2.6,
                Fall = 22 + _rng.NextDouble() * 46,
                Sway = 6 + _rng.NextDouble() * 16,
                Phase = _rng.NextDouble() * Math.PI * 2,
                Alpha = 0.35 + _rng.NextDouble() * 0.6,
            });
    }

    private void Step()
    {
        var now = DateTime.UtcNow;
        double dt = Math.Min(0.1, (now - _last).TotalSeconds);
        _last = now;
        double w = Width, h = Height;
        foreach (var f in _flakes)
        {
            f.Y += f.Fall * dt;
            f.Phase += dt * 0.9;
            f.X += Math.Sin(f.Phase) * f.Sway * dt;
            if (f.Y - f.R > h) { f.Y = -f.R; f.X = _rng.NextDouble() * w; }
            if (f.X < -6) f.X = w + 6;
            else if (f.X > w + 6) f.X = -6;
        }
        InvalidateVisual();
    }

    private static readonly Brush[] FlakeBrushes = Enumerable.Range(0, 10).Select(i =>
    {
        var b = new SolidColorBrush(Color.FromArgb((byte)(90 + i * 18), 0xFF, 0xFF, 0xFF));
        b.Freeze();
        return (Brush)b;
    }).ToArray();

    protected override void OnRender(DrawingContext dc)
    {
        foreach (var f in _flakes)
            dc.DrawEllipse(FlakeBrushes[Math.Clamp((int)(f.Alpha * 10), 0, 9)], null, new Point(f.X, f.Y), f.R, f.R);
    }

    /// <summary>Keep the snow out of screenshots/recordings, like the island itself.</summary>
    public void ExcludeFromCapture(bool exclude)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero) Native.SetWindowDisplayAffinity(hwnd, exclude ? Native.WDA_EXCLUDEFROMCAPTURE : 0);
    }
}
