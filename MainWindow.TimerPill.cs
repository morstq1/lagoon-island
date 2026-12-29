using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The second island (3.1.0): while music plays, a running timer or pomodoro gets its
/// own little pill beside the main one — the same side-pill mechanism as the Discord
/// call — instead of fighting the music for the folded pill. A click opens the timer.
/// When no music plays the timer keeps its usual place inside the pill.
/// </summary>
public partial class MainWindow
{
    private Border? _timerPill;
    private TextBlock? _timerPillTime, _timerPillIcon;
    private bool _timerPillShown;

    /// <summary>Every 250 ms (from UpdateLive, after the Discord pill): show, update or hide.</summary>
    private void UpdateTimerPill()
    {
        bool want = _timer.Active && _lastMedia?.IsPlaying == true
                    && !_hidden && !_fullscreenHidden && !_recording.IsRecording && IsLoaded;
        if (!want)
        {
            if (_timerPillShown) FadeTimerPill(false);
            return;
        }
        EnsureTimerPill();
        _timerPillIcon!.Text = _timer.Kind == TimerKind.Pomodoro ? "\uE7C1" : "\uE823";
        _timerPillIcon.Foreground = _timer.Kind == TimerKind.Pomodoro && !_timer.PomodoroWork
            ? (Brush)FindResource("AccentBlue") : (Brush)FindResource("Accent");
        string text = _timer.Display + (_timer.Running ? "" : L.T(" · пауза"));
        if (_timerPillTime!.Text != text) _timerPillTime.Text = text;
        _timerPill!.ToolTip = L.T("Таймер · нажмите, чтобы открыть");
        if (!PlaceBeside(_timerPill, SideTaken)) { if (_timerPillShown) FadeTimerPill(false); return; }
        if (!_timerPillShown) FadeTimerPill(true);
    }

    private void EnsureTimerPill()
    {
        if (_timerPill != null) return;
        _sideLayer ??= new Canvas();
        if (_sideLayer.Parent == null) Root.Children.Add(_sideLayer);

        _timerPillIcon = new TextBlock
        {
            FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 6, 0),
        };
        _timerPillTime = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _timerPillTime.SetResourceReference(TextBlock.ForegroundProperty, "Fg");

        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(_timerPillIcon);
        row.Children.Add(_timerPillTime);
        _timerPill = new Border
        {
            CornerRadius = new CornerRadius(20), Padding = new Thickness(8, 5, 12, 5), Child = row, Opacity = 0,
            Cursor = Cursors.Hand, BorderThickness = new Thickness(1),
            RenderTransformOrigin = new Point(0, 0.5), RenderTransform = new ScaleTransform(0.6, 0.6),
            Visibility = Visibility.Collapsed,
        };
        _timerPill.SetResourceReference(Border.BackgroundProperty, "IslandBg");
        _timerPill.SetResourceReference(Border.BorderBrushProperty, "GlassRim");
        _timerPill.MouseLeftButtonUp += (_, _) => OpenTab(TabTimer);
        _sideLayer.Children.Add(_timerPill);
    }

    private void FadeTimerPill(bool show)
    {
        if (_timerPill == null) return;
        _timerPillShown = show;
        if (show) _timerPill.Visibility = Visibility.Visible;
        var fade = new DoubleAnimation(show ? 1 : 0, TimeSpan.FromMilliseconds(show ? 200 : 160));
        if (!show) fade.Completed += (_, _) => { if (!_timerPillShown) _timerPill.Visibility = Visibility.Collapsed; };
        _timerPill.BeginAnimation(OpacityProperty, fade);
        var pop = new DoubleAnimation(show ? 1 : 0.7, TimeSpan.FromMilliseconds(show ? 380 : 160))
        { EasingFunction = show ? new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseOut } : null };
        ((ScaleTransform)_timerPill.RenderTransform).BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        ((ScaleTransform)_timerPill.RenderTransform).BeginAnimation(ScaleTransform.ScaleYProperty, pop);
    }

    /// <summary>Width the timer island takes beside the main one (for the key pill after it).</summary>
    private double TimerSideTaken => _timerPillShown && _timerPill != null ? _timerPill.DesiredSize.Width + 8 : 0;
}
