// Shim controls in the WPF namespaces. The global aliases point the plain
// names (Border, StackPanel, ...) at the Avalonia types — see GlobalUsings.cs
// for why — so these subclasses surface only fully qualified
// (System.Windows.Controls.Border) or if the coordinator drops an alias.
// They add the WPF members Avalonia controls lack: Visibility, ToolTip as a
// property, LayoutTransform (approximated by RenderTransform).
//
// The one control here that is meant to be used for real is InkCanvas:
// Avalonia has no ink canvas, and the screenshot editor needs one. It is
// referenced from XAML as
//   xmlns:ink="clr-namespace:System.Windows.Controls"
//   <ink:InkCanvas x:Name="Ink" .../>
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace System.Windows.Controls
{
    /// <summary>Shared WPF-member mixin behaviour, as a base for shim controls.</summary>
    public abstract class WpfControl : Control
    {
        public double ActualWidth => Bounds.Width;
        public double ActualHeight => Bounds.Height;

        public Visibility Visibility
        {
            get => IsVisible ? Visibility.Visible : Visibility.Collapsed;
            set => IsVisible = value == Visibility.Visible;
        }

        public object? ToolTip
        {
            get => Avalonia.Controls.ToolTip.GetTip(this);
            set => Avalonia.Controls.ToolTip.SetTip(this, value);
        }

        /// <summary>Approximated with RenderTransform: no layout space is
        /// reserved for the transformed size (a real difference from WPF).</summary>
        public ITransform? LayoutTransform
        {
            get => RenderTransform;
            set => RenderTransform = value;
        }
    }

    // NOTE: these derive from the Avalonia controls directly (not WpfControl)
    // so layout/template behaviour is Avalonia's; the WPF members are repeated
    // via the small interface below being intentionally absent — fully
    // qualified shim controls are a compile aid, not the runtime path.
    public class StackPanel : Avalonia.Controls.StackPanel { }
    public class Grid : Avalonia.Controls.Grid { }
    public class Border : Avalonia.Controls.Border { }
    public class Canvas : Avalonia.Controls.Canvas { }
    public class DockPanel : Avalonia.Controls.DockPanel { }
    public class WrapPanel : Avalonia.Controls.WrapPanel { }
    public class TextBlock : Avalonia.Controls.TextBlock { }
    public class TextBox : Avalonia.Controls.TextBox { }
    public class Button : Avalonia.Controls.Button { }
    public class CheckBox : Avalonia.Controls.CheckBox { }
    public class RadioButton : Avalonia.Controls.RadioButton { }
    public class ComboBox : Avalonia.Controls.ComboBox { }
    public class ListBox : Avalonia.Controls.ListBox { }
    public class Slider : Avalonia.Controls.Slider { }
    public class ProgressBar : Avalonia.Controls.ProgressBar { }
    public class ScrollViewer : Avalonia.Controls.ScrollViewer { }
    public class Image : Avalonia.Controls.Image { }
    public class Label : Avalonia.Controls.Label { }
    public class Viewbox : Avalonia.Controls.Viewbox { }
    public class MenuItem : Avalonia.Controls.MenuItem { }
    public class ContextMenu : Avalonia.Controls.ContextMenu { }

    public enum InkCanvasEditingMode { None, Ink, GestureOnly, InkAndGesture, Select, EraseByPoint, EraseByStroke }

    /// <summary>What the next stroke means. Ink/EraseByStroke are WPF's;
    /// Arrow/Text/Crop are Lagoon additions for the screenshot editor.</summary>
    public enum InkTool { Pen, Marker, Eraser, Arrow, Text, Crop }

    public sealed class StrokeCollectedEventArgs : EventArgs
    {
        public StrokeCollectedEventArgs(Ink.Stroke stroke) => Stroke = stroke;
        public Ink.Stroke Stroke { get; }
    }

    /// <summary>
    /// A minimal ink surface: freehand strokes (pen/marker), erase-by-stroke,
    /// arrows, text labels and a crop rectangle, drawn in code. Coordinates
    /// are the control's own (the editor sizes it to the picture's pixels and
    /// scales it with a Viewbox, exactly as the WPF InkCanvas was used).
    /// </summary>
    public class InkCanvas : Control
    {
        public ObservableCollection<Ink.Stroke> Strokes { get; } = new();
        public List<Ink.TextAnnotation> Texts { get; } = new();
        public Ink.DrawingAttributes DefaultDrawingAttributes { get; set; } = new();
        public InkCanvasEditingMode EditingMode { get; set; } = InkCanvasEditingMode.Ink;
        public InkTool Tool { get; set; } = InkTool.Pen;
        /// <summary>Text placed by the Text tool (set by the editor).</summary>
        public string PendingText { get; set; } = "";
        public double PendingTextSize { get; set; } = 28;

        public event EventHandler<StrokeCollectedEventArgs>? StrokeCollected;
        /// <summary>The crop rectangle was dragged out (control coordinates).</summary>
        public event Action<Rect>? CropSelected;
        public event Action<Ink.TextAnnotation>? TextPlaced;

        private Ink.Stroke? _current;
        private Point _start;
        private Rect? _cropPreview;

        public InkCanvas()
        {
            Strokes.CollectionChanged += (_, _) => InvalidateVisual();
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            var p = e.GetPosition(this);
            _start = p;
            e.Pointer.Capture(this);
            switch (EffectiveTool)
            {
                case InkTool.Eraser:
                    EraseAt(p);
                    break;
                case InkTool.Text:
                    if (!string.IsNullOrEmpty(PendingText))
                    {
                        var note = new Ink.TextAnnotation(PendingText, p, DefaultDrawingAttributes.Color, PendingTextSize);
                        Texts.Add(note);
                        TextPlaced?.Invoke(note);
                        InvalidateVisual();
                    }
                    break;
                case InkTool.Crop:
                    _cropPreview = new Rect(p, p);
                    break;
                default:
                    _current = new Ink.Stroke(DefaultDrawingAttributes.Clone(), EffectiveTool == InkTool.Arrow);
                    _current.Points.Add(p);
                    Strokes.Add(_current);
                    break;
            }
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            var p = e.GetPosition(this);
            if (EffectiveTool == InkTool.Eraser && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                EraseAt(p);
            else if (_cropPreview != null)
            {
                _cropPreview = new Rect(_start, p).Normalize();
                InvalidateVisual();
            }
            else if (_current != null)
            {
                if (_current.IsArrow)
                {
                    if (_current.Points.Count == 1) _current.Points.Add(p);
                    else _current.Points[1] = p;
                }
                else if (((Vector)(_current.Points[^1] - p)).Length > 1.5)
                {
                    _current.Points.Add(p);
                }
                InvalidateVisual();
            }
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            e.Pointer.Capture(null);
            if (_cropPreview is { } crop)
            {
                _cropPreview = null;
                InvalidateVisual();
                if (crop.Width > 4 && crop.Height > 4) CropSelected?.Invoke(crop);
            }
            if (_current != null)
            {
                var done = _current;
                _current = null;
                StrokeCollected?.Invoke(this, new StrokeCollectedEventArgs(done));
            }
            e.Handled = true;
        }

        private InkTool EffectiveTool => EditingMode == InkCanvasEditingMode.EraseByStroke
            ? InkTool.Eraser
            : Tool;

        private void EraseAt(Point p)
        {
            for (int i = Strokes.Count - 1; i >= 0; i--)
            {
                foreach (var q in Strokes[i].Points)
                {
                    if (((Vector)(q - p)).Length <= Math.Max(8, Strokes[i].Attributes.Width))
                    {
                        Strokes.RemoveAt(i);
                        break;
                    }
                }
            }
            for (int i = Texts.Count - 1; i >= 0; i--)
                if (Texts[i].Bounds.Contains(p)) Texts.RemoveAt(i);
            InvalidateVisual();
        }

        /// <summary>Draw strokes and text into a context (used to render the
        /// edited picture at full resolution).</summary>
        public void DrawInk(DrawingContext dc)
        {
            foreach (var stroke in Strokes) stroke.Draw(dc);
            foreach (var note in Texts) note.Draw(dc);
        }

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            // a transparent fill so the whole surface takes the pointer
            context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
            DrawInk(context);
            if (_cropPreview is { } crop)
            {
                context.DrawRectangle(new Avalonia.Media.SolidColorBrush(Color.FromArgb(0x30, 0x0A, 0x84, 0xFF)),
                    new Avalonia.Media.Pen(Brushes.White, 1.5) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) }, crop);
            }
        }
    }
}

namespace System.Windows.Controls.Primitives
{
    public abstract class RangeBase : Avalonia.Controls.Primitives.RangeBase { }
    public class ToggleButton : Avalonia.Controls.Primitives.ToggleButton { }
    public class Thumb : Avalonia.Controls.Primitives.Thumb { }
    public class ScrollBar : Avalonia.Controls.Primitives.ScrollBar { }
    public class Popup : Avalonia.Controls.Primitives.Popup { }
}

namespace System.Windows.Shapes
{
    public class Rectangle : Avalonia.Controls.Shapes.Rectangle { }
    public class Ellipse : Avalonia.Controls.Shapes.Ellipse { }
    public class Line : Avalonia.Controls.Shapes.Line { }
    public class Polygon : Avalonia.Controls.Shapes.Polygon { }
    public class Polyline : Avalonia.Controls.Shapes.Polyline { }

    /// <summary>Shape Path with WPF's separate stroke caps.</summary>
    public class Path : Avalonia.Controls.Shapes.Path
    {
        public PenLineCap StrokeStartLineCap { get => StrokeLineCap; set => StrokeLineCap = value; }
        public PenLineCap StrokeEndLineCap { get => StrokeLineCap; set => StrokeLineCap = value; }
    }
}

namespace System.Windows.Documents
{
    public class Run : Avalonia.Controls.Documents.Run
    {
        public Run() { }
        public Run(string text) { Text = text; }
    }


    /// <summary>WPF TextElement attached properties, mapped to Avalonia's
    /// Documents.TextElement where it exists.</summary>
    public static class TextElement
    {
        public static AvaloniaProperty ForegroundProperty => Avalonia.Controls.Documents.TextElement.ForegroundProperty;
        public static AvaloniaProperty FontFamilyProperty => Avalonia.Controls.Documents.TextElement.FontFamilyProperty;
        public static AvaloniaProperty FontSizeProperty => Avalonia.Controls.Documents.TextElement.FontSizeProperty;
        public static AvaloniaProperty FontWeightProperty => Avalonia.Controls.Documents.TextElement.FontWeightProperty;

        public static FontFamily GetFontFamily(Control element)
            => element.GetValue(Avalonia.Controls.Documents.TextElement.FontFamilyProperty) ?? Lagoon.Compat.WpfFonts.Ui;

        public static void SetFontFamily(Control element, FontFamily value)
            => element.SetValue(Avalonia.Controls.Documents.TextElement.FontFamilyProperty, value);

        public static IBrush? GetForeground(Control element)
            => element.GetValue(Avalonia.Controls.Documents.TextElement.ForegroundProperty);

        public static void SetForeground(Control element, IBrush? value)
            => element.SetValue(Avalonia.Controls.Documents.TextElement.ForegroundProperty, value);
    }
}

namespace System.Windows.Ink
{
    public enum StylusTip { Ellipse, Rectangle }

    public sealed class DrawingAttributes
    {
        public Color Color { get; set; } = Colors.Black;
        public double Width { get; set; } = 2;
        public double Height { get; set; } = 2;
        public bool FitToCurve { get; set; }
        public bool IsHighlighter { get; set; }
        public StylusTip StylusTip { get; set; } = StylusTip.Ellipse;
        public DrawingAttributes Clone() => (DrawingAttributes)MemberwiseClone();
    }

    /// <summary>One freehand stroke, or an arrow (two points).</summary>
    public sealed class Stroke
    {
        public Stroke(DrawingAttributes attributes, bool isArrow = false)
        { Attributes = attributes; IsArrow = isArrow; }

        public DrawingAttributes Attributes { get; }
        public bool IsArrow { get; }
        public List<Point> Points { get; } = new();

        public void Draw(DrawingContext dc)
        {
            if (Points.Count == 0) return;
            var brush = new Avalonia.Media.SolidColorBrush(Attributes.Color);
            double w = Math.Max(1, Attributes.Width);
            var pen = new Avalonia.Media.Pen(brush, w) { LineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

            if (IsArrow && Points.Count >= 2)
            {
                var a = Points[0];
                var b = Points[1];
                dc.DrawLine(pen, a, b);
                double angle = Math.Atan2(b.Y - a.Y, b.X - a.X);
                double head = Math.Max(12, w * 4);
                foreach (double spread in new[] { 2.65, -2.65 })
                {
                    var tip = new Point(b.X + head * Math.Cos(angle + spread), b.Y + head * Math.Sin(angle + spread));
                    dc.DrawLine(pen, b, tip);
                }
                return;
            }

            if (Points.Count == 1)
            {
                dc.DrawEllipse(brush, null, Points[0], w / 2, w / 2);
                return;
            }

            var geometry = new Media.StreamGeometry();
            using (var ctx = geometry.Open())
            {
                ctx.BeginFigure(Points[0], false, false);
                // quadratic smoothing through midpoints, like WPF's FitToCurve
                for (int i = 1; i < Points.Count - 1; i++)
                {
                    var mid = new Point((Points[i].X + Points[i + 1].X) / 2, (Points[i].Y + Points[i + 1].Y) / 2);
                    ctx.QuadraticBezierTo(Points[i], mid, true, true);
                }
                ctx.LineTo(Points[^1], true, true);
            }
            dc.DrawGeometry(null, pen, geometry);
        }
    }

    /// <summary>A text label placed on the picture.</summary>
    public sealed class TextAnnotation
    {
        public TextAnnotation(string text, Point position, Color color, double size)
        { Text = text; Position = position; Color = color; Size = size; }

        public string Text { get; set; }
        public Point Position { get; set; }
        public Color Color { get; set; }
        public double Size { get; set; }

        public Rect Bounds
        {
            get
            {
                var ft = Format();
                return new Rect(Position.X, Position.Y - ft.Height, ft.Width, ft.Height);
            }
        }

        private Media.FormattedText Format() => new(Text, System.Globalization.CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight, new Typeface(Lagoon.Compat.WpfFonts.Ui, FontStyle.Normal, FontWeight.Bold),
            Size, new Avalonia.Media.SolidColorBrush(Color));

        public void Draw(DrawingContext dc)
        {
            var ft = Format();
            dc.DrawText(ft, new Point(Position.X, Position.Y - ft.Height));
        }
    }
}
