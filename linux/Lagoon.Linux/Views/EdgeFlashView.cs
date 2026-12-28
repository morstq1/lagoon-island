using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Lagoon.Views;

/// <summary>
/// A flash of the island's edge in an app's colour when its notification arrives: a bright rim
/// along the real outline that fades in under a second. Drawn clipped to the outline, so only
/// the inner half of the line shows — the flash is part of the island, not a halo around it.
/// </summary>
public sealed class EdgeFlashView : Control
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

    public override void Render(DrawingContext dc)
    {
        if (!Flashing || Outline == null) return;
        var glow = new Pen(new SolidColorBrush(Color.FromArgb((byte)(0x59 * _strength), _color.R, _color.G, _color.B)), 7);
        var rim = new Pen(new SolidColorBrush(Color.FromArgb((byte)(0xF2 * _strength), _color.R, _color.G, _color.B)), 2.6);
        dc.DrawGeometry(null, glow, Outline);
        dc.DrawGeometry(null, rim, Outline);
    }
}
