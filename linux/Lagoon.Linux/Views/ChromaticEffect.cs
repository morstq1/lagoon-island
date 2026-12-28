using Avalonia;
using Avalonia.Media;
using Lagoon.Services;

namespace Lagoon.Views;

/// <summary>
/// iOS 26-style colour split: red and blue channels slide apart for a split second, like a misaligned print.
/// Windows: a WPF pixel shader compiled at start-up with d3dcompiler_47.dll.
///
/// Linux: no d3dcompiler and no WPF ShaderEffect in Avalonia, so <see cref="TryCreate"/> always returns null
/// and the effect is simply skipped — the same fallback Windows had when compilation failed. Known visual
/// difference: the colour-split flourish does not happen on Linux. The property surface is kept so callers
/// compile unchanged.
/// </summary>
public sealed class ChromaticEffect : AvaloniaObject
{
    public static readonly StyledProperty<IBrush?> InputProperty =
        AvaloniaProperty.Register<ChromaticEffect, IBrush?>(nameof(Input));

    /// <summary>Offset of the red / blue channels, in fractions of the element width. Stored, not rendered on Linux.</summary>
    public static readonly StyledProperty<double> AmountProperty =
        AvaloniaProperty.Register<ChromaticEffect, double>(nameof(Amount));

    public Brush? Input { get => GetValue(InputProperty); set => SetValue(InputProperty, value); }
    public double Amount { get => GetValue(AmountProperty); set => SetValue(AmountProperty, value); }

    private ChromaticEffect() { }

    private static bool _logged;

    /// <summary>Always null on Linux (no HLSL shader path in Avalonia): the effect is skipped.</summary>
    public static ChromaticEffect? TryCreate()
    {
        if (!_logged) { _logged = true; Log.Write("chromatic shader: not available on Linux, effect skipped"); }
        return null;
    }
}
