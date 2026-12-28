// Extension methods that let WPF-shaped drawing/resource/dispatcher code
// compile against Avalonia. Imported everywhere via Compat/GlobalUsings.cs
// (global using Lagoon.Compat).
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Lagoon.Compat
{
    public static class WpfDependencyPropertyExtensions
    {
        /// <summary>WPF GetValue(DependencyProperty) over the shim property's Avalonia backing.</summary>
        public static object? GetValue(this AvaloniaObject obj, System.Windows.DependencyProperty property)
            => obj.GetValue(property.Inner);
        public static void SetValue(this AvaloniaObject obj, System.Windows.DependencyProperty property, object? value)
            => obj.SetValue(property.Inner, value);
        public static void ClearValue(this AvaloniaObject obj, System.Windows.DependencyProperty property)
            => obj.ClearValue(property.Inner);
    }

    public static class WpfDrawingExtensions
    {
        // WPF DrawingContext is a push/pop stack; Avalonia's Push* returns an
        // IDisposable that must be disposed to pop. These extensions keep the
        // stack per DrawingContext so PushTransform/PushClip/PushOpacityCompat
        // + Pop() work exactly as the WPF code was written.
        // NOTE: dc.PushOpacity(x) itself cannot be shimmed (Avalonia's instance
        // method wins over any extension and its return value would be lost),
        // so call sites must say PushOpacityCompat. Views/ already does.
        private static readonly ConditionalWeakTable<DrawingContext, Stack<IDisposable>> Stacks = new();

        private static Stack<IDisposable> StackFor(DrawingContext dc)
            => Stacks.GetValue(dc, _ => new Stack<IDisposable>());

        public static void PushTransform(this DrawingContext dc, Transform transform)
            => StackFor(dc).Push(dc.PushTransform(transform.Value));

        /// <summary>Matrix version: dc.PushTransform(matrix) itself is Avalonia's instance method
        /// returning a PushedState, so the stack-keeping version needs its own name (like
        /// PushOpacityCompat). Call sites in Views/ use this.</summary>
        public static void PushTransformCompat(this DrawingContext dc, Matrix matrix)
            => StackFor(dc).Push(dc.PushTransform(matrix));

        public static void PushClip(this DrawingContext dc, Geometry clip)
            => StackFor(dc).Push(dc.PushGeometryClip(clip));

        public static void PushOpacityCompat(this DrawingContext dc, double opacity)
            => StackFor(dc).Push(dc.PushOpacity(opacity));

        public static void Pop(this DrawingContext dc)
        {
            var stack = StackFor(dc);
            if (stack.Count > 0) stack.Pop().Dispose();
        }

        public static void DrawRoundedRectangle(this DrawingContext dc, IBrush? brush, IPen? pen, Rect rect, double radiusX, double radiusY)
            => dc.DrawRectangle(brush, pen, rect, radiusX, radiusY);

        public static void DrawRectangle(this DrawingContext dc, IBrush? brush, IPen? pen, Rect rect)
            => dc.DrawRectangle(brush, pen, rect, 0, 0);
    }

    public static class WpfFreezeExtensions
    {
        // Avalonia objects do not need freezing; these exist so WPF call sites compile.
        public static void Freeze(this IBrush brush) { }
        public static void Freeze(this Geometry geometry) { }
        public static void Freeze(this Avalonia.Media.Pen pen) { }
        public static void Freeze(this Avalonia.Media.Imaging.Bitmap bitmap) { }

        public static Avalonia.Media.SolidColorBrush Clone(this Avalonia.Media.SolidColorBrush brush)
            => new(brush.Color) { Opacity = brush.Opacity };

        public static Avalonia.Media.Pen Clone(this Avalonia.Media.Pen pen)
            => new(pen.Brush, pen.Thickness) { LineCap = pen.LineCap, LineJoin = pen.LineJoin, DashStyle = pen.DashStyle };
    }

    public static class WpfResourceExtensions
    {
        /// <summary>WPF TryFindResource: the resource or null.</summary>
        public static object? TryFindResource(this Control element, object key)
            => ResourceNodeExtensions.TryFindResource(element, key, out var value) ? value : null;

        public static object? FindResource(this Control element, object key)
            => ResourceNodeExtensions.FindResource(element, key);

        /// <summary>WPF SetResourceReference: bind a property to a dynamic resource.</summary>
        public static void SetResourceReference(this AvaloniaObject element, AvaloniaProperty property, object key)
            => element.Bind(property, new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension(key));

        public static void SetResourceReference(this AvaloniaObject element, System.Windows.DependencyProperty property, object key)
            => element.SetResourceReference(property.Inner, key);

        /// <summary>WPF Style-as-resource: Avalonia calls it Theme (ControlTheme).</summary>
        public static void SetThemeResource(this Control element, object key)
            => element.SetResourceReference(Control.ThemeProperty, key);
    }

    public static class WpfDispatcherExtensions
    {
        /// <summary>WPF Dispatcher.BeginInvoke: queue on the UI thread.</summary>
        public static DispatcherOperation BeginInvoke(this Dispatcher dispatcher, Action action)
            => dispatcher.InvokeAsync(action);

        public static DispatcherOperation BeginInvoke(this Dispatcher dispatcher, Action action, System.Windows.Threading.DispatcherPriority priority)
            => dispatcher.InvokeAsync(action, System.Windows.Threading.DispatcherPriorityExtensions.ToAvalonia(priority));

        public static DispatcherOperation BeginInvoke(this Dispatcher dispatcher, Action action, Avalonia.Threading.DispatcherPriority priority)
            => dispatcher.InvokeAsync(action, priority);

        public static DispatcherOperation BeginInvoke(this Dispatcher dispatcher, Avalonia.Threading.DispatcherPriority priority, Action action)
            => dispatcher.InvokeAsync(action, priority);

        public static DispatcherOperation BeginInvoke(this Dispatcher dispatcher, Delegate method, params object?[] args)
            => dispatcher.InvokeAsync(() => method.DynamicInvoke(args));

        /// <summary>WPF Dispatcher.Invoke(Delegate).</summary>
        public static object? Invoke(this Dispatcher dispatcher, Delegate method, params object?[] args)
            => dispatcher.Invoke(() => method.DynamicInvoke(args));
    }

    public static class WpfControlExtensions
    {
        public static void SetVisibility(this Control element, System.Windows.Visibility visibility)
            => element.IsVisible = visibility == System.Windows.Visibility.Visible;

        public static System.Windows.Visibility GetVisibility(this Control element)
            => element.IsVisible ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

        public static void SetToolTip(this Control element, object? tip) => ToolTip.SetTip(element, tip);

        /// <summary>WPF Window.GetWindow(element).</summary>
        public static Avalonia.Controls.Window? GetWindow(this Control element)
            => TopLevel.GetTopLevel(element) as Avalonia.Controls.Window;

        /// <summary>Clipboard text (async on Avalonia; fire-and-forget like WPF's sync call).</summary>
        public static void SetClipboardText(this Control element, string text)
        {
            var clipboard = TopLevel.GetTopLevel(element)?.Clipboard;
            if (clipboard != null) _ = clipboard.SetTextAsync(text);
        }

        public static Task<string?> GetClipboardTextAsync(this Control element)
            => TopLevel.GetTopLevel(element)?.Clipboard?.GetTextAsync() ?? Task.FromResult<string?>(null);
    }

    /// <summary>
    /// WPF geometry flattening/outlining, approximated for the shapes Lagoon
    /// actually flattens (ellipses, rectangles, groups of them, widened lines,
    /// path/stream geometry via contour sampling). Used by CharacterView's
    /// hand-drawn "sketch" mode to retrace outlines with a tremble, where an
    /// approximation is invisible by design.
    /// </summary>
    public static class WpfGeometryExtensions
    {
        public static PathGeometry GetFlattenedPathGeometry(this Geometry geometry, double tolerance = 0.25,
            System.Windows.Media.ToleranceType toleranceType = System.Windows.Media.ToleranceType.Absolute)
        {
            var result = new PathGeometry { FillRule = FillRule.NonZero };
            foreach (var figure in Flatten(geometry))
            {
                if (figure.Count < 2) continue;
                var pf = new PathFigure { StartPoint = figure[0], IsClosed = true, IsFilled = true };
                pf.Segments.Add(new PolyLineSegment(figure.GetRange(1, figure.Count - 1)));
                result.Figures.Add(pf);
            }
            return result;
        }

        public static PathGeometry GetOutlinedPathGeometry(this Geometry geometry)
            => geometry.GetFlattenedPathGeometry();

        public static PathGeometry GetWidenedPathGeometry(this Geometry geometry, IPen pen)
            => geometry.GetWidenedGeometry(pen).GetFlattenedPathGeometry();

        private static IEnumerable<List<Point>> Flatten(Geometry geometry)
        {
            switch (geometry)
            {
                case Avalonia.Media.EllipseGeometry e:
                {
                    var pts = new List<Point>();
                    for (int i = 0; i < 48; i++)
                    {
                        double a = i / 48.0 * Math.PI * 2;
                        pts.Add(new Point(e.Center.X + Math.Cos(a) * e.RadiusX, e.Center.Y + Math.Sin(a) * e.RadiusY));
                    }
                    yield return pts;
                    break;
                }
                case RectangleGeometry r:
                {
                    var b = r.Rect;
                    yield return new List<Point>
                    {
                        new(b.X, b.Y), new(b.Right, b.Y), new(b.Right, b.Bottom), new(b.X, b.Bottom),
                    };
                    break;
                }
                case LineGeometry l:
                    yield return new List<Point> { l.StartPoint, l.EndPoint };
                    break;
                case GeometryGroup group:
                    foreach (var child in group.Children)
                        foreach (var f in Flatten(child)) yield return f;
                    break;
                case PathGeometry path:
                    foreach (var fig in path.Figures) yield return FlattenFigure(fig);
                    break;
                default:
                {
                    // stream/combined/widened: walk the contour by arc length
                    double length = geometry.ContourLength;
                    if (length > 0)
                    {
                        int n = Math.Clamp((int)(length / 2), 8, 256);
                        var pts = new List<Point>();
                        for (int i = 0; i < n; i++)
                            if (geometry.TryGetPointAtDistance(length * i / n, out var p)) pts.Add(p);
                        if (pts.Count >= 2) yield return pts;
                    }
                    break;
                }
            }
        }

        private static List<Point> FlattenFigure(PathFigure fig)
        {
            var pts = new List<Point> { fig.StartPoint };
            var current = fig.StartPoint;
            foreach (var seg in fig.Segments)
            {
                switch (seg)
                {
                    case LineSegment line:
                        pts.Add(line.Point); current = line.Point; break;
                    case PolyLineSegment poly:
                        pts.AddRange(poly.Points);
                        if (poly.Points.Count > 0) current = poly.Points[^1];
                        break;
                    case BezierSegment bez:
                        for (int i = 1; i <= 16; i++)
                        {
                            double t = i / 16.0, u = 1 - t;
                            pts.Add(new Point(
                                u * u * u * current.X + 3 * u * u * t * bez.Point1.X + 3 * u * t * t * bez.Point2.X + t * t * t * bez.Point3.X,
                                u * u * u * current.Y + 3 * u * u * t * bez.Point1.Y + 3 * u * t * t * bez.Point2.Y + t * t * t * bez.Point3.Y));
                        }
                        current = bez.Point3; break;
                    case QuadraticBezierSegment quad:
                        for (int i = 1; i <= 12; i++)
                        {
                            double t = i / 12.0, u = 1 - t;
                            pts.Add(new Point(
                                u * u * current.X + 2 * u * t * quad.Point1.X + t * t * quad.Point2.X,
                                u * u * current.Y + 2 * u * t * quad.Point1.Y + t * t * quad.Point2.Y));
                        }
                        current = quad.Point2; break;
                    case ArcSegment arc:
                        // crude: straight to the end point (sketch mode trembles anyway)
                        pts.Add(arc.Point); current = arc.Point; break;
                }
            }
            return pts;
        }
    }
}

namespace System.Windows.Threading
{
    /// <summary>WPF dispatcher priorities, mapped to Avalonia's.</summary>
    public enum DispatcherPriority
    {
        Inactive, SystemIdle, ApplicationIdle, ContextIdle, Background,
        Input, Loaded, Render, DataBind, Normal, Send,
    }

    public static class DispatcherPriorityExtensions
    {
        public static Avalonia.Threading.DispatcherPriority ToAvalonia(this DispatcherPriority priority) => priority switch
        {
            DispatcherPriority.Inactive => Avalonia.Threading.DispatcherPriority.Inactive,
            DispatcherPriority.SystemIdle => Avalonia.Threading.DispatcherPriority.SystemIdle,
            DispatcherPriority.ApplicationIdle => Avalonia.Threading.DispatcherPriority.ApplicationIdle,
            DispatcherPriority.ContextIdle => Avalonia.Threading.DispatcherPriority.ContextIdle,
            DispatcherPriority.Background => Avalonia.Threading.DispatcherPriority.Background,
            DispatcherPriority.Input => Avalonia.Threading.DispatcherPriority.Input,
            DispatcherPriority.Loaded => Avalonia.Threading.DispatcherPriority.Loaded,
            DispatcherPriority.Render => Avalonia.Threading.DispatcherPriority.Render,
#pragma warning disable CS0618 // Avalonia marks DataBind obsolete, but it is exactly the WPF priority being mapped
            DispatcherPriority.DataBind => Avalonia.Threading.DispatcherPriority.DataBind,
#pragma warning restore CS0618
            DispatcherPriority.Send => Avalonia.Threading.DispatcherPriority.Send,
            _ => Avalonia.Threading.DispatcherPriority.Normal,
        };
    }

    /// <summary>Exists so `using System.Windows.Threading;` resolves; the real
    /// Dispatcher/DispatcherTimer are the Avalonia ones via global alias.</summary>
    public sealed class DispatcherOperation
    {
        internal DispatcherOperation() { }
    }
}

namespace Lagoon.Compat
{
    public static class WpfVisibilityExtensions
    {
        /// <summary>WPF IsVisibleChanged, via Avalonia's PropertyChanged.</summary>
        public static void OnIsVisibleChanged(this Control element, Action handler)
        {
            element.PropertyChanged += (_, e) =>
            {
                if (e.Property == Visual.IsVisibleProperty) handler();
            };
        }
    }
}
