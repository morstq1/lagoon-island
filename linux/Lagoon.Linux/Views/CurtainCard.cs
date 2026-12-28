using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Lagoon.Services;

namespace Lagoon.Views;

/// <summary>
/// The edge card the island tucks behind: a small translucent card flush with
/// the screen edge — character, clock, unread badge. The window is exactly
/// the card, so clicks beside it land in the program underneath; on X11 the
/// input shape is the rounded card itself, corners included.
/// Motion (apple-design / animate): 1:1 tracking with the grab offset kept,
/// velocity handed from the drag into the spring, interruptible at any point
/// (grab it mid-flight and it follows from where it is), exit the way it
/// entered, and a plain fade under reduced motion.
/// </summary>
public sealed class CurtainCard : Window
{
    private readonly Border _card;
    private readonly CharacterView _character = new();
    private readonly TextBlock _time = new()
    {
        FontSize = 13, FontWeight = FontWeight.SemiBold,
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
    };
    private readonly Border _badge;
    private readonly TextBlock _badgeText = new()
    {
        FontSize = 10.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White,
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
    };

    private int _edge = 1;
    private double _homeX, _homeY;          // DIPs, where the card rests
    private double _x, _y;                  // DIPs, current (presentation) place
    private double _velX, _velY;
    private bool _springing;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private DateTime _lastTick;

    private bool _pressed, _dragging;
    private Point _pressCursor, _pressPlace;
    private readonly List<(DateTime T, Point P)> _samples = new();

    /// <summary>Click, or a committed pull away from the edge: bring the island back.</summary>
    public event Action? RestoreRequested;

    public CurtainCard()
    {
        SystemDecorations = SystemDecorations.None;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        CanResize = false;
        ShowActivated = false;
        Title = "Lagoon";

        _badge = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#006ED1")),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(6, 1),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            IsVisible = false,
            Child = _badgeText,
        };
        var stack = new StackPanel
        {
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Spacing = 2,
        };
        _character.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
        stack.Children.Add(_character);
        stack.Children.Add(_time);
        stack.Children.Add(_badge);

        _card = new Border
        {
            CornerRadius = new CornerRadius(18),
            BorderThickness = new Thickness(1),
            Child = stack,
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        Content = _card;

        _card.PointerPressed += OnPressed;
        _card.PointerMoved += OnMoved;
        _card.PointerReleased += OnReleased;
        _timer.Tick += OnTick;
        Opened += (_, _) => ApplyInputShape();
    }

    private double Scaling => RenderScaling <= 0 ? 1 : RenderScaling;

    /// <summary>Show (or re-place) the card. Slides in from the edge unless reduced motion.</summary>
    public void ShowAt(double x, double y, double w, double h, int edge, double opacity,
        string character, string time, int unread, bool dark)
    {
        _edge = edge;
        _homeX = x; _homeY = y;
        Width = w; Height = h;
        _character.Kind = character;
        _card.Background = new SolidColorBrush(dark
            ? Color.FromArgb((byte)(255 * opacity), 0x10, 0x10, 0x14)
            : Color.FromArgb((byte)(255 * opacity), 0xF4, 0xF4, 0xF7));
        _card.BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
        _time.Foreground = dark ? Brushes.White : Brushes.Black;
        Update(time, unread);

        bool wasVisible = IsVisible;
        if (!wasVisible)
        {
            // enter from the edge it lives on, at the card's own width out
            _x = Motion.Reduced ? x : x + edge * (w + 8);
            _y = y;
            _velX = _velY = 0;
            Opacity = Motion.Reduced ? 0 : 1;
            Place();
            Show();
            ApplyInputShape();
        }
        if (Motion.Reduced)
        {
            _x = _homeX; _y = _homeY;
            Place();
            FadeTo(1);
        }
        else StartSpring(0, 0);
    }

    public void Update(string time, int unread)
    {
        _time.Text = time;
        _badge.IsVisible = unread > 0;
        _badgeText.Text = unread > 99 ? "99+" : unread.ToString();
    }

    public void HideCard()
    {
        _timer.Stop();
        _springing = false;
        Hide();
    }

    private void Place() =>
        Position = new PixelPoint((int)Math.Round(_x * Scaling), (int)Math.Round(_y * Scaling));

    private void ApplyInputShape()
    {
        // clicks beside the card (and in its rounded corners) pass through
        var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle != IntPtr.Zero)
            X11Native.SetInputShapeRounded(handle,
                (int)Math.Round(Width * Scaling), (int)Math.Round(Height * Scaling),
                (int)Math.Round(18 * Scaling));
    }

    // ------------------------------------------------------------------ motion

    private void StartSpring(double velX, double velY)
    {
        _velX = velX; _velY = velY;
        _springing = true;
        _lastTick = DateTime.UtcNow;
        _timer.Start();
    }

    private void FadeTo(double to)
    {
        // reduced motion: opacity only, no travel
        var anim = new Avalonia.Animation.Animation
        {
            Duration = TimeSpan.FromMilliseconds(180),
            Children =
            {
                new Avalonia.Animation.KeyFrame
                {
                    Cue = new Avalonia.Animation.Cue(0),
                    Setters = { new Avalonia.Styling.Setter(OpacityProperty, Opacity) },
                },
                new Avalonia.Animation.KeyFrame
                {
                    Cue = new Avalonia.Animation.Cue(1),
                    Setters = { new Avalonia.Styling.Setter(OpacityProperty, to) },
                },
            },
        };
        _ = anim.RunAsync(this);
    }

    private void OnTick(object? sender, EventArgs e)
    {
        var now = DateTime.UtcNow;
        double dt = Math.Clamp((now - _lastTick).TotalSeconds, 0.001, 1.0 / 30);
        _lastTick = now;
        if (!_springing) { _timer.Stop(); return; }
        // drawer spring: stiffness 300, damping 30 (≈ Apple damping 0.87 at response 0.36)
        const double k = 300, c = 30;
        _velX += (-k * (_x - _homeX) - c * _velX) * dt;
        _velY += (-k * (_y - _homeY) - c * _velY) * dt;
        _x += _velX * dt;
        _y += _velY * dt;
        Place();
        if (Math.Abs(_x - _homeX) < 0.4 && Math.Abs(_y - _homeY) < 0.4
            && Math.Abs(_velX) < 6 && Math.Abs(_velY) < 6)
        {
            _x = _homeX; _y = _homeY;
            Place();
            _springing = false;
            _timer.Stop();
        }
    }

    // ------------------------------------------------------------------ drag

    private Point CursorDip(PointerEventArgs e)
    {
        var p = e.GetPosition(this);
        return new Point(_x + p.X, _y + p.Y);
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_card).Properties.IsLeftButtonPressed) return;
        // interruptible: grab it wherever it currently is, velocity and all
        _springing = false;
        _timer.Stop();
        _pressed = true;
        _dragging = false;
        _pressCursor = CursorDip(e);
        _pressPlace = new Point(_x, _y);
        _samples.Clear();
        _samples.Add((DateTime.UtcNow, _pressCursor));
        e.Pointer.Capture(_card);
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (!_pressed || !e.GetCurrentPoint(_card).Properties.IsLeftButtonPressed) return;
        var c = CursorDip(e);
        var d = c - _pressCursor;
        if (!_dragging && Math.Abs(d.X) < 5 && Math.Abs(d.Y) < 5) return;
        _dragging = true;
        _samples.Add((DateTime.UtcNow, c));
        if (_samples.Count > 16) _samples.RemoveAt(0);
        // 1:1 tracking, grab offset kept; past the edge it rubber-bands
        double targetX = _pressPlace.X + d.X;
        double past = (targetX - _homeX) * _edge;
        if (past > 0)
            targetX = _homeX + _edge * (past * 72 * 0.55 / (72 + 0.55 * Math.Abs(past)));
        _x = targetX;
        _y = _pressPlace.Y;   // the card only travels sideways
        Place();
    }

    private Vector Velocity()
    {
        var recent = _samples.Where(s => (DateTime.UtcNow - s.T).TotalMilliseconds < 90).ToList();
        if (recent.Count < 2) return new Vector();
        double secs = Math.Max(0.012, (recent[^1].T - recent[0].T).TotalSeconds);
        return (recent[^1].P - recent[0].P) / secs;
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_pressed) return;
        _pressed = false;
        e.Pointer.Capture(null);
        if (!_dragging)
        {
            RestoreRequested?.Invoke();   // a plain click brings the island back
            return;
        }
        _dragging = false;
        var v = Velocity();
        double dx = _x - _homeX;
        if (CurtainGesture.CardPullCommits(dx, v.X, _edge))
        {
            RestoreRequested?.Invoke();
            return;
        }
        // weak pull: spring back, carrying the release velocity (no seam)
        if (Motion.Reduced)
        {
            _x = _homeX; _y = _homeY;
            Place();
        }
        else StartSpring(v.X, 0);
    }
}
