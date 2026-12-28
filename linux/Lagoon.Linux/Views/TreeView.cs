using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Lagoon.Services;

namespace Lagoon.Views;

/// <summary>
/// The New Year tree of the tree widget, drawn in code: three tiers of branches, a star, a
/// garland of lights winding down it, and ornament slots the user hangs and takes off by
/// clicking them. The widget owns the state (which slots are hung, lights on or off);
/// this view only draws it and says which slot a click landed on.
/// </summary>
public sealed class TreeView : FrameworkElement
{
    /// <summary>Which ornament slots are hung (see <see cref="NewYear.OrnamentSlots"/>).</summary>
    public IReadOnlyCollection<int> Ornaments { get; set; } = [];
    /// <summary>The garland lights are on (they twinkle while <see cref="Step"/> is called).</summary>
    public bool Lights { get; set; } = true;
    /// <summary>Still picture: the lights glow steadily, nothing twinkles.</summary>
    public bool Reduced { get; set; }

    private double _t;

    public void Step(double dt)
    {
        _t += Math.Min(dt, 0.2);
        InvalidateVisual();
    }

    // ornament slots as (x, y) shares of the tree's box, hand-placed over the tiers
    private static readonly (double X, double Y)[] Slots =
    [
        (0.50, 0.16),
        (0.42, 0.27), (0.58, 0.27),
        (0.36, 0.38), (0.50, 0.36), (0.64, 0.38),
        (0.31, 0.50), (0.44, 0.49), (0.57, 0.49), (0.69, 0.50),
        (0.27, 0.63), (0.39, 0.62), (0.51, 0.61), (0.63, 0.62), (0.74, 0.63),
        (0.34, 0.76), (0.50, 0.75), (0.66, 0.76),
    ];

    private static readonly Color[] OrnamentColors =
    [
        Color.FromRgb(0xFF, 0x45, 0x3A), Color.FromRgb(0xFF, 0xD6, 0x0A), Color.FromRgb(0x0A, 0x84, 0xFF),
        Color.FromRgb(0xBF, 0x5A, 0xF2), Color.FromRgb(0xFF, 0x9F, 0x0A), Color.FromRgb(0x64, 0xD2, 0xFF),
    ];

    /// <summary>The tree's box inside the view: centred, with room for the star above and the trunk below.</summary>
    private Rect TreeBox()
    {
        double w = Bounds.Width, h = Bounds.Height;
        double tw = Math.Min(w * 0.92, h * 0.78), th = tw / 0.78;
        if (th > h * 0.96) { th = h * 0.96; tw = th * 0.78; }
        return new Rect((w - tw) / 2, (h - th) / 2, tw, th);
    }

    /// <summary>The ornament slot nearest a point, or -1 when the click missed the tree's decorations.</summary>
    public int SlotAt(Point p)
    {
        var box = TreeBox();
        if (box.Width < 20) return -1;
        double reach = Math.Max(13, box.Width * 0.09);
        int best = -1;
        double bestDist = reach;
        for (int i = 0; i < Slots.Length; i++)
        {
            var c = new Point(box.X + Slots[i].X * box.Width, box.Y + Slots[i].Y * box.Height);
            double d = Math.Sqrt((p.X - c.X) * (p.X - c.X) + (p.Y - c.Y) * (p.Y - c.Y));
            if (d < bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    public override void Render(DrawingContext dc)
    {
        var box = TreeBox();
        if (box.Width < 20 || box.Height < 20) return;
        double cx = box.X + box.Width / 2;

        // a soft glow behind the tree when the lights are on
        if (Lights)
        {
            var glow = WpfBrush.Radial(Color.FromArgb(0x38, 0xFF, 0xC8, 0x5A), Color.FromArgb(0, 0xFF, 0xC8, 0x5A));
            dc.DrawEllipse(glow, null, new Point(cx, box.Y + box.Height * 0.48), box.Width * 0.62, box.Height * 0.52);
        }

        // trunk and stand
        double trunkW = box.Width * 0.09, trunkTop = box.Y + box.Height * 0.84;
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x7A, 0x4A, 0x26)), null,
            new Rect(cx - trunkW / 2, trunkTop, trunkW, box.Height * 0.1));
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0xB0, 0x3A, 0x2E)), null,
            new Rect(cx - box.Width * 0.16, box.Y + box.Height * 0.94, box.Width * 0.32, box.Height * 0.035),
            box.Height * 0.017, box.Height * 0.017);

        // three tiers of branches, darkest at the back of each tier
        (double Top, double Bottom, double Half)[] tiers =
            [(0.06, 0.42, 0.30), (0.30, 0.66, 0.42), (0.54, 0.90, 0.52)];
        foreach (var (top, bottom, half) in tiers)
        {
            double y0 = box.Y + box.Height * top, y1 = box.Y + box.Height * bottom, hw = box.Width * half;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(cx, y0), true, true);
                // the right edge scallops down like layered branches
                for (int i = 1; i <= 4; i++)
                {
                    double t = i / 4.0;
                    var edge = new Point(cx + hw * (0.25 + 0.75 * t), y0 + (y1 - y0) * t);
                    var ctrl = new Point(cx + hw * (0.1 + 0.75 * t), y0 + (y1 - y0) * (t - 0.12));
                    c.QuadraticBezierTo(ctrl, edge, true, false);
                }
                c.LineTo(new Point(cx - hw, y1), true, false);
                for (int i = 3; i >= 0; i--)
                {
                    double t = i / 4.0;
                    var edge = new Point(cx - hw * (0.25 + 0.75 * t), y0 + (y1 - y0) * t);
                    var ctrl = new Point(cx - hw * (0.1 + 0.75 * t), y0 + (y1 - y0) * (t + 0.12));
                    c.QuadraticBezierTo(ctrl, edge, true, false);
                }
            }
            g.Freeze();
            var fill = WpfBrush.Linear(Color.FromRgb(0x1E, 0x7A, 0x3C), Color.FromRgb(0x0E, 0x4D, 0x24), 90);
            dc.DrawGeometry(fill, null, g);
            // snow resting on the tier's lower edge
            var snow = new StreamGeometry();
            using (var c = snow.Open())
            {
                c.BeginFigure(new Point(cx - hw * 0.96, y1 - 1), true, true);
                for (double x = -0.96; x <= 0.96; x += 0.12)
                    c.LineTo(new Point(cx + hw * x, y1 - 1 - Math.Sin((x + 1) * 9) * box.Height * 0.008 - box.Height * 0.012), true, false);
                c.LineTo(new Point(cx + hw * 0.96, y1 + 1), true, false);
                c.LineTo(new Point(cx - hw * 0.96, y1 + 1), true, false);
            }
            snow.Freeze();
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(0xD9, 0xFF, 0xFF, 0xFF)), null, snow);
        }

        if (Lights) DrawGarland(dc, box);
        DrawOrnaments(dc, box);
        DrawStar(dc, new Point(cx, box.Y + box.Height * 0.045), box.Width * 0.085);
    }

    /// <summary>The garland winding down the tree: a sagging wire with coloured bulbs.</summary>
    private void DrawGarland(DrawingContext dc, Rect box)
    {
        double cx = box.X + box.Width / 2;
        var wire = new StreamGeometry();
        var bulbs = new List<Point>();
        using (var c = wire.Open())
        {
            bool started = false;
            for (int row = 0; row < 4; row++)
            {
                double y = box.Y + box.Height * (0.22 + row * 0.17);
                double hw = box.Width * (0.20 + row * 0.085);
                for (int i = 0; i <= 20; i++)
                {
                    double t = i / 20.0;
                    double x = cx - hw + 2 * hw * t;
                    double yy = y + Math.Sin(t * Math.PI) * box.Height * 0.035;
                    if (!started) { c.BeginFigure(new Point(x, yy), false, false); started = true; }
                    else c.LineTo(new Point(x, yy), true, false);
                    if (i % 3 == 1) bulbs.Add(new Point(x, yy + box.Height * 0.016));
                }
            }
        }
        wire.Freeze();
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)), 0.8), wire);
        double r = Math.Max(1.8, box.Width * 0.016);
        for (int i = 0; i < bulbs.Count; i++)
        {
            var color = OrnamentColors[i % OrnamentColors.Length];
            double glow = Reduced ? 0.85 : 0.6 + 0.4 * Math.Sin(_t * 3 + i * 1.93);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(0x42 * glow), color.R, color.G, color.B)), null, bulbs[i], r * 2.7, r * 2.7);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(0xD9 + 0x26 * glow), color.R, color.G, color.B)), null, bulbs[i], r, r * 1.15);
        }
    }

    private void DrawOrnaments(DrawingContext dc, Rect box)
    {
        double r = Math.Max(3.2, box.Width * 0.034);
        for (int i = 0; i < Slots.Length; i++)
        {
            var p = new Point(box.X + Slots[i].X * box.Width, box.Y + Slots[i].Y * box.Height);
            if (!Ornaments.Contains(i))
            {
                // an empty hook: a faint ring where a bauble can be hung
                dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)), 1), p, r * 0.62, r * 0.62);
                continue;
            }
            var color = OrnamentColors[i % OrnamentColors.Length];
            // the string and cap
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF)), 0.8),
                new Point(p.X, p.Y - r - box.Height * 0.02), new Point(p.X, p.Y - r * 0.8));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xD8, 0xB4, 0x4A)), null,
                new Rect(p.X - r * 0.34, p.Y - r * 1.12, r * 0.68, r * 0.36));
            var fill = WpfBrush.Radial(
                Color.FromRgb((byte)Math.Min(255, color.R + 70), (byte)Math.Min(255, color.G + 70), (byte)Math.Min(255, color.B + 70)),
                color);
            fill.GradientOrigin = new RelativePoint(0.35, 0.3, RelativeUnit.Relative);
            dc.DrawEllipse(fill, null, p, r, r);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0xC8, 0xFF, 0xFF, 0xFF)), null,
                new Point(p.X - r * 0.36, p.Y - r * 0.42), r * 0.26, r * 0.26);
        }
    }

    private void DrawStar(DrawingContext dc, Point centre, double r)
    {
        double glow = Lights && !Reduced ? 0.75 + 0.25 * Math.Sin(_t * 2.2) : 0.9;
        dc.DrawEllipse(WpfBrush.Radial(Color.FromArgb((byte)(0x66 * glow), 0xFF, 0xD6, 0x0A), Color.FromArgb(0, 0xFF, 0xD6, 0x0A)),
            null, centre, r * 2.4, r * 2.4);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            for (int i = 0; i < 10; i++)
            {
                double a = -Math.PI / 2 + i * Math.PI / 5;
                double rad = i % 2 == 0 ? r : r * 0.45;
                var p = new Point(centre.X + Math.Cos(a) * rad, centre.Y + Math.Sin(a) * rad);
                if (i == 0) c.BeginFigure(p, true, true); else c.LineTo(p, true, false);
            }
        }
        g.Freeze();
        dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0xFF, 0xD6, 0x0A)), null, g);
    }
}
