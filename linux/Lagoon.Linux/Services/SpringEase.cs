using Avalonia.Animation.Easings;

namespace Lagoon.Services;

/// <summary>
/// iOS-style spring curve for animations: quick start, a small overshoot, soft settle.
/// (Avalonia <see cref="Easing"/> instead of the WPF EasingFunctionBase; same maths.)
/// </summary>
public sealed class SpringEase : Easing
{
    /// <summary>0..1, lower = bouncier (iOS default feel ≈ 0.7).</summary>
    public double DampingRatio { get; set; } = 0.72;

    public override double Ease(double t)
    {
        const double w = 11; // natural frequency over the animation's normalised time
        double z = Math.Clamp(DampingRatio, 0.05, 0.99);
        double wd = w * Math.Sqrt(1 - z * z);
        double v = 1 - Math.Exp(-z * w * t) * (Math.Cos(wd * t) + z * w / wd * Math.Sin(wd * t));
        return t >= 1 ? 1 : v;
    }
}
