// WPF animation surface Lagoon uses: DoubleAnimation/ColorAnimation with
// easing, BeginAnimation(property, animation) on any AvaloniaObject.
// Avalonia's own animation system is style/transition based and has no
// BeginAnimation, so this is a small timer engine with WPF semantics:
// From defaults to the current value, FillBehavior.HoldEnd keeps the final
// value, BeginAnimation(property, null) stops (the value stays where it was
// instead of reverting to the base value as WPF did — callers in Lagoon set
// the value right after stopping, so this is invisible in practice).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;

namespace System.Windows.Media.Animation
{
    public enum EasingMode { EaseIn, EaseOut, EaseInOut }
    public enum FillBehavior { HoldEnd, Stop }

    public struct RepeatBehavior
    {
        private readonly double _count;
        private readonly TimeSpan _duration;
        private RepeatBehavior(double count, TimeSpan duration) { _count = count; _duration = duration; }
        public RepeatBehavior(double count) : this(count, TimeSpan.Zero) { }
        public RepeatBehavior(TimeSpan duration) : this(0, duration) { }
        public static RepeatBehavior Forever => new(double.PositiveInfinity, TimeSpan.Zero);
        public bool HasCount => _count > 0;
        public double Count => _count;
        public bool HasDuration => _duration > TimeSpan.Zero;
        public TimeSpan Duration => _duration;
    }

    public interface IEasingFunction
    {
        double Ease(double normalizedTime);
    }

    /// <summary>WPF EasingFunctionBase: EaseInCore is the curve, EasingMode
    /// mirrors it. CubicBezierEase in Views derives from this.</summary>
    public abstract class EasingFunctionBase : Freezable, IEasingFunction
    {
        public EasingMode EasingMode { get; set; } = EasingMode.EaseIn;

        protected abstract double EaseInCore(double normalizedTime);

        public double Ease(double normalizedTime)
        {
            double t = Math.Clamp(normalizedTime, 0, 1);
            return EasingMode switch
            {
                EasingMode.EaseOut => 1 - EaseInCore(1 - t),
                EasingMode.EaseInOut => t < 0.5
                    ? EaseInCore(t * 2) / 2
                    : 1 - EaseInCore((1 - t) * 2) / 2,
                _ => EaseInCore(t),
            };
        }
    }

    public sealed class CubicEase : EasingFunctionBase
    {
        protected override double EaseInCore(double t) => t * t * t;
    }

    public sealed class QuadraticEase : EasingFunctionBase
    {
        protected override double EaseInCore(double t) => t * t;
    }

    public sealed class SineEase : EasingFunctionBase
    {
        protected override double EaseInCore(double t) => 1 - Math.Cos(t * Math.PI / 2);
    }

    public sealed class BackEase : EasingFunctionBase
    {
        public double Amplitude { get; set; } = 1;
        protected override double EaseInCore(double t)
        {
            double a = Amplitude;
            return t * t * ((a + 1) * t - a);
        }
    }

    public sealed class ExponentialEase : EasingFunctionBase
    {
        public double Exponent { get; set; } = 2;
        protected override double EaseInCore(double t)
            => t <= 0 ? 0 : (Math.Exp(Exponent * t) - 1) / (Math.Exp(Exponent) - 1);
    }

    /// <summary>Damped-spring easing (the curve MusicRecordView's swap uses):
    /// a spring released from 0 towards 1, DampingRatio 1 = critically damped.</summary>
    public sealed class SpringEase : EasingFunctionBase
    {
        public double DampingRatio { get; set; } = 0.9;
        protected override double EaseInCore(double t)
        {
            if (t <= 0) return 0;
            if (t >= 1) return 1;
            double zeta = Math.Clamp(DampingRatio, 0.05, 2);
            double omega = 12; // settle in roughly the animation's duration
            if (zeta >= 1)
            {
                double r = Math.Exp(-omega * t);
                return 1 - r * (1 + omega * t);
            }
            double wd = omega * Math.Sqrt(1 - zeta * zeta);
            double env = Math.Exp(-zeta * omega * t);
            return 1 - env * (Math.Cos(wd * t) + zeta * omega / wd * Math.Sin(wd * t));
        }
    }

    public abstract class Timeline : Freezable
    {
        public TimeSpan? BeginTime { get; set; }
        public System.Windows.Duration Duration { get; set; }
        public bool AutoReverse { get; set; }
        public RepeatBehavior RepeatBehavior { get; set; } = new(1);
        public FillBehavior FillBehavior { get; set; } = FillBehavior.HoldEnd;
        public IEasingFunction? EasingFunction { get; set; }
        public event EventHandler? Completed;
        internal void RaiseCompleted() => Completed?.Invoke(this, EventArgs.Empty);

        /// <summary>WPF frame-rate hint; the shim engine ticks at ~60 Hz regardless.</summary>
        public static void SetDesiredFrameRate(Timeline timeline, int frameRate) { }
        public static int GetDesiredFrameRate(Timeline timeline) => 60;
    }

    public sealed class DoubleAnimation : Timeline
    {
        public DoubleAnimation() { }
        public DoubleAnimation(double to, TimeSpan duration) { To = to; Duration = duration; }
        public DoubleAnimation(double from, double to, TimeSpan duration) { From = from; To = to; Duration = duration; }
        public double? From { get; set; }
        public double? To { get; set; }
        public double? By { get; set; }
    }

    public sealed class ColorAnimation : Timeline
    {
        public ColorAnimation() { }
        public ColorAnimation(Color to, TimeSpan duration) { To = to; Duration = duration; }
        public ColorAnimation(Color from, Color to, TimeSpan duration) { From = from; To = to; Duration = duration; }
        public Color? From { get; set; }
        public Color? To { get; set; }
        public Color? By { get; set; }
    }

    public readonly struct KeyTime
    {
        private KeyTime(TimeSpan? time, double? percent) { Time = time; Percent = percent; }
        public TimeSpan? Time { get; }
        public double? Percent { get; }
        public static KeyTime FromTimeSpan(TimeSpan time) => new(time, null);
        public static KeyTime FromPercent(double percent) => new(null, percent);
    }

    public abstract class DoubleKeyFrame
    {
        protected DoubleKeyFrame(double value, KeyTime keyTime) { Value = value; KeyTime = keyTime; }
        public double Value { get; set; }
        public KeyTime KeyTime { get; set; }
        public IEasingFunction? EasingFunction { get; set; }
    }

    public sealed class LinearDoubleKeyFrame : DoubleKeyFrame
    {
        public LinearDoubleKeyFrame(double value, KeyTime keyTime) : base(value, keyTime) { }
    }

    public sealed class EasingDoubleKeyFrame : DoubleKeyFrame
    {
        public EasingDoubleKeyFrame(double value, KeyTime keyTime, IEasingFunction? easing = null)
            : base(value, keyTime) => EasingFunction = easing;
    }

    public sealed class DoubleAnimationUsingKeyFrames : Timeline
    {
        public List<DoubleKeyFrame> KeyFrames { get; } = new();
    }

    /// <summary>Storyboard is NOT implemented (Lagoon drives animations with
    /// BeginAnimation and springs). This stub keeps WPF-shaped code compiling;
    /// Begin() does nothing.</summary>
    public sealed class Storyboard : Timeline
    {
        public List<Timeline> Children { get; } = new();
        public void Begin() { }
        public void Begin(AvaloniaObject target) { }
        public void Stop() { }
        public static void SetTarget(Timeline timeline, AvaloniaObject target) { }
        public static void SetTargetProperty(Timeline timeline, object path) { }
    }
}

namespace Lagoon.Compat
{
    using System.Windows.Media.Animation;

    /// <summary>The BeginAnimation engine. One timer per (target, property).</summary>
    public static class WpfAnimationExtensions
    {
        private sealed class Running
        {
            public required DispatcherTimer Timer;
            public required Stopwatch Clock;
        }

        private static readonly Dictionary<(AvaloniaObject, AvaloniaProperty), Running> Active = new();

        /// <summary>WPF BeginAnimation(property, timeline); null stops the running animation.
        /// One overload for both animation kinds so BeginAnimation(prop, null) is unambiguous.</summary>
        public static void BeginAnimation(this AvaloniaObject target, AvaloniaProperty property, Timeline? animation)
        {
            Stop(target, property);
            switch (animation)
            {
                case null:
                    return;
                case DoubleAnimation da:
                {
                    double from = da.From ?? GetDouble(target, property);
                    double to = da.To ?? from + (da.By ?? 0);
                    Run(target, property, da, t => target.SetValue(property, from + (to - from) * t));
                    break;
                }
                case DoubleAnimationUsingKeyFrames kf:
                {
                    double start = GetDouble(target, property);
                    double total = kf.Duration.HasTimeSpan
                        ? kf.Duration.TimeSpan.TotalSeconds
                        : kf.KeyFrames.Max(f => f.KeyTime.Time?.TotalSeconds ?? 0);
                    if (total <= 0) total = 1;
                    var frames = kf.KeyFrames
                        .Select(f => (At: f.KeyTime.Percent ?? (f.KeyTime.Time?.TotalSeconds ?? total) / total,
                                      f.Value, f.EasingFunction))
                        .OrderBy(f => f.At).ToList();
                    Run(target, property, kf, t =>
                    {
                        double prevAt = 0, prevVal = start;
                        foreach (var f in frames)
                        {
                            if (t <= f.At)
                            {
                                double span = Math.Max(1e-9, f.At - prevAt);
                                double local = Math.Clamp((t - prevAt) / span, 0, 1);
                                if (f.EasingFunction != null) local = f.EasingFunction.Ease(local);
                                target.SetValue(property, prevVal + (f.Value - prevVal) * local);
                                return;
                            }
                            prevAt = f.At; prevVal = f.Value;
                        }
                        target.SetValue(property, prevVal);
                    }, total);
                    break;
                }
                case ColorAnimation ca:
                {
                    Color from = ca.From ?? (target.GetValue(property) is Color c ? c : Colors.Transparent);
                    Color to = ca.To ?? from;
                    Run(target, property, ca, t => target.SetValue(property, Lerp(from, to, t)));
                    break;
                }
            }
        }

        public static void BeginAnimation(this AvaloniaObject target, System.Windows.DependencyProperty property, Timeline? animation)
            => target.BeginAnimation(property.Inner, animation);

        private static double GetDouble(AvaloniaObject target, AvaloniaProperty property)
            => target.GetValue(property) is double d ? d : 0;

        private static Color Lerp(Color a, Color b, double t) => Color.FromArgb(
            (byte)Math.Clamp(a.A + (b.A - a.A) * t, 0, 255),
            (byte)Math.Clamp(a.R + (b.R - a.R) * t, 0, 255),
            (byte)Math.Clamp(a.G + (b.G - a.G) * t, 0, 255),
            (byte)Math.Clamp(a.B + (b.B - a.B) * t, 0, 255));

        private static void Stop(AvaloniaObject target, AvaloniaProperty property)
        {
            if (Active.Remove((target, property), out var r)) r.Timer.Stop();
        }

        private static void Run(AvaloniaObject target, AvaloniaProperty property, Timeline animation, Action<double> apply, double? durationOverride = null)
        {
            double duration = Math.Max(0.001, durationOverride ?? (animation.Duration.HasTimeSpan ? animation.Duration.TimeSpan.TotalSeconds : 1));
            double delay = Math.Max(0, animation.BeginTime?.TotalSeconds ?? 0);
            double total = animation.RepeatBehavior.HasDuration
                ? animation.RepeatBehavior.Duration.TotalSeconds
                : duration * (animation.AutoReverse ? 2 : 1)
                    * (animation.RepeatBehavior.HasCount ? animation.RepeatBehavior.Count : 1);
            bool forever = double.IsPositiveInfinity(total);

            var clock = Stopwatch.StartNew();
            var timer = new DispatcherTimer(DispatcherPriority.Render)
            { Interval = TimeSpan.FromMilliseconds(1000.0 / 120) };
            var running = new Running { Timer = timer, Clock = clock };
            Active[(target, property)] = running;

            void Tick(object? sender, EventArgs e)
            {
                double elapsed = clock.Elapsed.TotalSeconds - delay;
                if (elapsed < 0) return;
                if (!forever && elapsed >= total)
                {
                    // land exactly on the end value (start value if it reversed home)
                    double endT = animation.AutoReverse && !animation.RepeatBehavior.HasDuration ? 0 : 1;
                    apply(Ease(animation, endT));
                    Stop(target, property);
                    animation.RaiseCompleted();
                    return;
                }
                double cycle = duration * (animation.AutoReverse ? 2 : 1);
                double inCycle = elapsed % cycle;
                double t = inCycle <= duration ? inCycle / duration : 2 - inCycle / duration;
                apply(Ease(animation, Math.Clamp(t, 0, 1)));
            }

            timer.Tick += Tick;
            timer.Start();
            Tick(null, EventArgs.Empty);   // WPF applies the first frame at once
        }

        private static double Ease(Timeline animation, double t)
            => animation.EasingFunction?.Ease(t) ?? t;
    }
}
