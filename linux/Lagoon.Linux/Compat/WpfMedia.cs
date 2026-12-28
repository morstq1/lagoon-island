// WPF media types Avalonia spells differently or lacks: brushes with WPF
// constructors, Pen with Start/EndLineCap, StreamGeometry with the WPF
// figure API, FormattedText with the pixelsPerDip argument, transforms with
// centres, FontWeights/FontStyles/FontStretches, ColorConverter,
// CompositionTarget, effects and pixel formats.
using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;

namespace System.Windows.Media
{
    /// <summary>WPF Freezable: Freeze() is a no-op on Avalonia (nothing needs
    /// freezing for cross-thread use the way WPF did); IsFrozen reports true
    /// after Freeze so checks behave.</summary>
    public class Freezable : AvaloniaObject
    {
        public bool IsFrozen { get; private set; }
        public virtual void Freeze() => IsFrozen = true;
        protected virtual Freezable CreateInstanceCore() => new Freezable();
        public Freezable Clone() => CreateInstanceCore();
    }

    public static class FontWeights
    {
        public static FontWeight Thin => FontWeight.Thin;
        public static FontWeight ExtraLight => FontWeight.ExtraLight;
        public static FontWeight Light => FontWeight.Light;
        public static FontWeight Normal => FontWeight.Normal;
        public static FontWeight Regular => FontWeight.Regular;
        public static FontWeight Medium => FontWeight.Medium;
        public static FontWeight SemiBold => FontWeight.SemiBold;
        public static FontWeight DemiBold => FontWeight.DemiBold;
        public static FontWeight Bold => FontWeight.Bold;
        public static FontWeight ExtraBold => FontWeight.ExtraBold;
        public static FontWeight Black => FontWeight.Black;
        public static FontWeight Heavy => FontWeight.Heavy;
        public static FontWeight ExtraBlack => FontWeight.ExtraBlack;
    }

    public static class FontStyles
    {
        public static FontStyle Normal => FontStyle.Normal;
        public static FontStyle Italic => FontStyle.Italic;
        public static FontStyle Oblique => FontStyle.Oblique;
    }

    public static class FontStretches
    {
        public static FontStretch UltraCondensed => FontStretch.UltraCondensed;
        public static FontStretch ExtraCondensed => FontStretch.ExtraCondensed;
        public static FontStretch Condensed => FontStretch.Condensed;
        public static FontStretch SemiCondensed => FontStretch.SemiCondensed;
        public static FontStretch Normal => FontStretch.Normal;
        public static FontStretch SemiExpanded => FontStretch.SemiExpanded;
        public static FontStretch Expanded => FontStretch.Expanded;
        public static FontStretch ExtraExpanded => FontStretch.ExtraExpanded;
        public static FontStretch UltraExpanded => FontStretch.UltraExpanded;
    }

    /// <summary>"#RRGGBB" / "#AARRGGBB" / named colours, as WPF's converter did.</summary>
    public static class ColorConverter
    {
        public static object ConvertFromString(string text) => Color.Parse(text.Trim());
        public static Color ConvertFrom(string text) => Color.Parse(text.Trim());
    }

    /// <summary>EllipseGeometry with WPF's (centre, radiusX, radiusY) constructor.</summary>
    public class EllipseGeometry : Avalonia.Media.EllipseGeometry
    {
        public EllipseGeometry() { }
        public EllipseGeometry(Rect rect) : base(rect) { }
        public EllipseGeometry(Point center, double radiusX, double radiusY)
            : base(new Rect(center.X - radiusX, center.Y - radiusY, radiusX * 2, radiusY * 2)) { }
        public void Freeze() { }
    }

    /// <summary>
    /// StreamGeometry with the WPF figure API: Open() returns a context whose
    /// BeginFigure/LineTo/BezierTo/QuadraticBezierTo/ArcTo/PolyLineTo take
    /// WPF's (isStroked, isSmoothJoin) flags, and FillRule is settable.
    /// isSmoothJoin is ignored (Avalonia has no smooth-join flag; the joins
    /// Lagoon draws are round-capped strokes, visually the same).
    /// </summary>
    public class StreamGeometry : Avalonia.Media.StreamGeometry
    {
        private FillRule _fillRule = FillRule.EvenOdd;
        public FillRule FillRule { get => _fillRule; set => _fillRule = value; }

        public new StreamGeometryContext Open()
        {
            var ctx = base.Open();
            ctx.SetFillRule(_fillRule);
            return new StreamGeometryContext(ctx);
        }

        public void Freeze() { }
    }

    public sealed class StreamGeometryContext : IDisposable
    {
        private readonly Avalonia.Media.StreamGeometryContext _inner;
        private bool _figureOpen, _closed;

        internal StreamGeometryContext(Avalonia.Media.StreamGeometryContext inner) => _inner = inner;

        public void BeginFigure(Point startPoint, bool isFilled, bool isClosed)
        {
            if (_figureOpen) _inner.EndFigure(_closed);
            _inner.BeginFigure(startPoint, isFilled);
            _figureOpen = true;
            _closed = isClosed;
        }

        public void LineTo(Point point, bool isStroked, bool isSmoothJoin) => _inner.LineTo(point, isStroked);
        public void BezierTo(Point p1, Point p2, Point p3, bool isStroked, bool isSmoothJoin)
            => _inner.CubicBezierTo(p1, p2, p3, isStroked);
        public void QuadraticBezierTo(Point p1, Point p2, bool isStroked, bool isSmoothJoin)
            => _inner.QuadraticBezierTo(p1, p2, isStroked);
        public void ArcTo(Point point, Size size, double rotationAngle, bool isLargeArc,
            SweepDirection sweepDirection, bool isStroked, bool isSmoothJoin)
            => _inner.ArcTo(point, size, rotationAngle, isLargeArc, sweepDirection, isStroked);

        public void PolyLineTo(IList<Point> points, bool isStroked, bool isSmoothJoin)
        {
            foreach (var p in points) _inner.LineTo(p, isStroked);
        }

        public void Close()
        {
            if (_figureOpen) { _inner.EndFigure(true); _figureOpen = false; }
        }

        public void Dispose()
        {
            if (_figureOpen) { _inner.EndFigure(_closed); _figureOpen = false; }
            _inner.Dispose();
        }
    }

    /// <summary>FormattedText with WPF's extra pixelsPerDip argument (ignored:
    /// Avalonia measures in DIPs already).</summary>
    public class FormattedText : Avalonia.Media.FormattedText
    {
        public FormattedText(string text, CultureInfo culture, FlowDirection flowDirection,
            Typeface typeface, double emSize, IBrush? foreground, double pixelsPerDip)
            : base(text ?? "", culture, flowDirection, typeface, Math.Max(0.1, emSize), foreground ?? Brushes.Black) { }

        public FormattedText(string text, CultureInfo culture, FlowDirection flowDirection,
            Typeface typeface, double emSize, IBrush? foreground)
            : base(text ?? "", culture, flowDirection, typeface, Math.Max(0.1, emSize), foreground ?? Brushes.Black) { }
    }

    public class RenderingEventArgs : EventArgs
    {
        public RenderingEventArgs(TimeSpan renderingTime) => RenderingTime = renderingTime;
        public TimeSpan RenderingTime { get; }
    }

    /// <summary>
    /// WPF's CompositionTarget.Rendering: a per-frame callback. Avalonia has
    /// no equivalent event, so this runs a 60 Hz DispatcherTimer while anyone
    /// is subscribed. Not vsync-locked; the spring code Lagoon drives from it
    /// integrates by elapsed time, so the look is the same, just not aligned
    /// to the display refresh.
    /// </summary>
    public static class CompositionTarget
    {
        private static DispatcherTimer? _timer;
        private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
        private static EventHandler? _rendering;

        public static event EventHandler Rendering
        {
            add
            {
                _rendering += value;
                if (_timer == null)
                {
                    _timer = new DispatcherTimer(DispatcherPriority.Render)
                    { Interval = TimeSpan.FromMilliseconds(1000.0 / 120) };
                    _timer.Tick += (_, _) => _rendering?.Invoke(null, new RenderingEventArgs(Clock.Elapsed));
                    _timer.Start();
                }
            }
            remove
            {
                _rendering -= value;
                if (_rendering == null) { _timer?.Stop(); _timer = null; }
            }
        }
    }

    public enum BitmapScalingMode { Unspecified, LowQuality, HighQuality, NearestNeighbor, Linear, Fant }

    /// <summary>WPF RenderOptions.SetBitmapScalingMode, mapped to Avalonia's
    /// BitmapInterpolationMode. (Avalonia.Media.RenderOptions is the real one;
    /// this shim is reached fully qualified or via the WPF using.)</summary>
    public static class RenderOptions
    {
        public static void SetBitmapScalingMode(Visual visual, BitmapScalingMode mode)
            => Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(visual, mode switch
            {
                BitmapScalingMode.NearestNeighbor => Avalonia.Media.Imaging.BitmapInterpolationMode.None,
                BitmapScalingMode.LowQuality => Avalonia.Media.Imaging.BitmapInterpolationMode.LowQuality,
                BitmapScalingMode.HighQuality or BitmapScalingMode.Fant => Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality,
                _ => Avalonia.Media.Imaging.BitmapInterpolationMode.MediumQuality,
            });
    }

    public enum BrushMappingMode { Absolute, RelativeToBoundingBox }
    public enum GradientSpreadMethod { Pad, Reflect, Repeat }
    public enum ToleranceType { Absolute, Relative }
    public enum RenderingBias { Quality, Performance }
}

namespace System.Windows.Media.Effects
{
    /// <summary>A pixel shader for the sampler. On Linux there is no D3D
    /// compiler and Avalonia has no WPF-style ShaderEffect, so this only
    /// stores the stream; effects built on it report TryCreate() == null and
    /// the caller falls back to the unshaded picture (see GlassEffect).</summary>
    public class PixelShader
    {
        public Uri? UriSource { get; set; }
        public void SetStreamSource(System.IO.Stream stream) { /* stored nowhere: no shader pipeline */ }
    }

    /// <summary>Base for WPF ShaderEffects, kept so GlassEffect/ChromaticEffect
    /// keep their public shape. It is an IEffect so it can sit in
    /// Visual.Effect, but the renderer ignores unknown effects and TryCreate
    /// returns null on Linux, so in practice it is never attached.</summary>
    public abstract class ShaderEffect : AvaloniaObject
    {
        protected PixelShader? PixelShader { get; set; }
        public double PaddingLeft { get; set; }
        public double PaddingRight { get; set; }
        public double PaddingTop { get; set; }
        public double PaddingBottom { get; set; }

        protected static DependencyProperty RegisterPixelShaderSamplerProperty(string name, Type ownerType, int samplerRegister)
            => DependencyProperty.Register(name, typeof(IBrush), ownerType);

        protected static PropertyChangedCallback PixelShaderConstantCallback(int register)
            => (_, _) => { };

        protected void UpdateShaderValue(DependencyProperty property) { }
    }
}

namespace System.Windows.Media.Media3D
{
    /// <summary>The 4-vector GlassEffect passes to its shader.</summary>
    public struct Point4D
    {
        public Point4D(double x, double y, double z, double w) { X = x; Y = y; Z = z; W = w; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }
        public double W { get; set; }
    }
}

namespace System.Windows.Media.Imaging
{
    /// <summary>WPF pixel formats mapped to Avalonia's. Pbgra32/Bgra32 are the
    /// ones Lagoon uses; the rest are best-effort.</summary>
    public static class PixelFormats
    {
        public static Avalonia.Platform.PixelFormat Pbgra32 => Avalonia.Platform.PixelFormat.Bgra8888;
        public static Avalonia.Platform.PixelFormat Bgra32 => Avalonia.Platform.PixelFormat.Bgra8888;
        public static Avalonia.Platform.PixelFormat Rgba64 => Avalonia.Platform.PixelFormat.Rgba8888;
        public static Avalonia.Platform.PixelFormat Gray8 => Avalonia.Platform.PixelFormat.Bgra8888; // Avalonia has no Gray8 PixelFormat
        public static Avalonia.Platform.PixelFormat Default => Avalonia.Platform.PixelFormat.Bgra8888;
    }
}

namespace Lagoon.Compat
{
    /// <summary>
    /// WPF brush constructors Avalonia lacks (its brushes are sealed, so these
    /// are factories returning real Avalonia brushes):
    ///   new LinearGradientBrush(a, b, 90)  ->  WpfBrush.Linear(a, b, 90)
    ///   new RadialGradientBrush(a, b)      ->  WpfBrush.Radial(a, b)
    /// Angle is WPF's: 0 = left-to-right, 90 = top-to-bottom.
    /// </summary>
    public static class WpfBrush
    {
        public static Avalonia.Media.LinearGradientBrush Linear(Color startColor, Color endColor, double angle)
        {
            var brush = new Avalonia.Media.LinearGradientBrush();
            brush.GradientStops.Add(new GradientStop(startColor, 0));
            brush.GradientStops.Add(new GradientStop(endColor, 1));
            double a = angle * Math.PI / 180;
            var d = new Vector(Math.Cos(a), Math.Sin(a)) * 0.5;
            var c = new Point(0.5, 0.5);
            brush.StartPoint = new RelativePoint(c - d, RelativeUnit.Relative);
            brush.EndPoint = new RelativePoint(c + d, RelativeUnit.Relative);
            return brush;
        }

        public static Avalonia.Media.LinearGradientBrush Linear(Color startColor, Color endColor, Point startPoint, Point endPoint)
        {
            var brush = new Avalonia.Media.LinearGradientBrush
            {
                StartPoint = new RelativePoint(startPoint, RelativeUnit.Relative),
                EndPoint = new RelativePoint(endPoint, RelativeUnit.Relative),
            };
            brush.GradientStops.Add(new GradientStop(startColor, 0));
            brush.GradientStops.Add(new GradientStop(endColor, 1));
            return brush;
        }

        public static Avalonia.Media.RadialGradientBrush Radial(Color centerColor, Color edgeColor)
        {
            var brush = new Avalonia.Media.RadialGradientBrush();
            brush.GradientStops.Add(new GradientStop(centerColor, 0));
            brush.GradientStops.Add(new GradientStop(edgeColor, 1));
            return brush;
        }

        public static Avalonia.Media.SolidColorBrush Solid(Color color) => new(color);
    }

    /// <summary>Transform helpers for WPF constructors Avalonia lacks.</summary>
    public static class WpfTransform
    {
        /// <summary>WPF new ScaleTransform(sx, sy, centerX, centerY), as a matrix
        /// for DrawingContext.PushTransform / RenderTransform via MatrixTransform.</summary>
        public static Matrix ScaleAt(double scaleX, double scaleY, double centerX, double centerY)
            => Matrix.CreateTranslation(-centerX, -centerY)
               * Matrix.CreateScale(scaleX, scaleY)
               * Matrix.CreateTranslation(centerX, centerY);

        public static Matrix RotateAt(double angleDegrees, double centerX, double centerY)
            => Matrix.CreateTranslation(-centerX, -centerY)
               * Matrix.CreateRotation(angleDegrees * Math.PI / 180)
               * Matrix.CreateTranslation(centerX, centerY);
    }

    /// <summary>WPF DropShadowEffect { BlurRadius, ShadowDepth, Direction, Opacity, Color }
    /// as an Avalonia DropShadowEffect (ShadowDepth/Direction become OffsetX/OffsetY).</summary>
    public static class WpfEffect
    {
        public static Avalonia.Media.DropShadowEffect DropShadow(double blurRadius, double shadowDepth,
            double direction = 315, double opacity = 1, Color? color = null)
        {
            double a = direction * Math.PI / 180;
            return new Avalonia.Media.DropShadowEffect
            {
                BlurRadius = blurRadius,
                OffsetX = shadowDepth * Math.Cos(a),
                OffsetY = -shadowDepth * Math.Sin(a),
                Opacity = opacity,
                Color = color ?? Colors.Black,
            };
        }
    }
}
