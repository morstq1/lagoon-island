using System.Windows;
using System.Windows.Media;

namespace Lagoon.Views;

/// <summary>
/// The New Year mode drawn over the island, everything in code: a garland of coloured bulbs
/// along the pill's edge (a hanging string along the top when the island is open), snow that
/// settles on the folded pill and sheds when it is clicked or shaken, frost in the corners,
/// and fireworks. It never takes clicks. <see cref="Step"/> moves it; with
/// <see cref="Reduced"/> (static island, light graphics, low battery) it is a still picture —
/// the caller then runs no timer at all, except briefly for fireworks.
/// </summary>
public sealed class NewYearView : FrameworkElement
{
    /// <summary>The island is folded (or a toast): garland all round and the snow cap. Open: a string on top.</summary>
    public bool Compact { get; set; } = true;
    /// <summary>Still picture: no twinkle, the cap already settled, fewer firework sparks.</summary>
    public bool Reduced { get; set; }
    /// <summary>The island's corner radius right now, so the garland follows its outline.</summary>
    public double Radius { get; set; } = 18;
    /// <summary>Attached to the screen edge: the top is flat, snow and bulbs keep to the sides and bottom.</summary>
    public bool Docked { get; set; }
    /// <summary>The «Зима» theme scene already draws a garland: this layer then adds only frost and fireworks.</summary>
    public bool SuppressGarland { get; set; }

    private double _t;
    private double _cap;                 // settled snow, 0..1 of the full cap
    private readonly Random _rnd = new(31);

    private sealed class Spark
    {
        public double X, Y, Vx, Vy, Life, MaxLife, Size;
        public Color Color;
        public bool Snow;
    }

    private readonly List<Spark> _sparks = [];
    private double _fireworksLeft;       // seconds of salvos still to launch
    private double _nextSalvo;

    /// <summary>Fireworks are flying (the caller keeps a faster timer while this holds).</summary>
    public bool Busy => _sparks.Count > 0 || _fireworksLeft > 0;

    /// <summary>A click or a shake: the settled snow sheds off the pill and falls past it.</summary>
    public void Shake(double strength)
    {
        if (_cap < 0.08) return;
        double w = ActualWidth;
        int n = Reduced ? 10 : (int)(26 * strength) + 8;
        for (int i = 0; i < n; i++)
            _sparks.Add(new Spark
            {
                Snow = true,
                X = 6 + _rnd.NextDouble() * Math.Max(10, w - 12),
                Y = 1 + _rnd.NextDouble() * 4,
                Vx = (_rnd.NextDouble() - 0.5) * 46 * strength,
                Vy = 6 + _rnd.NextDouble() * 26,
                Life = 0, MaxLife = 0.9 + _rnd.NextDouble() * 0.7,
                Size = 0.9 + _rnd.NextDouble() * 1.8,
                Color = Colors.White,
            });
        _cap *= 1 - 0.8 * Math.Clamp(strength, 0, 1);
        InvalidateVisual();
    }

    /// <summary>Salvos for a few seconds (1 January at midnight, or the button in Settings).</summary>
    public void Fireworks(double seconds = 7)
    {
        _fireworksLeft = Math.Max(_fireworksLeft, seconds);
        _nextSalvo = 0;
        InvalidateVisual();
    }

    /// <summary>Advance by dt seconds. Called by the caller's timer only while something moves.</summary>
    public void Step(double dt)
    {
        dt = Math.Clamp(dt, 0, 0.1);
        _t += dt;
        // snow settles slowly: the full cap takes about ten minutes of quiet
        if (Compact && !Reduced) _cap = Math.Min(1, _cap + dt / 600);

        if (_fireworksLeft > 0)
        {
            _fireworksLeft -= dt;
            _nextSalvo -= dt;
            if (_nextSalvo <= 0 && ActualWidth > 40)
            {
                _nextSalvo = 0.55 + _rnd.NextDouble() * 0.6;
                Launch();
            }
        }
        for (int i = _sparks.Count - 1; i >= 0; i--)
        {
            var s = _sparks[i];
            s.Life += dt;
            if (s.Life >= s.MaxLife) { _sparks.RemoveAt(i); continue; }
            s.Vy += (s.Snow ? 130 : 95) * dt;                    // gravity; snow flutters down slower
            if (s.Snow) s.Vx += Math.Sin(_t * 6 + s.Y * 0.2) * 26 * dt;
            else { s.Vx *= 1 - 1.6 * dt; s.Vy *= 1 - 0.7 * dt; } // sparks drag in the air
            s.X += s.Vx * dt;
            s.Y += s.Vy * dt;
        }
        InvalidateVisual();
    }

    private void Launch()
    {
        double w = ActualWidth, h = ActualHeight;
        double cx = w * (0.18 + _rnd.NextDouble() * 0.64);
        double cy = Compact ? h * 0.5 : h * (0.16 + _rnd.NextDouble() * 0.3);
        var color = BulbColors[_rnd.Next(BulbColors.Length)];
        int n = Reduced ? 22 : 42;
        double reach = Compact ? 15 : 46 + _rnd.NextDouble() * 30;
        for (int i = 0; i < n; i++)
        {
            double a = i * Math.PI * 2 / n + _rnd.NextDouble() * 0.16;
            double v = reach * (0.55 + _rnd.NextDouble() * 0.5);
            _sparks.Add(new Spark
            {
                X = cx, Y = cy,
                Vx = Math.Cos(a) * v, Vy = Math.Sin(a) * v - 8,
                Life = 0, MaxLife = 0.75 + _rnd.NextDouble() * 0.55,
                Size = 1.1 + _rnd.NextDouble() * 1.3,
                Color = i % 5 == 4 ? Colors.White : color,
            });
        }
    }

    // ------------------------------------------------------------------ drawing

    private static readonly Color[] BulbColors =
    [
        Color.FromRgb(0xFF, 0x45, 0x3A), Color.FromRgb(0xFF, 0xD6, 0x0A), Color.FromRgb(0x30, 0xD1, 0x58),
        Color.FromRgb(0x0A, 0x84, 0xFF), Color.FromRgb(0xBF, 0x5A, 0xF2), Color.FromRgb(0xFF, 0x9F, 0x0A),
    ];
    private static readonly Pen Wire = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)), 0.8));
    private static readonly Point[] Corners = [new(0, 0), new(1, 0), new(0, 1), new(1, 1)];
    private static readonly (double At, double Side)[] Branches = [(0.45, 0.7), (0.7, -0.7)];
    private static readonly Brush IceSparkle = Frozen(new SolidColorBrush(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF)));
    private static readonly Brush SnowSparkle = Frozen(new SolidColorBrush(Color.FromArgb(0xD9, 0xFF, 0xFF, 0xFF)));
    private (double Width, double Height, double Radius, bool Compact, bool Docked) _frostKey;
    private DrawingGroup? _frost;
    private static readonly Brush SnowBrush = Frozen(new LinearGradientBrush(
        Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF), Color.FromArgb(0xC8, 0xE8, 0xF1, 0xFA), 90));

    private static T Frozen<T>(T freezable) where T : Freezable { freezable.Freeze(); return freezable; }

    private double Twinkle(int i) => Reduced ? 0.85 : 0.62 + 0.38 * Math.Sin(_t * 2.6 + i * 1.71);

    private void Bulb(DrawingContext dc, Point p, int i, double r)
    {
        var c = BulbColors[i % BulbColors.Length];
        double glow = Twinkle(i);
        // a soft halo, then the bulb itself with a bright heart
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(0x30 * glow), c.R, c.G, c.B)), null, p, r * 1.9, r * 1.9);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(0xD9 + 0x26 * glow), c.R, c.G, c.B)), null, p, r, r * 1.18);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(0xB0 * glow), 0xFF, 0xFF, 0xFF)), null,
            new Point(p.X - r * 0.3, p.Y - r * 0.4), r * 0.34, r * 0.34);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 24 || h < 12) return;
        double r = Math.Clamp(Radius, 2, Math.Min(w, h) / 2);

        // everything is clipped to the island's rounded outline: bulbs, frost and snow
        // never stick out past the edge with ragged corners
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), r, r));
        DrawFrost(dc, w, h, r);
        if (Compact) DrawCap(dc, w);
        if (!SuppressGarland)
        {
            if (Compact) DrawGarlandRound(dc, w, h, r);
            else DrawGarlandString(dc, w);
        }

        foreach (var s in _sparks)
        {
            double fade = 1 - s.Life / s.MaxLife;
            byte a = (byte)(255 * (s.Snow ? Math.Min(1, fade * 1.6) : fade));
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(a, s.Color.R, s.Color.G, s.Color.B)), null,
                new Point(s.X, s.Y), s.Size, s.Size);
        }
        dc.Pop();
    }

    /// <summary>
    /// Frost creeping in from the corners and along the rim: a pale bloom, crystal needles
    /// fanning out of each corner, and a soft frozen edge line just inside the outline.
    /// Stronger than a hint, but it stays at the very edge — text and tabs are never covered.
    /// </summary>
    private void DrawFrost(DrawingContext dc, double w, double h, double r)
    {
        var key = (w, h, r, Compact, Docked);
        if (_frost == null || _frostKey != key)
        {
            var frost = new DrawingGroup();
            using (var frame = frost.Open()) DrawStaticFrost(frame, w, h, r);
            frost.Freeze();
            _frost = frost;
            _frostKey = key;
        }
        dc.DrawDrawing(_frost);

        foreach (var corner in Corners)
        {
            double fx = corner.X, fy = corner.Y;
            if (Docked && fy == 0) continue;
            double cx = fx * w, cy = fy * h, sx = fx == 0 ? 1 : -1, sy = fy == 0 ? 1 : -1;
            for (int i = 0; i < 6; i++)
            {
                double px = cx + sx * (3 + (i * 37 % 13)), py = cy + sy * (2.5 + (i * 23 % 9));
                if (Compact && py > h - 2) continue;
                double tw = Reduced ? 0.65 : 0.35 + 0.65 * Math.Abs(Math.Sin(_t * 1.6 + i * 1.9 + fx * 3 + fy * 5));
                dc.PushOpacity(tw);
                dc.DrawEllipse(IceSparkle, null, new Point(px, py), 0.85, 0.85);
                dc.Pop();
            }
        }
    }

    private void DrawStaticFrost(DrawingContext dc, double w, double h, double r)
    {
        var rim = new RectangleGeometry(new Rect(1.2, 1.2, w - 2.4, h - 2.4),
            Math.Max(1, r - 1.2), Math.Max(1, r - 1.2));
        dc.DrawGeometry(null,
            new Pen(new SolidColorBrush(Color.FromArgb(0x2E, 0xDF, 0xF2, 0xFF)), 5.5), rim);
        dc.DrawGeometry(null,
            new Pen(new SolidColorBrush(Color.FromArgb(0x59, 0xE8, 0xF4, 0xFF)), 1.6), rim);
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF)), 0.8);
        var penSoft = new Pen(new SolidColorBrush(Color.FromArgb(0x59, 0xFF, 0xFF, 0xFF)), 0.6);

        foreach (var corner in Corners)
        {
            double fx = corner.X, fy = corner.Y;
            if (Docked && fy == 0) continue;
            var bloom = new RadialGradientBrush(Color.FromArgb(0x4D, 0xE8, 0xF4, 0xFF), Color.FromArgb(0, 0xE8, 0xF4, 0xFF))
            { Center = corner, GradientOrigin = corner, RadiusX = Compact ? 0.26 : 0.12, RadiusY = Compact ? 1.25 : 0.26 };
            dc.DrawRectangle(bloom, null, new Rect(0, 0, w, h));
            double cx = fx * w, cy = fy * h, sx = fx == 0 ? 1 : -1, sy = fy == 0 ? 1 : -1;
            for (int i = 0; i < 7; i++)
            {
                double a = (i / 6.0) * Math.PI / 2;
                double len = (Compact ? 11 : 13) * (0.6 + 0.4 * Math.Sin(i * 2.3 + 0.7));
                var end = new Point(cx + sx * Math.Cos(a) * len, cy + sy * Math.Sin(a) * len);
                dc.DrawLine(pen, new Point(cx + sx * 1.5, cy + sy * 1.5), end);
                foreach (var (at, side) in Branches)
                {
                    var mid = new Point(cx + sx * Math.Cos(a) * len * at, cy + sy * Math.Sin(a) * len * at);
                    dc.DrawLine(penSoft, mid,
                        new Point(mid.X + sx * Math.Cos(a + side) * len * 0.28,
                                  mid.Y + sy * Math.Sin(a + side) * len * 0.28));
                }
            }
        }
    }

    /// <summary>The settled snow on top of the folded pill: a wavy white cap, thicker in the middle.</summary>
    private void DrawCap(DrawingContext dc, double w)
    {
        double cap = (Reduced ? 0.72 : _cap) * 5.2;
        if (cap < 0.4 || Docked) return;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(-2, -2), true, true);
            c.LineTo(new Point(w + 2, -2), true, false);
            for (double x = w + 2; x >= -2; x -= 6)
            {
                double edge = Math.Sin(Math.PI * Math.Clamp(x / w, 0, 1));            // thin at the ends
                double y = cap * (0.35 + 0.65 * edge) + Math.Sin(x * 0.16) * 0.7 + Math.Sin(x * 0.045 + 2) * 0.8;
                c.LineTo(new Point(x, Math.Max(0.6, y)), true, false);
            }
        }
        g.Freeze();
        dc.DrawGeometry(SnowBrush, null, g);
        // sparkles in the snow
        for (int i = 0; i < 9; i++)
        {
            double x = w * (0.1 + i * 0.1) + Math.Sin(i * 7.3) * 5;
            double tw = Reduced ? 0.7 : 0.4 + 0.6 * Math.Abs(Math.Sin(_t * 1.8 + i * 2.1));
            dc.PushOpacity(tw);
            dc.DrawEllipse(SnowSparkle, null, new Point(x, 1.6 + (i % 3) * 1.1), 0.8, 0.8);
            dc.Pop();
        }
    }

    /// <summary>Points along the pill's outline, inset a little, evenly spaced.</summary>
    private List<Point> Perimeter(double w, double h, double r, double inset, double spacing)
    {
        double x0 = inset, y0 = inset, x1 = w - inset, y1 = h - inset;
        double rr = Math.Max(1, r - inset);
        var pts = new List<Point>();
        void Line(Point a, Point b)
        {
            double len = (b - a).Length;
            int n = Math.Max(1, (int)(len / spacing));
            for (int i = 0; i < n; i++) pts.Add(a + (b - a) * (i / (double)n));
        }
        void Arc(Point centre, double fromDeg)
        {
            int n = Math.Max(2, (int)(rr * Math.PI / 2 / spacing));
            for (int i = 0; i < n; i++)
            {
                double a = (fromDeg + 90.0 * i / n) * Math.PI / 180;
                pts.Add(new Point(centre.X + rr * Math.Cos(a), centre.Y + rr * Math.Sin(a)));
            }
        }
        if (!Docked) Line(new Point(x0 + rr, y0), new Point(x1 - rr, y0));
        Arc(new Point(x1 - rr, y0 + rr), -90);
        Line(new Point(x1, y0 + rr), new Point(x1, y1 - rr));
        Arc(new Point(x1 - rr, y1 - rr), 0);
        Line(new Point(x1 - rr, y1), new Point(x0 + rr, y1));
        Arc(new Point(x0 + rr, y1 - rr), 90);
        Line(new Point(x0, y1 - rr), new Point(x0, y0 + rr));
        Arc(new Point(x0 + rr, y0 + rr), 180);
        return pts;
    }

    private void DrawGarlandRound(DrawingContext dc, double w, double h, double r)
    {
        var pts = Perimeter(w, h, r, 5.2, 16);
        if (pts.Count < 4) return;
        var wire = new StreamGeometry();
        using (var c = wire.Open())
        {
            c.BeginFigure(pts[0], false, true);
            foreach (var p in pts.Skip(1)) c.LineTo(p, true, false);
        }
        wire.Freeze();
        dc.DrawGeometry(null, Wire, wire);
        for (int i = 0; i < pts.Count; i++) Bulb(dc, pts[i], i, 1.55);
    }

    /// <summary>The open island: a garland string sagging along the top edge, bulbs hanging from it.</summary>
    private void DrawGarlandString(DrawingContext dc, double w)
    {
        double x0 = 18, x1 = w - 18;
        if (x1 - x0 < 60) return;
        int spans = Math.Max(2, (int)((x1 - x0) / 150));
        var wire = new StreamGeometry();
        var bulbs = new List<Point>();
        using (var c = wire.Open())
        {
            c.BeginFigure(new Point(x0, 2.5), false, false);
            for (int s = 0; s < spans; s++)
            {
                double a = x0 + (x1 - x0) * s / spans, b = x0 + (x1 - x0) * (s + 1) / spans;
                for (int i = 1; i <= 16; i++)
                {
                    double t = i / 16.0, x = a + (b - a) * t;
                    double y = 2.5 + Math.Sin(t * Math.PI) * 3;
                    c.LineTo(new Point(x, y), true, false);
                    if (i % 2 == 0 && i < 16) bulbs.Add(new Point(x, y + 2.6));
                }
            }
        }
        wire.Freeze();
        dc.DrawGeometry(null, Wire, wire);
        var drop = new Pen(new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)), 0.7);
        for (int i = 0; i < bulbs.Count; i++)
        {
            dc.DrawLine(drop, new Point(bulbs[i].X, bulbs[i].Y - 2.6), bulbs[i]);
            Bulb(dc, bulbs[i], i, 1.3);
        }
    }
}

/// <summary>
/// A flash of the island's edge in an app's colour when its notification arrives: a bright rim
/// along the real outline that fades in under a second. Drawn clipped to the outline, so only
/// the inner half of the line shows — the flash is part of the island, not a halo around it.
/// </summary>
public sealed class EdgeFlashView : FrameworkElement
{
    /// <summary>The island's real outline right now (kept glued by the caller, like the season scene's).</summary>
    public Geometry? Outline { get; set; }

    private Color _color = Colors.White;
    private double _strength;   // the peak at the flash, easing to 0
    private double _peak = 1;
    private DateTime _at;

    public bool Flashing => _strength > 0.01;

    public void Flash(Color color, bool gentle = false)
    {
        _color = color;
        _peak = _strength = gentle ? 0.55 : 1;
        _at = DateTime.UtcNow;
        InvalidateVisual();
    }

    /// <summary>Advance the fade; false when it is over and the caller can stop its timer.</summary>
    public bool Step()
    {
        if (!Flashing) return false;
        double age = (DateTime.UtcNow - _at).TotalSeconds;
        double left = Math.Max(0, 1 - age / 0.9);
        _strength = _peak * left * left;   // ease out: bright at once, then a soft tail
        InvalidateVisual();
        return Flashing;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!Flashing || Outline == null) return;
        var glow = new Pen(new SolidColorBrush(Color.FromArgb((byte)(0x59 * _strength), _color.R, _color.G, _color.B)), 7);
        var rim = new Pen(new SolidColorBrush(Color.FromArgb((byte)(0xF2 * _strength), _color.R, _color.G, _color.B)), 2.6);
        dc.DrawGeometry(null, glow, Outline);
        dc.DrawGeometry(null, rim, Outline);
    }
}
