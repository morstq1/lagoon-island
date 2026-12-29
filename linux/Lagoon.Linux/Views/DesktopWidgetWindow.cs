using Path = Avalonia.Controls.Shapes.Path;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using System.Windows.Media.Media3D;
using Lagoon.Services;

namespace Lagoon.Views;

/// <summary>
/// What the glass of a widget is made of. Image: the blurred desktop picture (the window is see-through,
/// it casts a soft shadow; the refracting rim was a Windows shader — see GlassEffect). Live: Windows blurs
/// whatever is behind, live; on Linux this asks the compositor for blur via TransparencyLevelHint, which
/// X11 compositors may honour and Wayland ones usually ignore. Solid: no see-through at all.
/// </summary>
public enum GlassKind { Image, Live, Solid }

/// <summary>The layers of one widget card (on the desktop or as a preview in the gallery).</summary>
public sealed class WidgetCard
{
    public const double Radius = 26;
    /// <summary>How far beyond the card the desktop picture reaches, for the lens to pull in at the rim.</summary>
    public const double Band = 18;

    public Border Card { get; }
    public Grid Body { get; }
    /// <summary>The corner radius of this card (Windows' own, smaller one when Windows rounds the window).</summary>
    public double CornerRadius { get; private set; } = Radius;
    private readonly Grid _layers;
    private readonly Border _tint, _scrim, _hover, _edge, _sheen, _rim;
    private readonly Rectangle _backdrop;
    private readonly Ellipse _light;
    private readonly Canvas _lightHost;
    private readonly TranslateTransform _lightAt = new();
    private readonly GlassEffect? _glass;
    private WidgetTheme _theme = WidgetThemes.All[0];
    private GlassKind _kind = GlassKind.Solid;

    /// <summary>width/height NaN: the card fills its window (desktop); a number: a fixed-size preview.</summary>
    public WidgetCard(double width = double.NaN, double height = double.NaN)
    {
        _backdrop = new Rectangle { Margin = new Thickness(-Band), IsHitTestVisible = false, IsVisible = false };
        // the picture is a third of the screen's size: drawn larger, it must be smoothed, not stepped
        System.Windows.Media.RenderOptions.SetBitmapScalingMode(_backdrop, System.Windows.Media.BitmapScalingMode.Linear);
        _glass = GlassEffect.TryCreate();   // always null on Linux: plain blurred picture, no lens
        // (Windows also set _backdrop.Effect = _glass and a BitmapCache so the shader didn't rerun
        // every frame; neither exists in Avalonia)
        // keeps the text readable whatever the wallpaper: darker over light pictures, lighter over dark ones
        _scrim = new Border { IsHitTestVisible = false };
        _tint = new Border();
        _hover = new Border { Background = Brushes.White, Opacity = 0, IsHitTestVisible = false };
        Body = new Grid();   // holds the views (each with its own colour wash and content)
        _edge = new Border { IsHitTestVisible = false };
        _sheen = new Border { IsHitTestVisible = false };
        _light = new Ellipse { Width = 280, Height = 280, IsHitTestVisible = false, RenderTransform = _lightAt,
                               Fill = WpfBrush.Radial(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF)) };
        _lightHost = new Canvas { IsHitTestVisible = false, Opacity = 0 };
        _lightHost.Children.Add(_light);
        _rim = new Border { CornerRadius = new CornerRadius(Radius), BorderThickness = new Thickness(1), IsHitTestVisible = false };

        _layers = new Grid();
        // the scrim goes over the theme's tint: whatever the tint adds, the text keeps its contrast
        foreach (var l in new Control[] { _backdrop, _tint, _scrim, _hover, Body, _edge, _sheen, _lightHost, _rim }) _layers.Children.Add(l);
        // ClipToBounds would cut a rectangle: the card is cut to its rounded shape instead
        _layers.SizeChanged += (_, e) =>
        {
            _layers.Clip = new RectangleGeometry(new Rect(e.NewSize), CornerRadius, CornerRadius);
            if (_glass != null) _glass.Geometry = new Point4D(e.NewSize.Width + 2 * Band, e.NewSize.Height + 2 * Band, Band, Radius);
        };

        Card = new Border { Width = width, Height = height, CornerRadius = new CornerRadius(Radius), Child = _layers, Background = Brushes.Transparent };
        Avalonia.Controls.Documents.TextElement.SetFontFamily(Card, new FontFamily("Inter, Segoe UI Variable Text, Segoe UI, DejaVu Sans, sans-serif"));
        Card.SetResourceReference(Avalonia.Controls.Documents.TextElement.ForegroundProperty, "WFg");

        Card.PointerEntered += (_, e) => Hover(true, e.GetPosition(_layers));
        Card.PointerExited += (_, _) => Hover(false, null);
        Card.PointerMoved += (_, e) => Hover(true, e.GetPosition(_layers));
        // a press lights the glass up a little, like touching it
        Card.PointerPressed += (_, e) => { if (e.GetCurrentPoint(Card).Properties.IsLeftButtonPressed) Flash(true); };
        Card.PointerReleased += (_, e) => { if (e.InitialPressMouseButton == MouseButton.Left) Flash(false); };
        Apply(_theme, GlassKind.Solid);
    }

    public WidgetTheme Theme => _theme;

    /// <summary>
    /// No shadow under the text: for cards that animate (a shadow effect is redrawn with everything under it each
    /// frame) and whose own dark colour already carries white text.
    /// </summary>
    public bool NoTextShadow { get; set; }
    public GlassKind Kind => _kind;

    /// <summary>A different corner radius (the clip, the rim, the lens follow).</summary>
    public void SetCornerRadius(double r)
    {
        CornerRadius = r;
        Card.CornerRadius = _rim.CornerRadius = new CornerRadius(r);
        var size = new Size(_layers.Bounds.Width, _layers.Bounds.Height);
        if (size.Width > 0) _layers.Clip = new RectangleGeometry(new Rect(size), r, r);
    }

    /// <summary>Hover changes (for the window's shadow).</summary>
    public event Action<bool>? Hovered;

    private bool _hovering;

    /// <summary>
    /// The pointer over the glass: it brightens a touch, a soft glint follows the pointer and the rim's light
    /// turns towards it (with inertia). Also used by tests to show the hover look without moving the mouse.
    /// </summary>
    public void Hover(bool on, Point? at)
    {
        if (on != _hovering)
        {
            _hovering = on;
            var d = TimeSpan.FromMilliseconds(Motion.Reduced ? 1 : 200);
            _hover.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(on ? 0.05 : 0, d));
            _lightHost.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(on ? 1 : 0, TimeSpan.FromMilliseconds(Motion.Reduced ? 1 : on ? 220 : 420)));
            Hovered?.Invoke(on);
        }
        if (at is { } p)
        {
            _lightAt.X = p.X - 140; _lightAt.Y = p.Y - 140;
            var c = new Point(_layers.Bounds.Width / 2, _layers.Bounds.Height / 2);
            Vector v = p - c;
            if (v.Length > 1) LightTo(v.Normalize());
        }
        else if (!on) LightTo(DefaultLight);
    }

    private static readonly Vector DefaultLight = new(-0.45, -0.89);
    private Vector _lightDir = DefaultLight, _lightTarget = DefaultLight;
    private bool _lightMoving;

    private void LightTo(Vector target)
    {
        _lightTarget = target;
        if (_glass == null) return;
        if (Motion.Reduced) { _lightDir = target; PushLight(); return; }
        if (!_lightMoving) { _lightMoving = true; CompositionTarget.Rendering += StepLight; }
    }

    /// <summary>The window closed: the light stops where it is.</summary>
    public void StopLight()
    {
        if (!_lightMoving) return;
        _lightMoving = false;
        CompositionTarget.Rendering -= StepLight;
    }

    // the light turns towards the pointer with inertia; nothing runs once it got there
    private void StepLight(object? sender, EventArgs e)
    {
        _lightDir += (_lightTarget - _lightDir) * 0.12;
        if (((Vector)(_lightTarget - _lightDir)).Length < 0.01) { _lightDir = _lightTarget; _lightMoving = false; CompositionTarget.Rendering -= StepLight; }
        PushLight();
    }

    private void PushLight()
    {
        if (_glass == null) return;
        var l = _glass.Light;
        _glass.Light = new Point4D(_lightDir.X, _lightDir.Y, l.Z, 0);
    }

    /// <summary>The press is over (also after a drag, which swallows the button's release).</summary>
    public void Unpress() => Flash(false);

    private void Flash(bool down)
    {
        var a = new DoubleAnimation(down ? 0.12 : _hovering ? 0.05 : 0, TimeSpan.FromMilliseconds(down ? 90 : 360)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        _hover.BeginAnimation(UIElement.OpacityProperty, a);
    }

    /// <summary>strength 0..1 (0.5 = the theme as designed): how deep the tint of the glass is.</summary>
    public void Apply(WidgetTheme t, GlassKind kind, double strength = 0.5)
    {
        _theme = t; _kind = kind;
        bool seeThrough = kind != GlassKind.Solid;
        double f = 0.3 + Math.Clamp(strength, 0, 1) * 1.4;
        static Color Mul(Color c, double f) => Color.FromArgb((byte)Math.Clamp(c.A * f, 6, 250), c.R, c.G, c.B);
        _tint.Background = seeThrough ? WpfBrush.Linear(Mul(t.A, f), Mul(t.B, f), 90) : WpfBrush.Linear(Opaque(t.Fallback), Opaque(Mix(t.Fallback, t.B)), 90);
        _backdrop.IsVisible = kind == GlassKind.Image ;
        if (kind != GlassKind.Image) _scrim.Background = null;
        var r = Card.Resources;
        r["WFg"] = new SolidColorBrush(t.Fg);
        r["WDim"] = new SolidColorBrush(t.Dim);
        r["WFill"] = new SolidColorBrush(t.Fill);
        r["WTrack"] = new SolidColorBrush(t.Track);
        byte edge = (byte)(kind == GlassKind.Image ? 0x10 : t.LightText ? 0x26 : 0x50);   // the shader already bends the rim: only a hint here
        _edge.Background = new RadialGradientBrush
        {
            RadiusX = new RelativeScalar(0.72, RelativeUnit.Relative), RadiusY = new RelativeScalar(0.72, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.62), new GradientStop(Color.FromArgb(edge, 255, 255, 255), 1.0) },
        };
        _sheen.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromArgb(0x22, 255, 255, 255), 0), new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.42) },
        };
        byte rimTop = (byte)(kind == GlassKind.Image ? 0x70 : 0xB4);
        _rim.BorderBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(rimTop, 255, 255, 255), 0), new GradientStop(Color.FromArgb(0x22, 255, 255, 255), 0.4),
                new GradientStop(Color.FromArgb(0x12, 255, 255, 255), 0.62), new GradientStop(Color.FromArgb(0x60, 255, 255, 255), 1),
            },
        };
        // white text on glass gets a barely-there shadow
        Body.Effect = t.LightText && seeThrough && !NoTextShadow ? WpfEffect.DropShadow(blurRadius: 6, shadowDepth: 0, opacity: 0.3) : null;
    }

    private static Color Opaque(Color c) => Color.FromRgb(c.R, c.G, c.B);
    private static Color Mix(Color a, Color b) => Color.FromArgb(a.A, (byte)((a.R * 3 + b.R) / 4), (byte)((a.G * 3 + b.G) / 4), (byte)((a.B * 3 + b.B) / 4));

    /// <summary>
    /// The piece of the blurred desktop picture behind the card (source pixels, already widened by the band),
    /// how strongly the rim bends it, and the scrim that keeps text readable.
    /// </summary>
    private BitmapSource? _backdropSource, _clearSource;
    private Rect _backdropRect, _clearRect;

    public void SetBackdrop(BitmapSource? picture, BitmapSource? clear, Rect sourcePx, double refraction, Color scrim)
    {
        if (picture == null || _kind != GlassKind.Image) { _backdrop.Fill = null; _backdropSource = null; return; }
        // Avalonia ImageBrush has no Viewbox: crop the piece out instead (cached per source+rect)
        if (!ReferenceEquals(_backdropSource, picture) || _backdropRect != sourcePx)
        {
            _backdropSource = picture; _backdropRect = sourcePx;
            _backdrop.Fill = new ImageBrush(Crop(picture, sourcePx)) { Stretch = Stretch.Fill };
        }
        if (_glass != null)
        {
            if (clear != null && (!ReferenceEquals(_clearSource, clear) || _clearRect != sourcePx))
            {
                _clearSource = clear; _clearRect = sourcePx;
                _glass.Clear = new ImageBrush(Crop(clear, sourcePx)) { Stretch = Stretch.Fill };
            }
            double k = Math.Clamp(refraction, 0, 1);
            _glass.Lens = new Point4D(10 + 8 * k, 14 * k, 1.6 * k, 1.3);
            _glass.Light = new Point4D(_lightDir.X, _lightDir.Y, 0.62, 0);
        }
        // a little lighter at the top, deeper at the bottom: reads as tinted glass, not a flat grey plate
        _scrim.Background = scrim.A == 0 ? null : WpfBrush.Linear(Color.FromArgb((byte)(scrim.A * 0.94), scrim.R, scrim.G, scrim.B), Color.FromArgb((byte)Math.Min(240, scrim.A * 1.08), scrim.R, scrim.G, scrim.B), 90);
    }

    private static Bitmap Crop(BitmapSource picture, Rect sourcePx)
    {
        var px = new PixelRect(
            (int)Math.Round(sourcePx.X), (int)Math.Round(sourcePx.Y),
            Math.Max(1, (int)Math.Round(sourcePx.Width)), Math.Max(1, (int)Math.Round(sourcePx.Height)));
        px = px.Intersect(new PixelRect(picture.PixelSize));
        // ImageBrush only takes a Bitmap, not a CroppedBitmap: render the piece out
        var bmp = new RenderTargetBitmap(px.Size);
        using (var dc = bmp.CreateDrawingContext())
            dc.DrawImage(new CroppedBitmap(picture, px), new Rect(0, 0, px.Width, px.Height));
        return bmp;
    }

    /// <summary>Edit mode: the rim glows and breathes.</summary>
    public void Glow(bool on)
    {
        if (on && !Motion.Reduced)
            _rim.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.55, 1, TimeSpan.FromMilliseconds(700)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        else { _rim.BeginAnimation(UIElement.OpacityProperty, null); _rim.Opacity = 1; }
        _rim.BorderThickness = new Thickness(on ? 2 : 1);
    }
}

/// <summary>
/// One desktop widget. On Windows it lives on the desktop, under every window (owned by the desktop
/// window, HWND_BOTTOM); in edit mode it comes forward and can be dragged; opened ("expanded") it grows
/// on a spring into a bigger interactive card, comes to the front and takes the keyboard until you click
/// away. With Image or Solid glass the window is see-through and larger than the card by <see cref="Pad"/>
/// on every side, for the shadow: position and size of the widget are the card's (<see cref="CardX"/>
/// and friends), not the window's.
///
/// Linux honesty: Avalonia has no own-by-desktop / send-to-bottom / no-activate exstyle. On X11,
/// Position/Topmost work and the widget is a normal borderless window that other windows can cover only
/// if the WM stacks it below (not guaranteed). On Wayland the compositor may ignore absolute position
/// and Topmost entirely, and there is no desktop layer through Avalonia — widgets may float over other
/// windows or land wherever the compositor puts them. Edit/raised (Topmost + Activate) is the part that
/// behaves most like Windows.
/// </summary>
public sealed class DesktopWidgetWindow : Window
{
    public string Id { get; }
    public WidgetCard Card { get; }
    /// <summary>The content of the card, swapped between the small and the expanded view.</summary>
    public Grid Host => Card.Body;
    public WindowSpring Spring { get; }
    public GlassKind Kind { get; }
    public double Pad { get; }

    private readonly Border _remove, _shadowShape, _corner;
    private readonly DispatcherTimer _altWatch = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private DateTime _altSince;
    private readonly DropShadowEffect? _shadow;
    private bool _edit, _raised, _altDown;
    private IPointer? _cornerPointer;

    public event Action<DesktopWidgetWindow>? Moved;
    /// <summary>A drag began (from anywhere on the card, any time it isn't open), and the window moved during it.</summary>
    public event Action<DesktopWidgetWindow>? DragStarted;
    public event Action<DesktopWidgetWindow>? Dragging;
    /// <summary>A click (no drag) in edit mode: edit this widget.</summary>
    public event Action<DesktopWidgetWindow>? EditClicked;
    public event Action<DesktopWidgetWindow>? RemoveClicked;
    /// <summary>A click on the card (not on a button inside it), outside edit mode.</summary>
    public event Action<DesktopWidgetWindow>? Clicked;
    /// <summary>It lost the keyboard while open (you clicked somewhere else).</summary>
    public event Action<DesktopWidgetWindow>? ClickedAway;
    /// <summary>The card moved or changed size (the glass behind it must follow).</summary>
    public event Action<DesktopWidgetWindow>? BoundsChanged;
    /// <summary>Alt held down over the widget for a moment: edit the widgets.</summary>
    public event Action<DesktopWidgetWindow>? AltHeld;
    /// <summary>Alt+click on the card: cycle its size (3.1.0).</summary>
    public event Action<DesktopWidgetWindow>? AltClicked;
    /// <summary>The corner handle is dragged (pointer on screen, DIPs), and let go.</summary>
    public event Action<DesktopWidgetWindow, Point>? Resizing;
    public new event Action<DesktopWidgetWindow>? Resized;   // hides WindowBase.Resized, as in WPF

    public DesktopWidgetWindow(string id, double width, double height, GlassKind kind)
    {
        Id = id;
        Kind = kind;
        Pad = kind == GlassKind.Live ? 0 : 36;
        SystemDecorations = SystemDecorations.None;
        // Live glass asks the compositor to blur behind the window; the others are plain see-through
        TransparencyLevelHint = kind == GlassKind.Live
            ? new[] { WindowTransparencyLevel.Blur, WindowTransparencyLevel.Transparent, WindowTransparencyLevel.None }
            : new[] { WindowTransparencyLevel.Transparent, WindowTransparencyLevel.Blur, WindowTransparencyLevel.None };
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        CanResize = false;
        UseLayoutRounding = true;
        Width = width + 2 * Pad; Height = height + 2 * Pad;
        Title = "Lagoon widget";
        Spring = new WindowSpring(this, Pad);

        Card = new WidgetCard();
        // Windows rounds a live-blur window with its own radius (8 px at 100 %); kept so Live looks the same
        if (kind == GlassKind.Live) Card.SetCornerRadius(8);
        var minus = new Border { Width = 10, Height = 2.2, CornerRadius = new CornerRadius(1), Background = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _remove = new Border
        {
            Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Child = minus, Cursor = Cursors.Hand, IsVisible = false,
            Background = new SolidColorBrush(Color.FromRgb(0xE5, 0xE5, 0xEA)), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(7),
        };
        _remove.PointerReleased += (_, e) => { if (e.InitialPressMouseButton != MouseButton.Left) return; e.Handled = true; RemoveClicked?.Invoke(this); };

        // the resize corner (edit mode): an arc in the bottom-right corner, dragged to the size wanted
        var arc = new Path
        {
            Data = Geometry.Parse("M 2,16 A 14,14 0 0 0 16,2"), Stroke = Brushes.White, StrokeThickness = 3.2,
            Width = 18, Height = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Effect = WpfEffect.DropShadow(blurRadius: 6, shadowDepth: 0, opacity: 0.6),
        };
        _corner = new Border
        {
            Width = 30, Height = 30, Background = Brushes.Transparent, Child = arc, Cursor = Cursors.SizeNWSE, IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, Pad + 4, Pad + 4),
        };
        ToolTip.SetTip(_corner, L.T("Потяните, чтобы сменить размер"));
        _corner.PointerPressed += (_, e) => { e.Handled = true; _cornerPointer = e.Pointer; e.Pointer.Capture(_corner); };
        _corner.PointerMoved += (_, e) =>
        {
            if (e.Pointer.Captured != _corner) return;
            var p = this.PointToScreen(e.GetPosition(this));   // physical pixels
            double scaling = RenderScaling <= 0 ? 1 : RenderScaling;
            Resizing?.Invoke(this, new Point(p.X / scaling, p.Y / scaling));
        };
        _corner.PointerReleased += (_, e) =>
        {
            e.Handled = true;
            if (e.Pointer.Captured == _corner) { _cornerPointer?.Capture(null); Resized?.Invoke(this); }
        };

        // hold Alt over a widget: edit mode (checked only while the pointer is over it).
        // Windows polled the global Alt state; Linux has no global key query, so Alt is
        // tracked from this window's own pointer/key events (it must move or press once).
        _altWatch.Tick += (_, _) =>
        {
            if (!_altDown) { _altSince = default; return; }
            if (_altSince == default) _altSince = DateTime.Now;
            else if ((DateTime.Now - _altSince).TotalMilliseconds > 400 && !_edit) { _altSince = default; _altWatch.Stop(); AltHeld?.Invoke(this); }
        };

        // the shadow is cast by its own shape behind the card (an effect on the card would flatten the glass into
        // one bitmap); the shape is a little smaller than the card so no dark edge can show around it
        _shadowShape = new Border { CornerRadius = new CornerRadius(WidgetCard.Radius), Margin = new Thickness(Pad + 3), Background = Brushes.Black, IsHitTestVisible = false };
        if (kind != GlassKind.Live)
        {
            _shadow = WpfEffect.DropShadow(blurRadius: 30, shadowDepth: 7, direction: 270, opacity: 0.2);
            _shadowShape.Effect = _shadow;
        }
        else _shadowShape.IsVisible = false;
        Card.Card.Margin = new Thickness(Pad);
        _remove.Margin = new Thickness(Pad + 7);

        var root = new Grid();
        root.Children.Add(_shadowShape);
        root.Children.Add(Card.Card);
        root.Children.Add(_remove);
        root.Children.Add(_corner);
        Content = root;
        Card.Card.PointerEntered += (_, _) => { _altSince = default; _altWatch.Start(); };
        Card.Card.PointerExited += (_, _) => _altWatch.Stop();

        Card.Hovered += on =>
        {
            if (_shadow == null) return;
            var d = TimeSpan.FromMilliseconds(Motion.Reduced ? 1 : 220);
            _shadow.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(on ? 0.3 : 0.2, d));
            _shadow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(on ? 36 : 30, d));
        };

        // press: in edit mode it moves at once; otherwise a press that travels a few pixels becomes a drag and a
        // press that doesn't is a click (controls inside the card handle their own presses).
        // Windows used DragMove() (the OS drag loop); Avalonia's BeginMoveDrag only works from the press
        // itself, so the drag is manual: capture the pointer and follow it in screen pixels.
        Card.Card.PointerPressed += (_, e) =>
        {
            _altDown = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
            if (e.Handled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || _raised) return;
            _down = e.GetPosition(this);
            _downScreen = this.PointToScreen(_down.Value);
            _downPointer = e.Pointer;
            if (_edit) { e.Handled = true; BeginDrag(e); }
        };
        Card.Card.PointerMoved += (_, e) =>
        {
            _altDown = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
            if (_drag)
            {
                var now = this.PointToScreen(e.GetPosition(this));
                Position = new PixelPoint(
                    _dragStartPos.X + now.X - _downScreen.X,
                    _dragStartPos.Y + now.Y - _downScreen.Y);
                return;
            }
            if (_down is not { } d || _raised || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (((Vector)(e.GetPosition(this) - d)).Length > 6) BeginDrag(e);
        };
        Card.Card.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton != MouseButton.Left) return;
            bool click = _down != null && !_drag;
            if (_drag) EndDrag();
            _down = null;
            if (click && e.KeyModifiers.HasFlag(KeyModifiers.Alt)) { AltClicked?.Invoke(this); return; }
            if (!_edit && !e.Handled && click) Clicked?.Invoke(this);
        };
        Card.Card.PointerCaptureLost += (_, _) => { if (_drag) EndDrag(); };
        PositionChanged += (_, _) => { BoundsChanged?.Invoke(this); if (_drag) Dragging?.Invoke(this); };
        SizeChanged += (_, _) => BoundsChanged?.Invoke(this);
        Deactivated += (_, _) => { if (_raised) ClickedAway?.Invoke(this); };
        KeyDown += (_, e) =>
        {
            _altDown = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
            if (e.Key == Key.Escape && _raised) { e.Handled = true; ClickedAway?.Invoke(this); }
        };
        KeyUp += (_, e) => _altDown = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        Closed += (_, _) =>
        {
            Spring.Stop(); _altWatch.Stop(); Card.StopLight();
        };
        // Windows cut the live-glass window to a rounded region on every spring frame;
        // on Linux the card's own clip/rim does the rounding and the window stays rectangular
        // (transparent corners), so there is nothing to do here.
        Opened += (_, _) => SendToBottom();
    }

    public IntPtr Handle => TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;

    /// <summary>Window position in DIPs (WPF Left/Top); Avalonia's Position is physical pixels.
    /// On Wayland the compositor may ignore this.</summary>
    public double Left
    {
        get => Position.X / Scaling;
        set => Position = new PixelPoint((int)Math.Round(value * Scaling), Position.Y);
    }
    public double Top
    {
        get => Position.Y / Scaling;
        set => Position = new PixelPoint(Position.X, (int)Math.Round(value * Scaling));
    }
    private double Scaling => RenderScaling <= 0 ? 1 : RenderScaling;

    /// <summary>The card's place and size on screen (DIPs) — what the grid, the glass and the settings mean by "the widget".</summary>
    public double CardX { get => Left + Pad; set => Left = value - Pad; }
    public double CardY { get => Top + Pad; set => Top = value - Pad; }
    public double CardW => Width - 2 * Pad;
    public double CardH => Height - 2 * Pad;
    public Rect CardRect => new(CardX, CardY, CardW, CardH);

    private Point? _down;
    private PixelPoint _downScreen, _dragStartPos;
    private IPointer? _downPointer;
    private bool _drag;
    private Point _dragBefore;

    private void BeginDrag(PointerEventArgs e)
    {
        _dragBefore = new Point(Left, Top);
        _dragStartPos = Position;
        _drag = true;
        e.Pointer.Capture(Card.Card);
        DragStarted?.Invoke(this);
    }

    private void EndDrag()
    {
        _drag = false;
        _downPointer?.Capture(null);
        Card.Unpress();
        if (Math.Abs(Left - _dragBefore.X) + Math.Abs(Top - _dragBefore.Y) > 2) Moved?.Invoke(this);
        else if (_edit) EditClicked?.Invoke(this);
        else Moved?.Invoke(this);   // put it back on the grid, end the drag look
    }

    public void ApplyTheme(WidgetTheme t, double strength = 0.5) => Card.Apply(t, Kind, strength);

    /// <summary>The user's choice for all widgets: "on top of everything" instead of down on the desktop.</summary>
    public static bool OnTop { get; set; }

    /// <summary>Nobody can see it (covered, full screen, screen off …): animations hold still until it is seen again.</summary>
    public bool Paused
    {
        get => _paused;
        set { if (value == _paused) return; _paused = value; PausedChanged?.Invoke(value); }
    }
    private bool _paused;
    public event Action<bool>? PausedChanged;

    /// <summary>Edit mode: in front, glowing, draggable, with the "−" button. Otherwise: down on the desktop.</summary>
    public bool EditMode
    {
        get => _edit;
        set
        {
            _edit = value;
            _remove.IsVisible = value ;
            _corner.IsVisible = value ;
            Card.Card.Cursor = value ? Cursors.SizeAll : Cursors.Hand;
            Card.Glow(value);
            Front = value || _raised || OnTop;
        }
    }

    /// <summary>Open: in front of everything and able to take the keyboard (text boxes in the expanded view).
    /// Windows also cleared WS_EX_NOACTIVATE so it could take focus; Avalonia windows take focus normally,
    /// so this is just Front + Activate. The flip side: a non-raised widget can also take focus on click,
    /// which Windows prevented — known difference.</summary>
    public bool Raised
    {
        get => _raised;
        set
        {
            _raised = value;
            Front = value || _edit || OnTop;
            if (value && IsLoaded) Activate();
        }
    }

    /// <summary>Explorer may restart on Windows and the widget re-owned itself; on Linux there is no
    /// desktop window to be owned by, so this is a no-op kept for the caller's sake.</summary>
    public void EnsureOwned() { }

    /// <summary>
    /// In front of every window (edit mode, open, dragged) or back down on the desktop. On Linux this is
    /// Topmost on/off only: dropping Topmost does not send the window below others, and on Wayland even
    /// Topmost is the compositor's choice. Known difference from Windows.
    /// </summary>
    public bool Front
    {
        get => Topmost;
        set
        {
            if (value == Topmost) return;
            Topmost = value;
            if (!value) SendToBottom();
        }
    }

    /// <summary>No send-to-bottom through Avalonia (see Front); kept as a no-op for callers.</summary>
    public void SendToBottom() { }
}
