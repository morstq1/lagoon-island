using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Lagoon.Services;
using Path = System.IO.Path;

namespace LagoonLauncher;

/// <summary>
/// The launcher dresses like the island: it reads the island's look from the shared
/// settings.json (dark/light, island colour, accent, season scene, New Year mode),
/// recolours its own tokens in place, and — while the island's New Year mode is on —
/// wears the same garland, falling snow and frost rim. The "Зима" scene adds the
/// deep-blue night and the moon. A watcher on settings.json picks changes up live.
/// </summary>
public static class ThemeSync
{
    public static bool NewYearEffective(string mode, DateTime now) => NewYear.Effective(mode, now);

    public static Color? Parse(string hex)
    {
        hex = hex.Trim().TrimStart('#');
        try
        {
            if (hex.Length == 6)
                return Color.FromRgb(Convert.ToByte(hex[..2], 16),
                    Convert.ToByte(hex[2..4], 16), Convert.ToByte(hex[4..6], 16));
            if (hex.Length == 8)
                return Color.FromArgb(Convert.ToByte(hex[..2], 16), Convert.ToByte(hex[2..4], 16),
                    Convert.ToByte(hex[4..6], 16), Convert.ToByte(hex[6..8], 16));
        }
        catch (FormatException) { }
        return null;
    }

    internal static Color Blend(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    /// <summary>Recolours the app tokens from the island look; returns what the overlay should wear.</summary>
    public static (bool NewYear, bool Winter, Color Bg) Apply(SharedData.IslandLook look)
    {
        var res = Application.Current.Resources;
        bool winter = look.Scene == "winter" || look.ThemeId == "winter";
        var baseColor = Parse(look.IslandColor) ?? Colors.Black;
        if (winter) baseColor = Parse("#0B1D38")!.Value;
        var accent = Parse(look.AccentColor) ?? Parse("#30D158")!.Value;
        bool dark = look.Dark || winter;

        void Set(string key, Color c)
        {
            // XAML-declared brushes arrive frozen; App unfreezes them at startup,
            // but never trust that — a frozen brush here must not kill the app.
            if (res[key] is SolidColorBrush brush && !brush.IsFrozen) brush.Color = c;
            else res[key] = new SolidColorBrush(c);
        }

        var surfaceTop = dark ? Blend(baseColor, Colors.White, 0.10) : Blend(baseColor, Colors.White, 0.92);
        var surfaceMid = dark ? Blend(baseColor, Colors.Black, 0.35) : Blend(baseColor, Colors.White, 0.96);
        var surfaceBot = dark ? Blend(baseColor, Colors.Black, 0.72) : Colors.White;
        if (res["IslandSurface"] is LinearGradientBrush grad && !grad.IsFrozen
            && grad.GradientStops.Count >= 3)
        {
            grad.GradientStops[0].Color = surfaceTop;
            grad.GradientStops[1].Color = surfaceMid;
            grad.GradientStops[2].Color = surfaceBot;
        }
        else
        {
            res["IslandSurface"] = new LinearGradientBrush(surfaceTop, surfaceBot, 90);
        }
        Set("IslandBg", surfaceBot);
        Set("TileBg", dark ? Blend(baseColor, Colors.White, 0.09) : Blend(baseColor, Colors.White, 0.88));
        Set("TileBgHover", dark ? Blend(baseColor, Colors.White, 0.15) : Blend(baseColor, Colors.White, 0.80));
        Set("Fg", dark ? Colors.White : Color.FromRgb(0x1C, 0x1C, 0x1E));
        Set("Fg2", dark ? Color.FromRgb(0xA1, 0xA1, 0xA6) : Color.FromRgb(0x5A, 0x5A, 0x60));
        Set("Fg3", dark ? Color.FromRgb(0xB0, 0xB0, 0xB8) : Color.FromRgb(0x54, 0x54, 0x5D));
        Set("PlayBg", dark ? Colors.White : Color.FromRgb(0x1C, 0x1C, 0x1E));
        Set("PlayFg", dark ? Colors.Black : Colors.White);
        Set("Accent", accent);
        Set("GlassRim", Color.FromArgb(dark ? (byte)0x2E : (byte)0x33,
            dark ? (byte)0xFF : (byte)0x00, dark ? (byte)0xFF : (byte)0x00, dark ? (byte)0xFF : (byte)0x00));
        Set("TileStroke", Color.FromArgb(dark ? (byte)0x1A : (byte)0x22,
            dark ? (byte)0xFF : (byte)0x00, dark ? (byte)0xFF : (byte)0x00, dark ? (byte)0xFF : (byte)0x00));
        Set("ChipBg", Color.FromArgb(dark ? (byte)0x26 : (byte)0x18,
            dark ? (byte)0xFF : (byte)0x00, dark ? (byte)0xFF : (byte)0x00, dark ? (byte)0xFF : (byte)0x00));
        return (NewYearEffective(look.NewYearMode, DateTime.Now), winter, surfaceMid);
    }

    /// <summary>Watches the shared file, coalescing bursts and atomic rename events.</summary>
    public static IDisposable? Watch(Action onChanged)
    {
        try { return new SettingsWatch(onChanged); }
        catch (Exception ex)
        {
            Log.Write("launcher: theme watch " + ex.GetType().Name);
            return null; // periodic reconciliation in MainWindow remains available
        }
    }

    private sealed class SettingsWatch : IDisposable
    {
        private readonly FileSystemWatcher _watcher;
        private readonly DispatcherTimer _timer;
        private readonly Dispatcher _dispatcher = Application.Current.Dispatcher;
        private volatile bool _disposed;

        internal SettingsWatch(Action changed)
        {
            var dir = Path.GetDirectoryName(SharedData.FilePath)!;
            Directory.CreateDirectory(dir);
            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
            _timer.Tick += (_, _) => { _timer.Stop(); if (!_disposed) changed(); };
            _watcher = new FileSystemWatcher(dir, "settings.json")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            };
            _watcher.Changed += (_, _) => Bump();
            _watcher.Created += (_, _) => Bump();
            _watcher.Renamed += (_, _) => Bump();
            _watcher.Deleted += (_, _) => Bump();
            _watcher.Error += (_, _) => Bump();
            _watcher.EnableRaisingEvents = true;
        }

        private void Bump()
        {
            if (_disposed || _dispatcher.HasShutdownStarted) return;
            _ = _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (_disposed) return;
                _timer.Stop(); _timer.Start();
            }));
        }

        public void Dispose()
        {
            _disposed = true;
            _watcher.Dispose();
            _timer.Stop();
        }
    }
}

/// <summary>
/// The festive layer over the window, never in the way of clicks: a garland of small
/// bulbs sagging along the top edge, light snow, a frost rim with corner crystals,
/// and for the winter scene a crescent moon with stars. Snow uses a bounded number of flakes on a
/// 50 ms timer, paused while the window is hidden, minimized or reduced motion is enabled.
/// </summary>
public sealed class ThemeOverlay : Canvas
{
    private readonly List<(TranslateTransform Offset, double Speed, double Drift, double Phase)> _snow = [];
    private readonly List<Ellipse> _bulbs = [];
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly Random _rng = new(20261215);
    private bool _newYear, _winter, _minimized, _animate = true;
    private Color _bg = Colors.Black;
    private double _t;

    private static readonly Color[] BulbColors =
    [
        Color.FromRgb(0xFF, 0x45, 0x3A), Color.FromRgb(0xFF, 0xD6, 0x0A),
        Color.FromRgb(0x30, 0xD1, 0x58), Color.FromRgb(0x0A, 0x84, 0xFF),
        Color.FromRgb(0xBF, 0x5A, 0xF2), Color.FromRgb(0xFF, 0x9F, 0x0A),
    ];

    public ThemeOverlay()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        _timer.Tick += (_, _) => Step();
        SizeChanged += (_, _) => Rebuild();
        IsVisibleChanged += (_, _) => UpdateTimer();
        Loaded += (_, _) => UpdateTimer();
        Unloaded += (_, _) => _timer.Stop();
    }

    public void SetLook(bool newYear, bool winter, Color bg, bool animate)
    {
        if (_newYear == newYear && _winter == winter && _bg == bg && _animate == animate) return;
        _newYear = newYear;
        _winter = winter;
        _bg = bg;
        _animate = animate;
        Rebuild();
        UpdateTimer();
    }

    public void SetMinimized(bool minimized)
    {
        _minimized = minimized;
        UpdateTimer();
    }

    private bool Active => _newYear || _winter;

    private void UpdateTimer()
    {
        if (Active && _animate && !_minimized && IsLoaded && IsVisible && ActualWidth >= 50 && ActualHeight >= 50) _timer.Start();
        else _timer.Stop();
    }

    private void Rebuild()
    {
        Children.Clear();
        _snow.Clear();
        _bulbs.Clear();
        double w = ActualWidth, h = ActualHeight;
        if (!Active || w < 50 || h < 50) { UpdateTimer(); return; }

        if (_winter) DrawMoonAndStars(w);
        if (_newYear) DrawGarland(w);
        DrawFrost(w, h);

        int flakes = _animate ? (_newYear ? 70 : 46) : 0;
        for (int i = 0; i < flakes; i++)
        {
            double r = 1.1 + _rng.NextDouble() * 2.1;
            var flake = new Ellipse
            {
                Width = r * 2, Height = r * 2,
                Fill = new SolidColorBrush(Color.FromArgb((byte)(90 + _rng.Next(120)), 255, 255, 255)),
            };
            var offset = new TranslateTransform(_rng.NextDouble() * w, _rng.NextDouble() * h);
            flake.RenderTransform = offset;
            Children.Add(flake);
            _snow.Add((offset, 14 + _rng.NextDouble() * 26, 4 + _rng.NextDouble() * 9, _rng.NextDouble() * 6.28));
        }
        UpdateTimer();
    }

    private void DrawMoonAndStars(double w)
    {
        for (int i = 0; i < 42; i++)
        {
            double r = 0.7 + _rng.NextDouble() * 1.1;
            var star = new Ellipse
            {
                Width = r * 2, Height = r * 2,
                Fill = new SolidColorBrush(Color.FromArgb((byte)(70 + _rng.Next(130)), 220, 232, 255)),
            };
            SetLeft(star, _rng.NextDouble() * w);
            SetTop(star, _rng.NextDouble() * 150);
            Children.Add(star);
        }
        // crescent: a pale disc with a background-coloured disc over its shoulder
        var moon = new Ellipse { Width = 34, Height = 34, Fill = new SolidColorBrush(Color.FromRgb(0xF5, 0xE9, 0xC8)) };
        SetLeft(moon, w - 92); SetTop(moon, 58);
        Children.Add(moon);
        var bite = new Ellipse { Width = 30, Height = 30, Fill = new SolidColorBrush(_bg) };
        SetLeft(bite, w - 80); SetTop(bite, 52);
        Children.Add(bite);
    }

    private void DrawGarland(double w)
    {
        // sagging swags along the top edge, small bulbs like the island's garland
        int swags = Math.Max(3, (int)(w / 190));
        double swagW = w / swags;
        for (int s = 0; s < swags; s++)
        {
            var wire = new Polyline
            {
                Stroke = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
                StrokeThickness = 1,
            };
            int bulbs = 9;
            for (int i = 0; i <= bulbs; i++)
            {
                double x = s * swagW + swagW * i / bulbs;
                double y = 5 + Math.Sin(Math.PI * i / bulbs) * 13;
                wire.Points.Add(new Point(x, y));
                if (i == 0 || i == bulbs) continue;
                var color = BulbColors[(s * bulbs + i) % BulbColors.Length];
                var glow = new Ellipse
                {
                    Width = 11, Height = 11,
                    Fill = new RadialGradientBrush(
                        Color.FromArgb(0x55, color.R, color.G, color.B),
                        Color.FromArgb(0x00, color.R, color.G, color.B)),
                };
                SetLeft(glow, x - 5.5); SetTop(glow, y - 2);
                Children.Add(glow);
                var bulb = new Ellipse { Width = 5, Height = 6.4, Fill = new SolidColorBrush(color) };
                SetLeft(bulb, x - 2.5); SetTop(bulb, y + 0.5);
                Children.Add(bulb);
                _bulbs.Add(bulb);
            }
            Children.Add(wire);
        }
    }

    private void DrawFrost(double w, double h)
    {
        // soft frost rim inside the window contour, crystals in the corners
        var rim = new Border
        {
            Width = w - 2, Height = h - 2, CornerRadius = new CornerRadius(15),
            BorderThickness = new Thickness(5),
            BorderBrush = new LinearGradientBrush(
                Color.FromArgb(0x59, 0xC9, 0xE6, 0xFF), Color.FromArgb(0x14, 0xC9, 0xE6, 0xFF), 90),
        };
        SetLeft(rim, 1); SetTop(rim, 1);
        Children.Add(rim);

        foreach (var (cx, cy, dx, dy) in new[]
                 { (4.0, 4.0, 1, 1), (w - 4, 4.0, -1, 1), (4.0, h - 4, 1, -1), (w - 4, h - 4, -1, -1) })
        {
            for (int i = 0; i < 7; i++)
            {
                double len = 12 + _rng.NextDouble() * 30;
                double ang = (i / 6.0) * Math.PI / 2;
                var needle = new Line
                {
                    X1 = cx, Y1 = cy,
                    X2 = cx + dx * Math.Cos(ang) * len,
                    Y2 = cy + dy * Math.Sin(ang) * len,
                    Stroke = new SolidColorBrush(Color.FromArgb(0x73, 0xD8, 0xEE, 0xFF)),
                    StrokeThickness = 1.1,
                };
                Children.Add(needle);
            }
        }
    }

    private void Step()
    {
        if (!Active || !_animate || _minimized || ActualHeight < 50) return;
        const double dt = 0.05;
        _t += dt;
        double h = ActualHeight, w = ActualWidth;
        foreach (var (offset, speed, drift, phase) in _snow)
        {
            double y = offset.Y + speed * dt;
            if (y > h + 4) { y = -4; offset.X = _rng.NextDouble() * w; }
            offset.Y = y;
            offset.X += Math.Sin(_t * 1.4 + phase) * drift * dt;
        }
        for (int i = 0; i < _bulbs.Count; i++)
            _bulbs[i].Opacity = 0.72 + 0.28 * Math.Sin(_t * 2.2 + i * 0.9);
    }
}
