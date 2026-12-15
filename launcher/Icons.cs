using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace LagoonLauncher;

/// <summary>
/// The launcher's icons, drawn as vector paths in the island's style (24 grid,
/// round caps, 1.8 stroke). Icon-font glyphs (Segoe MDL2/Fluent private use)
/// rendered as empty tofu boxes on machines without those fonts, so no glyph
/// is used anywhere: every button carries a real Path.
/// </summary>
internal enum IconKind
{
    Search, Plus, Refresh, Minimize, Maximize, Restore, Close,
    Star, Back, Play, Folder, Trash, Gamepad,
}

internal static class Icons
{
    private static Geometry GeometryOf(IconKind kind) => kind switch
    {
        IconKind.Gamepad => Group(Parse("M7 7 H17 Q20 7 21 11 L22 16 Q22 19 19 18 L16 15 H8 L5 18 Q2 19 2 16 L3 11 Q4 7 7 7 Z"),
            Parse("M6 11 H10 M8 9 V13"), new EllipseGeometry(new Point(16, 11), 0.6, 0.6), new EllipseGeometry(new Point(19, 13), 0.6, 0.6)),
        IconKind.Search => Group(
            new EllipseGeometry(new Point(11, 11), 7, 7),
            Line(16.5, 16.5, 21, 21)),
        IconKind.Plus => Parse("M12 5 V19 M5 12 H19"),
        IconKind.Refresh => Parse(
            "M21 12 a9 9 0 1 1 -2.64 -6.36 M21 3 v5 h-5"),
        IconKind.Minimize => Parse("M5 12 H19"),
        IconKind.Maximize => new RectangleGeometry(new Rect(5, 5, 14, 14), 2, 2),
        IconKind.Restore => Group(
            new RectangleGeometry(new Rect(9, 4, 11, 11), 2, 2),
            new RectangleGeometry(new Rect(4, 9, 11, 11), 2, 2)),
        IconKind.Close => Parse("M6 6 L18 18 M18 6 L6 18"),
        IconKind.Star => Parse(
            "M12 3 L14.7 8.6 L20.8 9.4 L16.3 13.6 L17.5 19.7 L12 16.7 " +
            "L6.5 19.7 L7.7 13.6 L3.2 9.4 L9.3 8.6 Z"),
        IconKind.Back => Parse("M19 12 H5 M11 6 L5 12 L11 18"),
        IconKind.Play => Parse("M8 5 L19 12 L8 19 Z"),
        IconKind.Folder => Parse(
            "M3 7 a2 2 0 0 1 2 -2 h4 l2 2 h8 a2 2 0 0 1 2 2 v8 " +
            "a2 2 0 0 1 -2 2 H5 a2 2 0 0 1 -2 -2 Z"),
        IconKind.Trash => Parse(
            "M4 7 H20 M9 7 V5 a1 1 0 0 1 1 -1 h4 a1 1 0 0 1 1 1 v2 " +
            "M6 7 l1 13 a1 1 0 0 0 1 1 h8 a1 1 0 0 0 1 -1 l1 -13 " +
            "M10 11 v6 M14 11 v6"),
        _ => Parse("M12 12 H12.01"),
    };

    private static Geometry Parse(string data) => Geometry.Parse(data);

    private static GeometryGroup Group(params Geometry[] parts)
    {
        var group = new GeometryGroup();
        foreach (var part in parts) group.Children.Add(part);
        return group;
    }

    private static LineGeometry Line(double x1, double y1, double x2, double y2) =>
        new(new Point(x1, y1), new Point(x2, y2));

    /// <summary>
    /// One icon at the given size. With no brush it binds to the host button's
    /// Foreground, so hover/pressed states recolour it together with the text.
    /// </summary>
    public static Viewbox View(IconKind kind, double size, Brush? brush = null, bool filled = false)
    {
        var path = new Path
        {
            Data = GeometryOf(kind),
            StrokeThickness = 1.8,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            SnapsToDevicePixels = true,
        };
        if (brush != null)
        {
            path.Stroke = brush;
            if (filled) path.Fill = brush;
        }
        else
        {
            var binding = new Binding("Foreground")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1),
            };
            path.SetBinding(Shape.StrokeProperty, binding);
            if (filled) path.SetBinding(Shape.FillProperty, binding);
        }
        return new Viewbox
        {
            Width = size, Height = size, Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = new Canvas { Width = 24, Height = 24, Children = { path } },
        };
    }

    /// <summary>Icon + text, centred on one line; the text inherits the button's font.</summary>
    public static StackPanel Label(IconKind kind, string text, double iconSize = 16, bool filled = false)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        row.Children.Add(View(kind, iconSize, filled: filled));
        row.Children.Add(new TextBlock
        {
            Text = text,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });
        return row;
    }
}
