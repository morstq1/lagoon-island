using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Lagoon.Services;

namespace Lagoon;

/// <summary>The animated season themes: runs the scene inside the island while it can be seen.</summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _seasonTimer = new(DispatcherPriority.Render);
    private DateTime _seasonLast;
    private string _seasonLiteKey = "";

    /// <summary>Show the scene of the current theme (or none), and start / stop its animation.</summary>
    private void ApplyScene(bool initial = false)
    {
        var kind = _settings.Scene ?? "";
        if (Array.IndexOf(Views.SeasonView.Kinds, kind) < 0) kind = "";
        Season.Kind = kind;
        Season.IsVisible = kind.Length > 0;
        // liquid glass: the tiles become clear glass with a bright upper rim, so the colours show through them
        // At startup App already applied this exact theme before the window existed;
        // applying it again replaces every brush and invalidates the whole (hidden)
        // page tree before the first pill frame, and the look controls live on the
        // settings page, which InitSettingsPage refreshes anyway.
        if (!initial) Services.Theme.Apply(_settings.DarkTheme, _settings.IslandColor, _settings.GlassOpacity, _settings.AccentColor);
        ApplyLiquidBrushes();
        if (IsLoaded && !initial) RefreshLookControls();
        if (_seasonTimer.Interval == TimeSpan.Zero)
        {
            _seasonTimer.Interval = TimeSpan.FromMilliseconds(33);
            _seasonTimer.Tick += (_, _) => Measure("season scene", SeasonTick);
        }
        _seasonLast = DateTime.UtcNow;
        _seasonLiteKey = "";   // a theme/scene change repaints the still picture once
        if (kind.Length > 0) _seasonTimer.Start(); else _seasonTimer.Stop();
        SeasonTick();
        ApplyAtmosphere();   // light graphics / battery changes still the garland too
    }

    private void SeasonTick()
    {
        if (Season.Kind.Length == 0) { _seasonTimer.Stop(); return; }
        var now = DateTime.UtcNow;
        double dt = (now - _seasonLast).TotalSeconds;
        _seasonLast = now;
        bool folded = _mode is Mode.Compact or Mode.Toast or Mode.Claude;
        Season.Compact = folded;
        // nobody sees it: hidden, over a game or full-screen app — don't spend anything on it
        if (_hidden || _fullscreenHidden || _gameMode || !IsVisible) return;
        if (Lite)
        {
            // light graphics: a still picture of the season. It used to InvalidateVisual on
            // every 33 ms tick forever — a full redraw 30x a second for a picture that does
            // not move. Redraw only when what it shows changed (kind / folded), and check
            // back once a second instead of 30.
            _seasonTimer.Interval = TimeSpan.FromMilliseconds(1000);
            string key = Season.Kind + "|" + folded + "|" + Season.Bounds.Width + "x" + Season.Bounds.Height;
            if (key != _seasonLiteKey) { _seasonLiteKey = key; Season.InvalidateVisual(); }
            return;
        }
        _seasonLiteKey = "";
        // the folded pill is tiny: half the frame rate is plenty there
        // liquid glass doesn't move by itself (the glass work is on the backdrop): a few checks a second do
        _seasonTimer.Interval = TimeSpan.FromMilliseconds(Season.Kind == "liquid" ? 250 : folded ? 66 : 33);
        Season.Step(dt);
    }

    private static LinearGradientBrush Glass(byte top, byte bottom)
    {
        var b = WpfBrush.Linear(Color.FromArgb(top, 0xFF, 0xFF, 0xFF), Color.FromArgb(bottom, 0xFF, 0xFF, 0xFF), 90);
        b.Freeze();
        return b;
    }
}
