using Path = Avalonia.Controls.Shapes.Path;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Lagoon.Services;

namespace Lagoon.Views;

/// <summary>
/// Full-screen overlay over a frozen screenshot: drag to select a region,
/// or (colour mode) click a pixel with a magnifier.
/// </summary>
public sealed class RegionPicker : Window
{
    private enum Mode { Region, Color }

    private readonly BitmapSource _desktop;
    private readonly Mode _mode;
    private readonly double _scale; // physical px per DIP
    private readonly Canvas _canvas = new();
    private readonly Path _dim = new() { Fill = new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0)), IsHitTestVisible = false };
    private readonly Rectangle _frame = new()
    {
        Stroke = Brushes.White, StrokeThickness = 2, RadiusX = 6, RadiusY = 6,
        IsHitTestVisible = false, IsVisible = false,
    };
    private readonly Border _label = new()
    {
        Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x1C, 0x1C, 0x1E)),
        CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 4, 9, 4),
        IsHitTestVisible = false, IsVisible = false,
    };
    private readonly TextBlock _labelText = new() { Foreground = Brushes.White, FontSize = 12 };

    // colour mode
    private readonly Border _loupe = new()
    {
        Width = 128, Height = 128, CornerRadius = new CornerRadius(64),
        BorderBrush = Brushes.White, BorderThickness = new Thickness(3), IsHitTestVisible = false,
    };
    private readonly ImageBrush _loupeBrush;

    private Point? _start;
    private readonly TaskCompletionSource<object?> _result = new();

    private RegionPicker(BitmapSource desktop, Mode mode)
    {
        _desktop = desktop;
        _mode = mode;

        SystemDecorations = SystemDecorations.None;
        CanResize = false;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Brushes.Black;
        Cursor = Cursors.Cross;

        // the whole virtual desktop: union of every screen (physical pixels).
        // On Wayland a client cannot place a window over the whole desktop or
        // even learn other monitors' geometry reliably — the compositor decides;
        // this is exact on X11 and best-effort on Wayland.
        var screens = Screens.All;
        var bounds = screens.Count > 0
            ? screens.Select(s => s.Bounds).Aggregate((a, b) => a.Union(b))
            : new PixelRect(0, 0, desktop.PixelSize.Width, desktop.PixelSize.Height);
        double scaling = Screens.Primary?.Scaling ?? 1;
        Position = bounds.Position;
        Width = bounds.Width / scaling;
        Height = bounds.Height / scaling;
        _scale = desktop.PixelSize.Width / Width;

        var image = new Image { Source = desktop, Width = Width, Height = Height, Stretch = Stretch.Fill };
        System.Windows.Media.RenderOptions.SetBitmapScalingMode(image, System.Windows.Media.BitmapScalingMode.HighQuality);
        _canvas.Children.Add(image);
        _canvas.Children.Add(_dim);
        _canvas.Children.Add(_frame);
        _label.Child = _labelText;
        _canvas.Children.Add(_label);

        // Avalonia ImageBrush has no Viewbox; the loupe swaps in a CroppedBitmap per move
        _loupeBrush = new ImageBrush(desktop) { Stretch = Stretch.Fill };
        Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(_loupe, BitmapInterpolationMode.None);   // crisp pixels in the loupe

        if (mode == Mode.Color)
        {
            var grid = new Grid();
            grid.Children.Add(new Border { CornerRadius = new CornerRadius(62), Background = _loupeBrush });
            grid.Children.Add(new Rectangle { Width = 9, Height = 9, Stroke = Brushes.White, StrokeThickness = 1.5 });
            _loupe.Child = grid;
            _loupe.Effect = WpfEffect.DropShadow(blurRadius: 16, shadowDepth: 2, opacity: 0.5);
            _canvas.Children.Add(_loupe);
            _dim.Fill = Brushes.Transparent;
        }
        UpdateDim(new Rect());

        Content = _canvas;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Finish(null); };
        PointerReleased += (_, e) => { if (e.InitialPressMouseButton == MouseButton.Right) Finish(null); };
        PointerPressed += OnDown;
        PointerMoved += OnMove;
        PointerReleased += OnUp;
        Loaded += (_, _) => { Activate(); Focus(); };
        Closed += (_, _) => _result.TrySetResult(null);
    }

    public static async Task<(BitmapSource Image, Int32Rect Rect)?> PickRegionAsync(BitmapSource desktop)
    {
        var w = new RegionPicker(desktop, Mode.Region);
        w.Show();
        return await w._result.Task as (BitmapSource, Int32Rect)?;
    }

    public static async Task<Color?> PickColorAsync(BitmapSource desktop)
    {
        var w = new RegionPicker(desktop, Mode.Color);
        w.Show();
        return await w._result.Task as Color?;
    }

    private void UpdateDim(Rect hole)
    {
        Geometry full = new RectangleGeometry(new Rect(0, 0, Width, Height));
        _dim.Data = hole.Width <= 0
            ? full
            : new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(hole, 6, 6));
    }

    private void OnDown(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_canvas).Properties.IsLeftButtonPressed) return;
        if (_mode == Mode.Color)
        {
            Finish(PixelAt(e.GetPosition(_canvas)));
            return;
        }
        _start = e.GetPosition(_canvas);
        e.Pointer.Capture(this);
    }

    private void OnMove(object? sender, PointerEventArgs e)
    {
        var p = e.GetPosition(_canvas);

        if (_mode == Mode.Color)
        {
            const double zoomPx = 15;
            int lx = Math.Clamp((int)(p.X * _scale - zoomPx / 2), 0, Math.Max(0, _desktop.PixelSize.Width - (int)zoomPx));
            int ly = Math.Clamp((int)(p.Y * _scale - zoomPx / 2), 0, Math.Max(0, _desktop.PixelSize.Height - (int)zoomPx));
            var piece = new RenderTargetBitmap(new PixelSize((int)zoomPx, (int)zoomPx));
            using (var dc = piece.CreateDrawingContext())
                dc.DrawImage(new CroppedBitmap(_desktop, new PixelRect(lx, ly, (int)zoomPx, (int)zoomPx)), new Rect(0, 0, zoomPx, zoomPx));
            _loupeBrush.Source = piece;
            Canvas.SetLeft(_loupe, p.X + 18);
            Canvas.SetTop(_loupe, p.Y + 18);
            var c = PixelAt(p);
            _labelText.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            _label.Background = new SolidColorBrush(c);
            _labelText.Foreground = (c.R * 0.3 + c.G * 0.59 + c.B * 0.11) > 140 ? Brushes.Black : Brushes.White;
            _label.IsVisible = true;
            Canvas.SetLeft(_label, p.X + 40);
            Canvas.SetTop(_label, p.Y + 152);
            return;
        }

        if (_start is not Point s) return;
        var r = new Rect(s, p);
        _frame.IsVisible = true;
        _frame.Width = r.Width;
        _frame.Height = r.Height;
        Canvas.SetLeft(_frame, r.X);
        Canvas.SetTop(_frame, r.Y);
        UpdateDim(r);

        _labelText.Text = $"{Math.Round(r.Width * _scale)} × {Math.Round(r.Height * _scale)}";
        _label.IsVisible = true;
        Canvas.SetLeft(_label, r.X);
        Canvas.SetTop(_label, Math.Max(0, r.Y - 30));
    }

    private void OnUp(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left) return;
        if (_mode == Mode.Color || _start is not Point s) return;
        e.Pointer.Capture(null);
        var r = new Rect(s, e.GetPosition(_canvas));
        if (r.Width < 4 || r.Height < 4)
        {
            Finish(null);
            return;
        }

        int pxX = (int)Math.Round(r.X * _scale), pxY = (int)Math.Round(r.Y * _scale);
        var px = new Int32Rect(pxX, pxY,
            Math.Min((int)Math.Round(r.Width * _scale), _desktop.PixelSize.Width - pxX),
            Math.Min((int)Math.Round(r.Height * _scale), _desktop.PixelSize.Height - pxY));
        Finish((CaptureService.Crop(_desktop, px), px));
    }

    private Color PixelAt(Point p)
    {
        int x = Math.Clamp((int)(p.X * _scale), 0, _desktop.PixelSize.Width - 1);
        int y = Math.Clamp((int)(p.Y * _scale), 0, _desktop.PixelSize.Height - 1);
        var px = new byte[4];
        var buffer = System.Runtime.InteropServices.Marshal.AllocHGlobal(4);
        try
        {
            _desktop.CopyPixels(new PixelRect(x, y, 1, 1), buffer, 4, 4);
            System.Runtime.InteropServices.Marshal.Copy(buffer, px, 0, 4);
        }
        finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(buffer); }
        return Color.FromRgb(px[2], px[1], px[0]);   // BGRA8888
    }

    private void Finish(object? value)
    {
        _result.TrySetResult(value);
        Close();
    }
}
