using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace Lagoon.Views;

/// <summary>
/// Animated season scenes inside the island (Settings › Appearance › Themes): spring flowers and falling
/// petals, a summer beach with a wind-blown umbrella, a cosy winter window with snow and candle light, and
/// autumn leaves. Everything is drawn in code, kept to the edges so the island's text stays readable, and
/// only a few dozen shapes a frame. <see cref="Step"/> moves it; with light graphics it is drawn once, still.
/// </summary>
public sealed class SeasonView : FrameworkElement
{
    public static readonly string[] Kinds = ["liquid", "spring", "summer", "autumn", "winter"];

    private string _kind = "";
    public string Kind
    {
        get => _kind;
        set { if (_kind == value) return; _kind = value; Reset(); InvalidateVisual(); }
    }

    /// <summary>The island is folded: a quieter scene (no flowers or umbrella over the pill's text).</summary>
    public bool Compact { get; set; }
    /// <summary>Keep the top string away from navigation, including its closing transition.</summary>
    public bool SuppressGarland { get; set; }
    /// <summary>Light theme: liquid glass's edge is brighter there.</summary>
    public bool Light { get; set; }

    /// <summary>The island's real outline right now (it bulges towards the cursor, grows ears when docked): the glass's rim light follows it.</summary>
    public Geometry? Outline { get; set; }

    private sealed class Bit
    {
        /// <summary>X is a fraction of the width (the island keeps changing width), Y is in pixels.</summary>
        public double X, Y, Vx, Vy, Size, Angle, Spin, Phase, Hue;
        public bool Resting;
    }

    private readonly List<Bit> _bits = [];
    private readonly Random _rnd = new(7);
    private double _t;

    // summer: the umbrella's state (planted, swaying, blown away, coming back)
    private double _gustAt = 7, _umbFly = -1, _umbX, _umbY, _umbAngle;

    private void Reset()
    {
        _bits.Clear();
        _t = 0;
        _gustAt = 6 + _rnd.NextDouble() * 4;
        _umbFly = -1;
        int n = _kind switch { "winter" => 46, "spring" => 18, "autumn" => 16, _ => 0 };
        for (int i = 0; i < n; i++) _bits.Add(NewBit(true));
    }

    private Bit NewBit(bool anywhere)
    {
        double h = Math.Max(Bounds.Height, 36);
        var b = new Bit
        {
            X = _rnd.NextDouble(),
            Y = anywhere ? _rnd.NextDouble() * h : -8 - _rnd.NextDouble() * 20,
            Phase = _rnd.NextDouble() * 6.28,
            Angle = _rnd.NextDouble() * 360,
            Spin = (_rnd.NextDouble() - 0.5) * 160,
            Hue = _rnd.NextDouble(),
        };
        switch (_kind)
        {
            case "winter":
                b.Size = 0.8 + _rnd.NextDouble() * 1.9;          // near flakes are bigger and faster
                b.Vy = 9 + b.Size * 9;
                b.Vx = -3 - _rnd.NextDouble() * 4;
                break;
            case "spring":
                b.Size = 3 + _rnd.NextDouble() * 2.5;
                b.Vy = 11 + _rnd.NextDouble() * 9;
                b.Vx = 8 + _rnd.NextDouble() * 10;
                break;
            case "autumn":
                b.Size = 4.5 + _rnd.NextDouble() * 3.5;
                b.Vy = 10 + _rnd.NextDouble() * 10;
                b.Vx = -4 + _rnd.NextDouble() * 8;
                break;
        }
        return b;
    }

    /// <summary>Advance the scene by dt seconds (called ~30 times a second while it's visible).</summary>
    public void Step(double dt)
    {
        if (_kind.Length == 0) return;
        dt = Math.Min(dt, 0.1);
        _t += dt;
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 2 || h < 2) return;
        double floor = h - (Compact ? 1 : 4);
        for (int i = 0; i < _bits.Count; i++)
        {
            var b = _bits[i];
            if (b.Resting)
            {
                // an autumn leaf on the ground stays a while, then makes room
                b.Phase += dt;
                if (b.Phase > 9) _bits[i] = NewBit(false);
                continue;
            }
            double sway = Math.Sin(_t * (_kind == "winter" ? 1.3 : 1.8) + b.Phase);
            b.X += (b.Vx + sway * (_kind == "winter" ? 6 : 14)) * dt / w;
            b.Y += b.Vy * dt * (_kind == "autumn" ? 0.75 + 0.35 * Math.Abs(sway) : 1);
            b.Angle += b.Spin * dt * (0.6 + 0.4 * sway);
            if (_kind == "autumn" && !Compact && b.Y > floor - 3 && _rnd.NextDouble() < 0.5) { b.Y = floor - 2 - _rnd.NextDouble() * 3; b.Resting = true; b.Phase = 0; continue; }
            if (b.Y > h + 8 || b.X < -0.06 || b.X > 1.06) _bits[i] = NewBit(false);
        }

        if (_kind == "summer" && !Compact)
        {
            if (_umbFly < 0 && _t > _gustAt) { _umbFly = 0; }
            if (_umbFly >= 0)
            {
                _umbFly += dt;
                if (_umbFly > 6.5) { _umbFly = -1; _gustAt = _t + 9 + _rnd.NextDouble() * 6; }
            }
        }
        InvalidateVisual();
    }

    // ------------------------------------------------------------------ drawing

    private static SolidColorBrush B(byte a, byte r, byte g, byte b2) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b2)); x.Freeze(); return x; }
    private static Pen P(Brush b, double t) { var p = new Pen(b, t) { LineCap = PenLineCap.Round }; p.Freeze(); return p; }

    public override void Render(DrawingContext dc)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 2 || h < 2 || _kind.Length == 0) return;
        if (_bits.Count == 0 && _kind is "winter" or "spring" or "autumn") Reset();
        switch (_kind)
        {
            case "spring": DrawSpring(dc, w, h); break;
            case "summer": DrawSummer(dc, w, h); break;
            case "autumn": DrawAutumn(dc, w, h); break;
            case "winter": DrawWinter(dc, w, h); break;
            case "liquid": DrawLiquid(dc, w, h); break;
        }
    }

    // ---- spring: flowers peeking from the bottom edge, petals drifting down

    private static readonly SolidColorBrush[] PetalColors =
        [B(0xE6, 0xFF, 0xB7, 0xD5), B(0xE6, 0xFF, 0xD6, 0xE7), B(0xDD, 0xFF, 0x8F, 0xBF), B(0xE6, 0xFF, 0xFF, 0xFF)];
    private static readonly SolidColorBrush[] FlowerColors =
        [B(0xFF, 0xFF, 0x7E, 0xB6), B(0xFF, 0xFF, 0xD1, 0x5C), B(0xFF, 0xB3, 0x9D, 0xFF), B(0xFF, 0xFF, 0xFF, 0xFF), B(0xFF, 0xFF, 0x9F, 0x6B)];
    private static readonly Pen Stem = P(B(0xFF, 0x5F, 0xB8, 0x6A), 1.6);
    private static readonly SolidColorBrush Leaf = B(0xFF, 0x4C, 0xA8, 0x5A);
    private static readonly SolidColorBrush FlowerHeart = B(0xFF, 0xFF, 0xD8, 0x4D);

    private void DrawSpring(DrawingContext dc, double w, double h)
    {
        // a soft green glow along the bottom: the meadow
        var meadow = WpfBrush.Linear(Color.FromArgb(0, 0x40, 0xA0, 0x50), Color.FromArgb(0x55, 0x40, 0xA0, 0x50), 90);
        dc.DrawRectangle(meadow, null, new Rect(0, h * (Compact ? 0.55 : 0.78), w, h * (Compact ? 0.45 : 0.22)));

        if (!Compact)
        {
            // flowers at both ends of the bottom edge (the middle is where the island's buttons are)
            double[] xs = [0.035, 0.075, 0.115, 0.16, 0.84, 0.885, 0.925, 0.965];
            for (int i = 0; i < xs.Length; i++)
            {
                double x = xs[i] * w, stem = 13 + (i * 7 % 5) * 3.2;
                double sway = Math.Sin(_t * 1.6 + i * 1.3) * 2.2;
                var top = new Point(x + sway, h - stem);
                dc.DrawLine(Stem, new Point(x, h + 2), top);
                // a leaf on the stem
                var leaf = new EllipseGeometry(new Point(x + (i % 2 == 0 ? 3 : -3) + sway * 0.4, h - stem * 0.4), 3.2, 1.5);
                dc.PushTransform(new RotateTransform(i % 2 == 0 ? -35 : 35, x, h - stem * 0.4));
                dc.DrawGeometry(Leaf, null, leaf);
                dc.Pop();
                var c = FlowerColors[i % FlowerColors.Length];
                double r = 3.2 + (i % 3) * 0.6;
                for (int k = 0; k < 5; k++)
                {
                    double a = k * Math.PI * 2 / 5 + _t * 0.15 + i;
                    dc.DrawEllipse(c, null, new Point(top.X + Math.Cos(a) * r, top.Y + Math.Sin(a) * r), r * 0.85, r * 0.85);
                }
                dc.DrawEllipse(FlowerHeart, null, top, r * 0.6, r * 0.6);
            }
        }
        int limit = Compact ? 7 : _bits.Count;
        for (int i = 0; i < limit && i < _bits.Count; i++)
        {
            var b = _bits[i];
            double px = b.X * w;
            dc.PushTransform(new RotateTransform(b.Angle, px, b.Y));
            dc.DrawEllipse(PetalColors[(int)(b.Hue * PetalColors.Length) % PetalColors.Length], null, new Point(px, b.Y), b.Size, b.Size * 0.55);
            dc.Pop();
        }
    }

    // ---- summer: the sea and the beach along the bottom, a sun, an umbrella the wind takes away

    private static readonly SolidColorBrush Sand = B(0xFF, 0xE8, 0xC9, 0x8A);
    private static readonly SolidColorBrush SandDark = B(0xFF, 0xD4, 0xAE, 0x6A);
    private static readonly SolidColorBrush Foam = B(0xD0, 0xFF, 0xFF, 0xFF);
    private static readonly SolidColorBrush UmbRed = B(0xFF, 0xFF, 0x4D, 0x4D);
    private static readonly SolidColorBrush UmbWhite = B(0xFF, 0xFF, 0xF4, 0xE8);
    private static readonly Pen Pole = P(B(0xFF, 0xF2, 0xE6, 0xD0), 1.4);

    private void DrawSummer(DrawingContext dc, double w, double h)
    {
        double seaTop = Compact ? h - 7 : h - 26, sandTop = Compact ? h - 2.5 : h - 11;
        // the sun, low over the water on the left
        if (!Compact)
        {
            var glow = WpfBrush.Radial(Color.FromArgb(0x70, 0xFF, 0xC8, 0x5A), Color.FromArgb(0, 0xFF, 0xC8, 0x5A));
            dc.DrawEllipse(glow, null, new Point(w * 0.2, seaTop - 4), 46, 30);
            dc.DrawEllipse(B(0xFF, 0xFF, 0xD2, 0x6B), null, new Point(w * 0.2, seaTop - 3), 9, 9);
        }
        // the sea: two layers of waves
        for (int layer = 0; layer < 2; layer++)
        {
            double amp = Compact ? 1.2 : 2.2 - layer * 0.6, y0 = seaTop + layer * (Compact ? 2 : 6);
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(0, h + 2), true, true);
                for (double x = 0; x <= w + 6; x += 6)
                    c.LineTo(new Point(x, y0 + Math.Sin(x * 0.045 + _t * (1.6 + layer * 0.7) + layer * 2) * amp), true, true);
                c.LineTo(new Point(w + 6, h + 2), true, true);
            }
            g.Freeze();
            var sea = WpfBrush.Linear(layer == 0 ? Color.FromArgb(0xE0, 0x2E, 0xA8, 0xD8) : Color.FromArgb(0xF0, 0x16, 0x7F, 0xB8), Color.FromArgb(0xF0, 0x0B, 0x4F, 0x86), 90);
            dc.DrawGeometry(sea, null, g);
            // foam on the crest
            if (!Compact && layer == 1)
                for (int k = 0; k < 7; k++)
                {
                    double fx = ((k * 0.17 + _t * 0.03) % 1.0) * w;
                    dc.DrawEllipse(Foam, null, new Point(fx, y0 + Math.Sin(fx * 0.045 + _t * 2.3 + 2) * amp - 0.5), 5, 0.9);
                }
        }
        // the beach: a sandy shore from the right
        if (!Compact)
        {
            var shore = new StreamGeometry();
            using (var c = shore.Open())
            {
                c.BeginFigure(new Point(w * 0.5, h + 2), true, true);
                c.BezierTo(new Point(w * 0.62, sandTop + 2), new Point(w * 0.75, sandTop - 3), new Point(w + 2, sandTop - 4), true, true);
                c.LineTo(new Point(w + 2, h + 2), true, true);
            }
            shore.Freeze();
            dc.DrawGeometry(Sand, null, shore);
            for (int k = 0; k < 9; k++) dc.DrawEllipse(SandDark, null, new Point(w * (0.66 + k * 0.035), h - 3 - (k % 3) * 2), 0.9, 0.9);
            DrawUmbrella(dc, w, h, sandTop);
        }
        else
        {
            dc.DrawRectangle(Sand, null, new Rect(w * 0.7, sandTop, w * 0.3, h - sandTop + 1));
        }
    }

    private void DrawUmbrella(DrawingContext dc, double w, double h, double sandTop)
    {
        double baseX = w * 0.86, baseY = sandTop + 2;
        double sway = Math.Sin(_t * 1.7) * 4 + Math.Sin(_t * 3.1) * 1.5;   // the breeze
        double x = baseX, y = baseY, angle = sway, alpha = 1;
        if (_umbFly >= 0)
        {
            double f = _umbFly;
            if (f < 0.8) angle = sway - 22 * (f / 0.8) + Math.Sin(f * 30) * 3;            // the gust leans it over
            else if (f < 3.8)
            {
                // lifted and carried off to the left, tumbling
                double p = (f - 0.8) / 3.0;
                x = baseX - p * (w * 0.95);
                y = baseY - Math.Sin(p * Math.PI) * 26 - p * 6;
                angle = -22 - p * 340;
                alpha = p > 0.8 ? (1 - p) / 0.2 : 1;
            }
            else if (f < 4.6) alpha = 0;                                                  // gone…
            else
            {
                // …and a new one drops in and wobbles into the sand
                double p = Math.Min(1, (f - 4.6) / 0.7);
                y = baseY - (1 - p) * 40;
                angle = Math.Sin(p * 12) * (1 - p) * 18;
                alpha = p * 1.5;
            }
        }
        _umbX = x; _umbY = y; _umbAngle = angle;
        if (alpha <= 0.01) return;
        dc.PushOpacityCompat(Math.Min(1, alpha));
        dc.PushTransform(new RotateTransform(angle, x, y));
        double poleH = 30, r = 15;
        dc.DrawLine(Pole, new Point(x, y), new Point(x, y - poleH));
        // the canopy: a dome of red and white segments
        var cx = x; var cy = y - poleH + 1;
        for (int k = 0; k < 4; k++)
        {
            double a0 = Math.PI + k * Math.PI / 4, a1 = Math.PI + (k + 1) * Math.PI / 4;
            var seg = new StreamGeometry();
            using (var c = seg.Open())
            {
                c.BeginFigure(new Point(cx, cy), true, true);
                c.LineTo(new Point(cx + Math.Cos(a0) * r, cy + Math.Sin(a0) * r * 0.75), true, true);
                c.ArcTo(new Point(cx + Math.Cos(a1) * r, cy + Math.Sin(a1) * r * 0.75), new Size(r, r * 0.75), 0, false, SweepDirection.Clockwise, true, true);
            }
            seg.Freeze();
            dc.DrawGeometry(k % 2 == 0 ? UmbRed : UmbWhite, null, seg);
        }
        dc.DrawEllipse(UmbRed, null, new Point(cx, cy - r * 0.75), 1.4, 1.4);
        dc.Pop();
        dc.Pop();
    }

    // ---- autumn: coloured leaves falling and settling, a warm glow, a cup of tea

    private static readonly SolidColorBrush[] LeafColors =
        [B(0xF0, 0xFF, 0x8A, 0x3D), B(0xF0, 0xE8, 0x45, 0x2C), B(0xF0, 0xFF, 0xC1, 0x3B), B(0xF0, 0xB8, 0x6B, 0x2E), B(0xF0, 0xD9, 0x5D, 0x1E)];
    private static readonly Pen LeafVein = P(B(0x70, 0x5A, 0x2A, 0x10), 0.6);
    private static readonly SolidColorBrush Cup = B(0xFF, 0xF4, 0xE9, 0xDA);
    private static readonly SolidColorBrush Tea = B(0xFF, 0x9A, 0x4E, 0x1C);
    private static readonly Pen CupHandle = P(Cup, 1.4);
    private static readonly Pen Steam = P(B(0x80, 0xFF, 0xFF, 0xFF), 1.1);
    private static Geometry? _leaf;

    private static Geometry LeafShape()
    {
        if (_leaf != null) return _leaf;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(-1, 0), true, true);
            c.BezierTo(new Point(-0.4, -0.75), new Point(0.5, -0.6), new Point(1, 0), true, true);
            c.BezierTo(new Point(0.5, 0.6), new Point(-0.4, 0.75), new Point(-1, 0), true, true);
        }
        g.Freeze();
        return _leaf = g;
    }

    private void DrawLeaf(DrawingContext dc, double x, double y, double size, double angle, double hue)
    {
        dc.PushTransform(new TranslateTransform(x, y));
        dc.PushTransform(new RotateTransform(angle));
        dc.PushTransform(new ScaleTransform(size, size * (0.75 + 0.25 * Math.Abs(Math.Cos(angle * 0.05)))));   // tumbling: seen from the side now and then
        dc.DrawGeometry(LeafColors[(int)(hue * LeafColors.Length) % LeafColors.Length], null, LeafShape());
        dc.Pop();
        dc.DrawLine(LeafVein, new Point(-size * 0.8 * Math.Cos(0), 0), new Point(size * 0.8, 0));
        dc.Pop();
        dc.Pop();
    }

    private void DrawAutumn(DrawingContext dc, double w, double h)
    {
        // cosy: warm light rising from the bottom
        var warm = WpfBrush.Radial(Color.FromArgb(0x55, 0xFF, 0x8A, 0x3D), Color.FromArgb(0, 0xFF, 0x8A, 0x3D));
        warm.Center = new RelativePoint(0.5, 1.1, RelativeUnit.Relative);
        warm.GradientOrigin = new RelativePoint(0.5, 1.1, RelativeUnit.Relative);
        warm.RadiusX = new RelativeScalar(0.7, RelativeUnit.Relative);
        warm.RadiusY = new RelativeScalar(Compact ? 1.2 : 0.55, RelativeUnit.Relative);
        dc.DrawRectangle(warm, null, new Rect(0, 0, w, h));
        if (!Compact)
        {
            // a cup of tea in the corner, steaming
            double cx = w - 26, cy = h - 6;
            dc.DrawRoundedRectangle(Cup, null, new Rect(cx - 7, cy - 10, 14, 10), 2.5, 2.5);
            dc.DrawRectangle(Tea, null, new Rect(cx - 5.5, cy - 9, 11, 2));
            dc.DrawEllipse(null, CupHandle, new Point(cx + 8, cy - 5.5), 2.6, 3);
            for (int k = 0; k < 2; k++)
            {
                var s = new StreamGeometry();
                double ph = _t * 1.4 + k * 1.7, sx = cx - 2 + k * 4;
                using (var c = s.Open())
                {
                    c.BeginFigure(new Point(sx, cy - 12), false, false);
                    for (int j = 1; j <= 6; j++) c.LineTo(new Point(sx + Math.Sin(ph + j * 0.9) * 1.8, cy - 12 - j * 2.2), true, true);
                }
                s.Freeze();
                dc.PushOpacityCompat(0.5 + 0.3 * Math.Sin(ph));
                dc.DrawGeometry(null, Steam, s);
                dc.Pop();
            }
        }
        int limit = Compact ? 6 : _bits.Count;
        for (int i = 0; i < limit && i < _bits.Count; i++)
        {
            var b = _bits[i];
            DrawLeaf(dc, b.X * w, b.Y, Compact ? b.Size * 0.7 : b.Size, b.Angle, b.Hue);
        }
    }

    // ---- winter: the basic «Зима» theme from morstq's picture — a dark-blue night inside the
    // island, falling snow, a crescent moon, the silhouette of a house with a warm window and
    // fir trees along the bottom, a garland string along the top and a frosty frame on the rim.
    // Everything hugs the edges so the island's text stays readable; with light graphics the
    // caller draws it once, still.

    private static readonly SolidColorBrush Flake = B(0xF0, 0xFF, 0xFF, 0xFF);
    private static readonly SolidColorBrush Silhouette = B(0xA6, 0x06, 0x12, 0x24);
    private static readonly SolidColorBrush SnowGround = B(0x8C, 0xDC, 0xEB, 0xFF);
    private static readonly SolidColorBrush WarmWindow = B(0xFF, 0xFF, 0xC9, 0x5A);
    private static readonly SolidColorBrush MoonBrush = B(0xFF, 0xF6, 0xEC, 0xC8);
    private static readonly Color[] GarlandColors =
    [
        Color.FromRgb(0xFF, 0x45, 0x3A), Color.FromRgb(0xFF, 0xD6, 0x0A), Color.FromRgb(0x30, 0xD1, 0x58),
        Color.FromRgb(0x0A, 0x84, 0xFF), Color.FromRgb(0xBF, 0x5A, 0xF2), Color.FromRgb(0xFF, 0x9F, 0x0A),
    ];

    private void DrawWinter(DrawingContext dc, double w, double h)
    {
        // night sky: deep blue at the top, a little lighter towards the snow
        var sky = WpfBrush.Linear(
            Color.FromArgb(0xD9, 0x07, 0x16, 0x30), Color.FromArgb(0xC4, 0x14, 0x36, 0x63), 90);
        dc.DrawRectangle(sky, null, new Rect(0, 0, w, h));

        // a few quiet stars
        for (int i = 0; i < (Compact ? 7 : 13); i++)
        {
            double sx = ((i * 137) % 97) / 97.0 * w, sy = 6 + ((i * 53) % 41) / 41.0 * Math.Min(h * 0.45, 90);
            double tw = 0.35 + 0.4 * Math.Abs(Math.Sin(_t * 1.3 + i * 2.2));
            dc.PushOpacityCompat(tw);
            dc.DrawEllipse(Flake, null, new Point(sx, sy), 0.8, 0.8);
            dc.Pop();
        }

        // crescent moon, top right, clear of the tab row's middle
        double mr = Compact ? 5.5 : 8.5, mx = w - mr - (Compact ? 14 : 30), my = mr + (Compact ? 5 : 16);
        var halo = WpfBrush.Radial(Color.FromArgb(0x55, 0xF6, 0xEC, 0xC8), Color.FromArgb(0, 0xF6, 0xEC, 0xC8));
        dc.DrawEllipse(halo, null, new Point(mx, my), mr * 2.6, mr * 2.6);
        dc.DrawEllipse(MoonBrush, null, new Point(mx, my), mr, mr);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0xFF, 0x0B, 0x1E, 0x3A)), null,
            new Point(mx + mr * 0.45, my - mr * 0.28), mr * 0.86, mr * 0.86);

        // garland string along the top edge, small bulbs in the top padding
        double gx0 = 16, gx1 = w - 16;
        if (!SuppressGarland && gx1 - gx0 > 60)
        {
            int spans = Math.Max(2, (int)((gx1 - gx0) / 150));
            var wire = new StreamGeometry();
            var bulbs = new List<Point>();
            using (var c = wire.Open())
            {
                c.BeginFigure(new Point(gx0, 2.5), false, false);
                for (int sp = 0; sp < spans; sp++)
                {
                    double a = gx0 + (gx1 - gx0) * sp / spans, b = gx0 + (gx1 - gx0) * (sp + 1) / spans;
                    for (int i = 1; i <= 16; i++)
                    {
                        double t = i / 16.0, x = a + (b - a) * t;
                        double y = 2.5 + Math.Sin(t * Math.PI) * (Compact ? 3.5 : 3);
                        c.LineTo(new Point(x, y), true, false);
                        if (i % 2 == 0 && i < 16) bulbs.Add(new Point(x, y + 2.6));
                    }
                }
            }
            wire.Freeze();
            dc.DrawGeometry(null, P(B(0x66, 0xFF, 0xFF, 0xFF), 0.7), wire);
            for (int i = 0; i < bulbs.Count; i++)
            {
                var col = GarlandColors[i % GarlandColors.Length];
                double glow = 0.65 + 0.35 * Math.Sin(_t * 2.6 + i * 1.71);
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(0x30 * glow), col.R, col.G, col.B)),
                    null, bulbs[i], Compact ? 2.9 : 2.1, Compact ? 2.9 : 2.1);
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0xE6, col.R, col.G, col.B)),
                    null, bulbs[i], Compact ? 1.5 : 1.2, Compact ? 1.75 : 1.4);
            }
        }

        // falling snow
        int limit = Compact ? 16 : _bits.Count;
        if (!Compact) dc.PushOpacityCompat(0.55);
        for (int i = 0; i < limit && i < _bits.Count; i++)
        {
            var b = _bits[i];
            dc.DrawEllipse(Flake, null, new Point(b.X * w, b.Y), b.Size * (Compact ? 0.8 : 0.75), b.Size * (Compact ? 0.8 : 0.75));
        }
        if (!Compact) dc.Pop();

        if (!Compact)
        {
            // a low snowy drift along the very bottom, silhouettes small in the corners and
            // translucent: the last tile's text sits above them and stays readable
            double ground = Math.Min(18, h * 0.04);
            var drift = new StreamGeometry();
            using (var c = drift.Open())
            {
                c.BeginFigure(new Point(0, h + 1), true, true);
                for (double x = 0; x <= w + 8; x += 8)
                    c.LineTo(new Point(x, h - ground + Math.Sin(x * 0.02 + 1) * 3 + Math.Sin(x * 0.008) * 2), true, true);
                c.LineTo(new Point(w + 8, h + 1), true, true);
            }
            drift.Freeze();
            dc.DrawGeometry(SnowGround, null, drift);
            dc.PushOpacityCompat(0.6);
            DrawWinterHouse(dc, 27, h - ground + 7, 0.6);
            DrawFir(dc, w - 22, h - ground + 8, 0.66);
            DrawFir(dc, w - 42, h - ground + 9, 0.46);
            dc.Pop();
        }
        else
        {
            // folded pill: a thin snowy line along the bottom edge
            var drift = new StreamGeometry();
            using (var c = drift.Open())
            {
                c.BeginFigure(new Point(0, h + 1), true, true);
                for (double x = 0; x <= w + 8; x += 8)
                    c.LineTo(new Point(x, h - 2.6 - Math.Sin(x * 0.05) * 0.8), true, true);
                c.LineTo(new Point(w + 8, h + 1), true, true);
            }
            drift.Freeze();
            dc.DrawGeometry(SnowGround, null, drift);
        }

        // frosty frame: a soft frozen rim just inside the outline plus corner crystals
        double r = Math.Min(h / 2, 28);
        var rim = new RectangleGeometry(new Rect(1.2, 1.2, w - 2.4, h - 2.4),
            Math.Max(1, r - 1.2), Math.Max(1, r - 1.2));
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(Compact ? (byte)0x33 : (byte)0x1F, 0xC9, 0xE6, 0xFF)), Compact ? 5.5 : 4), rim);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(0x73, 0xE8, 0xF4, 0xFF)), 1.6), rim);
        foreach (var (fx, fy) in new[] { (0.0, 0.0), (1.0, 0.0), (0.0, 1.0), (1.0, 1.0) })
        {
            var frost = WpfBrush.Radial(Color.FromArgb(0x4D, 0xE8, 0xF4, 0xFF), Color.FromArgb(0, 0xE8, 0xF4, 0xFF));
            frost.Center = new RelativePoint(fx, fy, RelativeUnit.Relative);
            frost.GradientOrigin = new RelativePoint(fx, fy, RelativeUnit.Relative);
            frost.RadiusX = new RelativeScalar(Compact ? 0.24 : 0.11, RelativeUnit.Relative);
            frost.RadiusY = new RelativeScalar(Compact ? 1.2 : 0.24, RelativeUnit.Relative);
            dc.DrawRectangle(frost, null, new Rect(0, 0, w, h));
            double cx = fx * w, cy = fy * h, sx = fx == 0 ? 1 : -1, sy = fy == 0 ? 1 : -1;
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF)), 0.8);
            for (int i = 0; i < 6; i++)
            {
                double a = (i / 5.0) * Math.PI / 2;
                double len = (Compact ? 10 : 12) * (0.6 + 0.4 * Math.Sin(i * 2.3 + 0.7));
                dc.DrawLine(pen, new Point(cx + sx * 1.5, cy + sy * 1.5),
                    new Point(cx + sx * Math.Cos(a) * len, cy + sy * Math.Sin(a) * len));
            }
        }
    }

    /// <summary>A little house silhouette with a snowy roof and one warm window; (x, y) is its base centre.</summary>
    private void DrawWinterHouse(DrawingContext dc, double x, double y, double s)
    {
        double bw = 30 * s, bh = 20 * s;
        dc.DrawRectangle(Silhouette, null, new Rect(x - bw / 2, y - bh, bw, bh));
        var roof = new StreamGeometry();
        using (var c = roof.Open())
        {
            c.BeginFigure(new Point(x - bw / 2 - 4 * s, y - bh), true, true);
            c.LineTo(new Point(x, y - bh - 13 * s), true, true);
            c.LineTo(new Point(x + bw / 2 + 4 * s, y - bh), true, true);
        }
        roof.Freeze();
        dc.DrawGeometry(Silhouette, null, roof);
        // snow on the roof
        dc.DrawLine(new Pen(SnowGround, 2.4 * s) { LineCap = PenLineCap.Round },
            new Point(x - bw / 2 - 3 * s, y - bh - 0.5), new Point(x, y - bh - 13 * s));
        dc.DrawLine(new Pen(SnowGround, 2.4 * s) { LineCap = PenLineCap.Round },
            new Point(x, y - bh - 13 * s), new Point(x + bw / 2 + 3 * s, y - bh - 0.5));
        // chimney with a curl of smoke
        dc.DrawRectangle(Silhouette, null, new Rect(x + 7 * s, y - bh - 15 * s, 5 * s, 9 * s));
        double flicker = 0.85 + 0.15 * Math.Sin(_t * 7.3);
        dc.PushOpacityCompat(flicker);
        dc.DrawRoundedRectangle(WarmWindow, null, new Rect(x - 4.5 * s, y - bh + 6 * s, 9 * s, 8 * s), 1.5, 1.5);
        dc.Pop();
        var glow = WpfBrush.Radial(Color.FromArgb(0x66, 0xFF, 0xC9, 0x5A), Color.FromArgb(0, 0xFF, 0xC9, 0x5A));
        dc.DrawEllipse(glow, null, new Point(x, y - bh + 10 * s), 15 * s, 12 * s);
    }

    /// <summary>A fir silhouette: three tiers and a snowy tip; (x, y) is its base centre.</summary>
    private static void DrawFir(DrawingContext dc, double x, double y, double s)
    {
        dc.DrawRectangle(Silhouette, null, new Rect(x - 1.8 * s, y - 6 * s, 3.6 * s, 6 * s));
        for (int tier = 0; tier < 3; tier++)
        {
            double tw = (26 - tier * 6) * s, ty = y - 5 * s - tier * 11 * s;
            var tri = new StreamGeometry();
            using (var c = tri.Open())
            {
                c.BeginFigure(new Point(x - tw / 2, ty), true, true);
                c.LineTo(new Point(x, ty - 15 * s), true, true);
                c.LineTo(new Point(x + tw / 2, ty), true, true);
            }
            tri.Freeze();
            dc.DrawGeometry(Silhouette, null, tri);
        }
        dc.DrawEllipse(SnowGround, null, new Point(x, y - 5 * s - 2 * 11 * s - 14 * s), 2.2 * s, 1.6 * s);
    }

    // ---- liquid glass: colours drifting and blending under the glass, an iridescent rim, a specular sheen

    /// <summary>HSV (hue in degrees) to a colour with this alpha.</summary>
    private static Color Hsv(double hue, double sat, double val, byte alpha)
    {
        hue = ((hue % 360) + 360) % 360;
        double c = val * sat, x = c * (1 - Math.Abs(hue / 60 % 2 - 1)), m = val - c;
        (double r, double g, double b) = hue switch
        {
            < 60 => (c, x, 0.0), < 120 => (x, c, 0.0), < 180 => (0.0, c, x),
            < 240 => (0.0, x, c), < 300 => (x, 0.0, c), _ => (c, 0.0, x),
        };
        return Color.FromArgb(alpha, (byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }

    // the palette the blobs wander through: pink, magenta, violet, blue, cyan (no greens or browns: blends stay clean)
    private static readonly double[] LiquidHues = [335, 300, 265, 225, 192];

    private void DrawLiquid(DrawingContext dc, double w, double h)
    {
        // the glass itself (the bending and the colour fringe) is done on the backdrop picture, see MainWindow.LiquidGlass;
        // here only the light on it: a 1 px ring all round and a brighter specular line along the top, fading down the sides
        double radius = Math.Min(h / 2, 28);
        byte ring = (byte)(Light ? 0x59 : 0x2E), line = (byte)(Light ? 0x8C : 0x4D);
        var edge = new SolidColorBrush(Color.FromArgb(ring, 0xFF, 0xFF, 0xFF));
        var top = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Absolute), EndPoint = new RelativePoint(0, Math.Min(h * 0.6, 30), RelativeUnit.Absolute),
            GradientStops = { new GradientStop(Color.FromArgb(line, 0xFF, 0xFF, 0xFF), 0), new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1) },
        };
        var sheen = WpfBrush.Linear(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 90);
        if (Outline != null)
        {
            // along the outline itself (the view is clipped to it, so the inner half of the line shows):
            // when the island stretches towards the cursor or its corners are made squarer, the rim goes with it
            dc.DrawGeometry(Compact ? sheen : null, new Pen(edge, 2), Outline);
            dc.DrawGeometry(null, new Pen(top, 3), Outline);
            if (!Compact) dc.DrawRectangle(sheen, null, new Rect(0, 0, w, Math.Min(h, 60)));   // open: the sheen stays near the top
            return;
        }
        dc.DrawRoundedRectangle(null, new Pen(edge, 1), new Rect(0.5, 0.5, w - 1, h - 1), radius - 0.5, radius - 0.5);
        dc.DrawRoundedRectangle(null, new Pen(top, 1.4), new Rect(0.8, 0.8, w - 1.6, h - 1.6), radius - 0.8, radius - 0.8);
        // a soft sheen on the upper part of the glass
        dc.DrawRoundedRectangle(sheen, null, new Rect(0, 0, w, Math.Min(h, Compact ? h : 60)), radius, radius);
    }
}
