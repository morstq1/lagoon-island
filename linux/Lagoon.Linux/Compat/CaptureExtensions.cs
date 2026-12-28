// WPF CaptureMouse/IsMouseCaptured поверх Avalonia pointer capture.
// Захват делается последним указателем, который остров видел (WpfInput.LastPressed);
// если нажатия ещё не было, захват честно не происходит.
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Input;

namespace Lagoon.Compat;

public static class CaptureExtensions
{
    private static readonly ConditionalWeakTable<Control, object> Captured = new();

    public static bool CaptureMouse(this Control control)
    {
        var pointer = WpfInput.LastPressed?.Pointer;
        if (pointer == null) return false;
        pointer.Capture(control);
        Captured.AddOrUpdate(control, new object());
        return true;
    }

    public static void ReleaseMouseCapture(this Control control)
    {
        WpfInput.LastPressed?.Pointer.Capture(null);
        Captured.Remove(control);
    }

    public static bool IsMouseCaptured(this Control control) => Captured.TryGetValue(control, out _);

    public static bool IsMouseCaptureWithin(this Control control)
    {
        if (control.IsMouseCaptured()) return true;
        foreach (var child in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(control))
            if (child is Control c && c.IsMouseCaptured()) return true;
        return false;
    }

    /// <summary>WPF PointToScreen: точка элемента в экранных координатах (DIP).</summary>
    public static Avalonia.Point PointFromScreenDip(this Avalonia.Visual visual, Avalonia.Point screenDip)
    {
        var origin = visual.PointToScreenDip(new Avalonia.Point(0, 0));
        return new Avalonia.Point(screenDip.X - origin.X, screenDip.Y - origin.Y);
    }

    public static Avalonia.Point PointToScreenDip(this Avalonia.Visual visual, Avalonia.Point point)
    {
        var top = TopLevel.GetTopLevel(visual);
        var inWindow = Avalonia.VisualExtensions.TranslatePoint(visual, point, top as Avalonia.Visual ?? visual) ?? point;
        if (top is Window w)
            return new Avalonia.Point(w.Position.X / Math.Max(0.1, w.RenderScaling) + inWindow.X,
                                      w.Position.Y / Math.Max(0.1, w.RenderScaling) + inWindow.Y);
        return inWindow;
    }

}

public static class WithExtensions
{
    /// <summary>Object initializer после фабричного вызова: WpfBrush.Radial(...).With(b => b.Opacity = ...).</summary>
    public static T With<T>(this T value, Action<T> configure) { configure(value); return value; }
}

public static class TranslateExtensions
{
    /// <summary>WPF TranslatePoint (не-null): Avalonia возвращает null вне дерева — тогда сама точка.</summary>
    public static Avalonia.Point TranslatePointDip(this Avalonia.Visual visual, Avalonia.Point point, Avalonia.Visual relativeTo) =>
        Avalonia.VisualExtensions.TranslatePoint(visual, point, relativeTo) ?? point;

    /// <summary>WPF BringIntoView.</summary>
    public static void BringIntoView(this Avalonia.Controls.Control control)
    {
        for (Avalonia.Visual? v = control; v != null; v = Avalonia.VisualTree.VisualExtensions.GetVisualParent(v))
        {
            if (v is Avalonia.Controls.ScrollViewer viewer)
            {
                var at = Avalonia.VisualExtensions.TranslatePoint(control, new Avalonia.Point(0, 0), viewer);
                if (at is { } p)
                    viewer.Offset = new Avalonia.Vector(viewer.Offset.X,
                        Math.Clamp(viewer.Offset.Y + p.Y, 0, Math.Max(0, viewer.Extent.Height - viewer.Viewport.Height)));
                return;
            }
        }
    }

    /// <summary>WPF ScrollViewer.ScrollToBottom/Top.</summary>
    public static void ScrollToBottom(this Avalonia.Controls.ScrollViewer viewer) =>
        viewer.Offset = new Avalonia.Vector(viewer.Offset.X, Math.Max(0, viewer.Extent.Height - viewer.Viewport.Height));
    public static void ScrollToTop(this Avalonia.Controls.ScrollViewer viewer) =>
        viewer.Offset = new Avalonia.Vector(viewer.Offset.X, 0);

    /// <summary>WPF IsAncestorOf.</summary>
    public static bool IsAncestorOf(this Avalonia.Visual ancestor, Avalonia.Visual descendant)
    {
        for (Avalonia.Visual? v = descendant; v != null; v = Avalonia.VisualTree.VisualExtensions.GetVisualParent(v))
            if (ReferenceEquals(v, ancestor)) return true;
        return false;
    }
}

public static class ScaleExtensions
{
    /// <summary>WPF-стиль bar.ScaleX: масштаб по X через RenderTransform (origin из XAML).</summary>
    public static void SetScaleX(this Avalonia.Controls.Control control, double value)
    {
        if (control.RenderTransform is not Avalonia.Media.ScaleTransform st)
        {
            st = new Avalonia.Media.ScaleTransform(1, 1);
            control.RenderTransform = st;
        }
        st.ScaleX = value;
    }
}
