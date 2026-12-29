using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// 3.1.0 live pieces: the timer as a side pill while music plays, desktop snow,
/// the script line runner and the brightness slider in the control centre.
/// Everything external (scripts, brightnessctl, busctl) runs async off the UI thread.
/// </summary>
public partial class MainWindow
{
    // ------------------------------------------------------------------ timer side pill

    /// <summary>Music owns the pill and a timer is running: the timer moves beside it.</summary>
    private bool TimerBesideMusic =>
        _settings.TimerSidePill && _timer.Active && _lastMedia?.IsPlaying == true;

    /// <summary>Every 250 ms from UpdateLive, after the Discord pill (so they stack, not overlap).</summary>
    private void UpdateTimerPill()
    {
        bool want = TimerBesideMusic && !_hidden && !_fullscreenHidden && IsLoaded;
        if (!want)
        {
            if (_timerPillShown && _timerPill != null) { _timerPill.IsVisible = false; _timerPillShown = false; }
            return;
        }
        if (_timerPill == null)
        {
            _sideLayer ??= new Canvas();
            if (_sideLayer.Parent == null) Root.Children.Add(_sideLayer);
            var icon = new TextBlock
            {
                Text = "", FontFamily = (FontFamily)this.FindResource("IconFont"), FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 6, 0),
            };
            icon.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            _timerPillText = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            _timerPillText.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(icon);
            row.Children.Add(_timerPillText);
            _timerPill = Tip(new Border
            {
                CornerRadius = new CornerRadius(18), Padding = new Thickness(8, 5, 12, 5), Child = row,
                BorderThickness = new Thickness(1), Cursor = Cursors.Hand, IsVisible = false,
            }, L.T("Таймер · нажмите, чтобы открыть"));
            _timerPill.SetResourceReference(Border.BackgroundProperty, "IslandBg");
            _timerPill.SetResourceReference(Border.BorderBrushProperty, "GlassRim");
            _timerPill.PointerReleased += (_, _) => OpenTab(TabTimer);
            _sideLayer.Children.Add(_timerPill);
        }
        _timerPillText!.Text = _timer.Display + (_timer.Running ? "" : L.T(" · пауза"));
        if (!PlaceBeside(_timerPill, SideTaken))
        {
            if (_timerPillShown) { _timerPill.IsVisible = false; _timerPillShown = false; }
            return;
        }
        _timerPill.IsVisible = true;
        _timerPillShown = true;
    }

    // ------------------------------------------------------------------ desktop snow

    private void ApplyDesktopSnow()
    {
        if (!_settings.DesktopSnow || Settings.ReadOnly)
        {
            _snowTimer.Stop();
            _snowWindow?.Close();
            _snowWindow = null;
            _snowView = null;
            return;
        }
        if (_snowWindow != null) { _snowView!.Reduced = Lite; return; }
        var screen = Screens.Primary;
        double scaling = screen?.Scaling ?? 1;
        var bounds = screen?.Bounds ?? new Avalonia.PixelRect(0, 0, 1920, 1080);
        _snowView = new Views.DesktopSnowView { Reduced = Lite, IsHitTestVisible = false };
        _snowWindow = new Window
        {
            Title = "Lagoon snow",
            SystemDecorations = Avalonia.Controls.SystemDecorations.None,
            TransparencyLevelHint = [Avalonia.Controls.WindowTransparencyLevel.Transparent],
            Background = Brushes.Transparent,
            Topmost = true,
            ShowInTaskbar = false,
            ShowActivated = false,
            CanResize = false,
            Width = bounds.Width / scaling,
            Height = bounds.Height / scaling,
            Position = new Avalonia.PixelPoint(bounds.X, bounds.Y),
            Content = _snowView,
        };
        _snowWindow.Opened += (_, _) =>
        {
            // No compositor (bare X11/Xvfb): transparency is refused and the
            // window would be an opaque white sheet over the desktop. Close
            // instead of faking it; the settings caption says snow needs a
            // compositor.
            if (_snowWindow.ActualTransparencyLevel == Avalonia.Controls.WindowTransparencyLevel.None)
            {
                _snowWindow.Close();
                return;
            }
            // X11: an empty input shape — clicks fall through to the desktop exactly.
            // Wayland gives a normal app no such lever; the settings say so honestly.
            var handle = _snowWindow.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (handle != IntPtr.Zero && !LinuxEnv.IsWayland) X11Native.SetClickThrough(handle);
        };
        _snowWindow.Closed += (_, _) => { _snowTimer.Stop(); _snowWindow = null; _snowView = null; };
        _snowWindow.Show();
        if (!Lite) _snowTimer.Start();
        else _snowView.Step(0);   // Lite: one still frame, no timer at all
    }

    private void SnowTick()
    {
        if (_snowWindow == null || _snowView == null) { _snowTimer.Stop(); return; }
        bool show = !_fullscreenHidden && !_gameMode;
        if (_snowWindow.IsVisible != show) _snowWindow.IsVisible = show;
        if (show) _snowView.Step(0.05);
    }

    // ------------------------------------------------------------------ script line

    private void ApplyScriptLine()
    {
        _scriptTimer.Stop();
        if (!_settings.ScriptLineEnabled)
        {
            _scriptLineText = "";
            return;
        }
        _scriptTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(_settings.ScriptIntervalSec, 5, 3600));
        _scriptTimer.Start();
        _ = RunScriptLineAsync();
    }

    private async Task RunScriptLineAsync(bool force = false)
    {
        if (_scriptBusy) return;
        if (!force && !_settings.ScriptLineEnabled) return;
        var scripts = ScriptLine.ScriptsIn(_settings.ScriptFolder);
        if (scripts.Count == 0)
        {
            _scriptLineText = "";
            if (_scriptStatus != null)
                _scriptStatus.Text = _settings.ScriptFolder.Length == 0
                    ? L.T("Папка скриптов не выбрана.")
                    : L.T("В папке нет скриптов (исполняемых файлов или .sh).");
            return;
        }
        _scriptBusy = true;
        try
        {
            var script = scripts[_scriptNext++ % scripts.Count];
            var line = await ScriptLine.RunAsync(script, _settings.ScriptTimeoutSec);
            _scriptLineText = line;
            if (_scriptStatus != null) _scriptStatus.Text = line;
            UpdateLive();
        }
        finally { _scriptBusy = false; }
    }

    // ------------------------------------------------------------------ brightness

    private void InitBrightnessControl()
    {
        if (_brightnessSlider != null) return;
        if (PowerButtons.Parent is not StackPanel host) return;
        var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var label = new TextBlock
        {
            Text = "", FontFamily = (FontFamily)this.FindResource("IconFont"), FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 10, 0),
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        DockPanel.SetDock(label, Dock.Left);
        _brightnessSlider = new Views.Scrubber
        {
            Label = L.T("Яркость экрана"), Minimum = 1, Maximum = 100, Step = 1, Value = 70,
            Format = v => $"{v:0}%",
        };
        _brightnessSlider.ValueChanged += async (_, e) =>
        {
            if (_brightnessLoading) return;
            _brightnessTouchedAt = Environment.TickCount64;
            int want = (int)Math.Round(e.NewValue);
            await Task.Delay(250);   // debounce a drag into one call
            if (Environment.TickCount64 - _brightnessTouchedAt < 240) return;
            var problem = await Brightness.SetAsync(want);
            if (_brightnessStatus != null)
            {
                _brightnessStatus.Text = problem ?? "";
                _brightnessStatus.IsVisible = problem != null;
            }
            if (problem == null) ShowLevel("", L.T("Яркость"), want / 100.0, "brightness");
        };
        row.Children.Add(label);
        row.Children.Add(_brightnessSlider);
        int at = host.Children.IndexOf(PowerButtons) + 1;
        host.Children.Insert(at, row);
        _brightnessStatus = new TextBlock
        {
            Classes = { "Muted" }, FontSize = 11, TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0), IsVisible = false,
        };
        host.Children.Insert(at + 1, _brightnessStatus);
        _ = RefreshBrightness310Async();
    }

    /// <summary>Read the real brightness (async) when the control centre refreshes.</summary>
    private async Task RefreshBrightness310Async()
    {
        if (_brightness310Busy || _brightnessSlider == null) return;
        if (Environment.TickCount64 - _brightnessTouchedAt < 3000) return;   // the user is dragging
        _brightness310Busy = true;
        try
        {
            var state = await Brightness.GetAsync();
            if (state.Percent >= 0)
            {
                _brightnessLoading = true;
                _brightnessSlider.Value = Math.Clamp(state.Percent, 1, 100);
                _brightnessLoading = false;
                if (_brightnessStatus != null) _brightnessStatus.IsVisible = false;
            }
            else if (_brightnessStatus != null && state.Problem != null)
            {
                _brightnessStatus.Text = state.Problem;
                _brightnessStatus.IsVisible = true;
            }
        }
        finally { _brightness310Busy = false; }
    }
}
