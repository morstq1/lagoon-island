using Avalonia;
using Avalonia.Media;
using Lagoon.Services;

namespace Lagoon.Views;

/// <summary>
/// Liquid glass over the blurred desktop picture (Windows: a WPF ShaderEffect compiled with d3dcompiler_47 —
/// near the rim the glass is a thick lens that bends the picture, with colour fringing, a rim of light and
/// extra saturation).
///
/// Linux: there is no d3dcompiler and Avalonia has no WPF ShaderEffect (IEffect cannot be implemented by user
/// code), so <see cref="TryCreate"/> always returns null and callers fall back to the plain blurred picture —
/// exactly the fallback the Windows code already had for machines where the shader failed to compile. The
/// property surface is kept so MainWindow/DesktopWidgetWindow code compiles unchanged; the values are stored
/// but never rendered. This is a known visual difference from Windows: no lens bend, no fringe, no rim light
/// from the shader (the card still draws its own ring/specular line in SeasonView/WidgetCard).
/// </summary>
public sealed class GlassEffect : AvaloniaObject
{
    public static readonly StyledProperty<IBrush?> InputProperty =
        AvaloniaProperty.Register<GlassEffect, IBrush?>(nameof(Input));
    public static readonly StyledProperty<IBrush?> ClearProperty =
        AvaloniaProperty.Register<GlassEffect, IBrush?>(nameof(Clear));
    public static readonly StyledProperty<Point4D> GeometryProperty =
        AvaloniaProperty.Register<GlassEffect, Point4D>(nameof(Geometry), new Point4D(100, 100, 18, 26));
    public static readonly StyledProperty<Point4D> LensProperty =
        AvaloniaProperty.Register<GlassEffect, Point4D>(nameof(Lens), new Point4D(14, 9, 1.5, 1.3));
    public static readonly StyledProperty<Point4D> LightProperty =
        AvaloniaProperty.Register<GlassEffect, Point4D>(nameof(Light), new Point4D(-0.45, -0.9, 0.35, 0));
    public static readonly StyledProperty<Color> TintProperty =
        AvaloniaProperty.Register<GlassEffect, Color>(nameof(Tint), Colors.Transparent);

    /// <summary>Colour and strength of the tint over the glass (none by default). Stored, not rendered on Linux.</summary>
    public Color Tint { get => GetValue(TintProperty); set => SetValue(TintProperty, value); }
    public Brush? Input { get => GetValue(InputProperty); set => SetValue(InputProperty, value); }
    /// <summary>The same piece of desktop, barely blurred (what the rim bends on Windows).</summary>
    public Brush? Clear { get => GetValue(ClearProperty); set => SetValue(ClearProperty, value); }
    /// <summary>(width, height, band, radius) in pixels of the picture the effect is on.</summary>
    public Point4D Geometry { get => GetValue(GeometryProperty); set => SetValue(GeometryProperty, value); }
    /// <summary>(lens width, bend, colour fringe, saturation).</summary>
    public Point4D Lens { get => GetValue(LensProperty); set => SetValue(LensProperty, value); }
    /// <summary>(direction x, direction y, rim brightness, mode): where the light comes from; mode 1 bends the input itself.</summary>
    public Point4D Light { get => GetValue(LightProperty); set => SetValue(LightProperty, value); }

    private GlassEffect() { }

    private static bool _logged;

    /// <summary>Always null on Linux (no HLSL shader path in Avalonia): the glass is the plain blurred picture.</summary>
    public static GlassEffect? TryCreate()
    {
        if (!_logged) { _logged = true; Log.Write("glass shader: not available on Linux, using plain blurred picture"); }
        return null;
    }
}
