using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Lagoon.Views;

/// <summary>
/// Snow falling over the whole desktop, drawn in one transparent click-through
/// window. Flakes are plain ellipses with a sway; Lite graphics gets fewer,
/// still flakes and no timer (the caller simply never steps it).
/// </summary>
public sealed class DesktopSnowView : Control
{
    private sealed class Flake
    {
        public double X, Y, R, Speed, Phase, Sway;
    }

    private readonly List<Flake> _flakes = [];
    private readonly Random _random = new(310);
    private double _time;

    /// <summary>Lite graphics: fewer flakes, drawn once and left still.</summary>
    public bool Reduced { get; set; }

    private void EnsureFlakes()
    {
        int want = Reduced ? 40 : 150;
        if (_flakes.Count == want) return;
        _flakes.Clear();
        for (int i = 0; i < want; i++)
            _flakes.Add(new Flake
            {
                X = _random.NextDouble(), Y = _random.NextDouble(),
                R = 1.2 + _random.NextDouble() * 2.6,
                Speed = 0.018 + _random.NextDouble() * 0.045,   // of the screen height, per second
                Phase = _random.NextDouble() * Math.PI * 2,
                Sway = 6 + _random.NextDouble() * 16,
            });
    }

    public void Step(double dt)
    {
        EnsureFlakes();
        _time += dt;
        foreach (var f in _flakes)
        {
            f.Y += f.Speed * dt;
            if (f.Y > 1.02) { f.Y = -0.02; f.X = _random.NextDouble(); }
        }
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        EnsureFlakes();
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 10 || h < 10) return;
        foreach (var f in _flakes)
        {
            double x = f.X * w + Math.Sin(_time * 0.7 + f.Phase) * f.Sway;
            double y = f.Y * h;
            var brush = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255));
            context.DrawEllipse(brush, null, new Point(x, y), f.R, f.R);
        }
    }
}
