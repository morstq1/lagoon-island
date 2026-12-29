using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// "Moments": the island is born from a point at launch, a
/// notification lands on it like a drop, a second timer lives in a bubble
/// beside the pill (click swaps the timers), and the countdown digits roll
/// like a drum. All of it respects the motion setting: off / reduced /
/// static island = no moment animation at all.
/// </summary>
public partial class MainWindow
{
    private TimerService _timer2 = new();
    private Border? _timerBubble;
    private TextBlock? _timerBubbleText;
    private string _timerBigShown = "";

    // ------------------------------------------------------------------ born from a point

    /// <summary>At launch the pill grows out of a point on a spring, instead of just being there.</summary>
    private void BornFromPoint()
    {
        if (MotionOff || _settings.Hidden) return;
        var size = TargetSize(Mode.Compact);
        _w.Snap(24);
        _h.Snap(24);
        Island.Width = 24;
        Island.Height = 24;
        Island.Opacity = 0;
        MorphTo(size);
        Island.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
        Kick(2);
    }

    // ------------------------------------------------------------------ notification drop

    /// <summary>A notification falls onto the pill like a drop: it squashes wide, then springs back.</summary>
    private void ToastDrop()
    {
        if (MotionNow != MotionKind.Expressive) return;
        _sx.Velocity += 2.6;
        _sy.Velocity -= 2.6;
        _y.Velocity += 55;
        Kick(3);
        StartRendering();
    }

    // ------------------------------------------------------------------ second timer bubble

    /// <summary>Starts a countdown: the main timer when free, otherwise the second one in the bubble.</summary>
    private void StartCountdown(TimeSpan span)
    {
        var t = _timer.Active && _timer.Kind == TimerKind.Timer ? _timer2 : _timer;
        t.SetKind(TimerKind.Timer);
        t.SetDuration(span);
        t.Start();
        if (ReferenceEquals(t, _timer2)) BubblePop();
        RenderTimer();
        UpdateLive();
    }

    private void InitSecondTimer()
    {
        _timer2.Finished += (title, text) =>
        {
            FireEventFx(IslandEvent.TimerDone);
            ShowToast("", title, text, () => OpenTab(TabTimer), (Brush)FindResource("Accent"), ms: 6000, keep: true);
            UpdateLive();
        };
        _timerBubbleText = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _timerBubble = new Border
        {
            Background = (Brush)FindResource("ChipBg"),
            CornerRadius = new CornerRadius(13),
            Padding = new Thickness(9, 3, 9, 3),
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            Visibility = Visibility.Collapsed,
            Child = _timerBubbleText,
            ToolTip = L.T("Второй таймер. Нажмите, чтобы поменять таймеры местами"),
        };
        _timerBubble.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            SwapTimers();
        };
        // in the pill's right stack, before the weather
        if (CompactWeather.Parent is StackPanel right)
        {
            int at = right.Children.IndexOf((UIElement)CompactWeather.Parent);
            // CompactWeather sits in a Grid inside the stack; put the bubble before that grid
            var grid = (UIElement)CompactWeather.Parent;
            right.Children.Insert(right.Children.IndexOf(grid), _timerBubble);
        }
    }

    /// <summary>The bubble stretches out of the pill when the second timer starts.</summary>
    private void BubblePop()
    {
        if (_timerBubble == null || MotionOff) return;
        var st = new ScaleTransform(0.4, 0.4);
        _timerBubble.RenderTransformOrigin = new Point(0, 0.5);
        _timerBubble.RenderTransform = st;
        var ease = new SpringEase { DampingRatio = MotionNow == MotionKind.Expressive ? 0.55 : 0.9 };
        var dur = TimeSpan.FromMilliseconds(460);
        st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.4, 1, dur) { EasingFunction = ease });
        st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.4, 1, dur) { EasingFunction = ease });
    }

    /// <summary>Click on the bubble: the two timers trade places, the bubble one becomes the main.</summary>
    private void SwapTimers()
    {
        (_timer, _timer2) = (_timer2, _timer);
        BubblePop();
        Kick(2);
        RenderTimer();
        UpdateLive();
    }

    /// <summary>Called from the live tick: the second timer counts and its bubble follows.</summary>
    private void TickSecondTimer()
    {
        _timer2.Tick();
        if (_timerBubble == null || _timerBubbleText == null) return;
        bool show = _timer2.Active && _mode == Mode.Compact;
        _timerBubble.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show) _timerBubbleText.Text = _timer2.Display;
    }

    // ------------------------------------------------------------------ drum digits

    /// <summary>The big countdown digits roll like a drum when the second changes.</summary>
    private void DrumDigits(string shown)
    {
        if (shown == _timerBigShown) return;
        bool first = _timerBigShown.Length == 0;
        _timerBigShown = shown;
        TimerBig.Text = shown;
        if (first || MotionOff) return;
        var tt = new TranslateTransform();
        TimerBig.RenderTransform = tt;
        tt.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(-9, 0, TimeSpan.FromMilliseconds(240))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            });
        TimerBig.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(240)));
    }

    // ------------------------------------------------------------------ hidden debug panel

    private Window? _debugPanel;
    private TextBlock? _debugStats;
    private System.Windows.Threading.DispatcherTimer? _debugTimer;
    private double _springScale = 1;   // debug: spring stiffness multiplier, live

    /// <summary>Ctrl+Alt+Shift+D: FPS, frame time, CPU/GPU/RAM and live spring/glass sliders.</summary>
    private void ToggleDebugPanel()
    {
        if (_debugPanel is { IsVisible: true }) { _debugPanel.Hide(); _debugTimer?.Stop(); return; }
        if (_debugPanel == null)
        {
            var stack = new StackPanel { Margin = new Thickness(18) };
            stack.Children.Add(new TextBlock { Text = "Lagoon · debug", FontSize = 15, FontWeight = FontWeights.SemiBold });
            _debugStats = new TextBlock { FontSize = 12.5, Margin = new Thickness(0, 10, 0, 6), LineHeight = 19 };
            stack.Children.Add(_debugStats);

            void Slider(string label, double min, double max, double value, Action<double> set)
            {
                var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
                var name = new TextBlock { Text = label, Width = 150, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
                var val = new TextBlock { Width = 52, FontSize = 12, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                var slider = new Slider { Minimum = min, Maximum = max, Value = value, VerticalAlignment = VerticalAlignment.Center };
                void Show() => val.Text = slider.Value.ToString("0.##");
                slider.ValueChanged += (_, e) => { set(e.NewValue); Show(); };
                Show();
                DockPanel.SetDock(name, Dock.Left);
                DockPanel.SetDock(val, Dock.Right);
                row.Children.Add(name);
                row.Children.Add(val);
                row.Children.Add(slider);
                stack.Children.Add(row);
            }

            Slider("Spring stiffness ×", 0.3, 2.5, 1, v =>
            {
                _springScale = v;
                MorphSprings(grow: true);
                _w.Stiffness *= v; _h.Stiffness *= v;
                Kick(3);
            });
            Slider("Spring damping ×", 0.3, 2.5, 1, v =>
            {
                MorphSprings(grow: true);
                _w.Damping *= v; _h.Damping *= v;
                Kick(3);
            });
            Slider("Glass lens", 0, 100, _settings.GlassLens, v => GlassRimChanged(x => _settings.GlassLens = x, v));
            Slider("Glass depth", 0, 100, _settings.GlassDepth, v => GlassRimChanged(x => { _settings.GlassDepth = x; _settings.GlassLensDepth = x; }, v));
            Slider("Glass rainbow", 0, 100, _settings.GlassRainbow, v => GlassRimChanged(x => _settings.GlassRainbow = x, v));
            Slider("Glass matte", 0, 100, _settings.GlassMatte, v => GlassRimChanged(x => _settings.GlassMatte = x, v));
            Slider("Jelly (squash)", 0.8, 1.25, 1, v => { _sx.Target = _sy.Target = v; StartRendering(); });

            _debugPanel = new Window
            {
                Title = "Lagoon debug", Width = 380, SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterScreen, Topmost = true,
                ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Content = stack,
            };
            _debugPanel.SetResourceReference(Window.BackgroundProperty, "IslandBg");
            _debugPanel.SetResourceReference(Window.ForegroundProperty, "Fg");
            _debugTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _debugTimer.Tick += (_, _) => RefreshDebugStats();
        }
        _debugPanel.Show();
        RefreshDebugStats();
        _debugTimer?.Start();
    }

    private void RefreshDebugStats()
    {
        if (_debugStats == null) return;
        var st = _stats.Last;
        double fps = _perfFrames > 0 && _perfSum > 0 ? _perfFrames / _perfSum : 0;
        double frameMs = _perfFrames > 0 ? _perfSum / _perfFrames * 1000 : 0;
        _debugStats.Text =
            $"Island FPS (moving): {fps:0} · frame {frameMs:0.0} ms · worst {_perfWorst * 1000:0} ms\n" +
            (st == null ? "CPU/GPU/RAM: sampling…\n"
                        : $"CPU {st.Cpu:0}% · GPU {st.Gpu:0}% · RAM {st.RamUsedGb:0.0}/{st.RamTotalGb:0.0} GB\n") +
            $"Motion: {MotionNow} · lite {(Lite ? "on" : "off")} · battery {(GlassOnBattery ? "yes" : "no")}\n" +
            $"Springs: w {_w.Stiffness:0}/{_w.Damping:0.0} · h {_h.Stiffness:0}/{_h.Damping:0.0} · ×{_springScale:0.##}";
    }
}
