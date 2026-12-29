using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The New Year mode: garland, settled snow, frost, fireworks on 1 January. Everything here
/// is quiet by default: no timer runs while the mode is off or out of season, and the checks
/// ride the existing 1 s slow tick instead of waking the frame loop. The morning / evening
/// cards and the notification rules live in MainWindow.DayRhythm.cs (the edge flash keeps
/// its own short timer there); this file's tick drives both halves.
/// </summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _atmosphereTimer = new(DispatcherPriority.Render);
    private long _atmosphereLast;
    private DateTime _atmosphereDay = DateTime.Today;

    private bool NewYearOn => !Settings.Safe && Services.NewYear.Effective(_settings.NewYearMode, DateTime.Now);

    /// <summary>Still decor instead of animation: static island, light graphics (which the low
    /// battery already switches on), or the system's reduced motion.</summary>
    private bool AtmosphereReduced => StaticIsland || Lite || Services.Motion.Reduced;

    private void InitAtmosphere()
    {
        _atmosphereTimer.Interval = TimeSpan.FromMilliseconds(83);   // a gentle twinkle needs ~12 fps
        _atmosphereTimer.Tick += (_, _) => Measure("atmosphere", AtmosphereFrame);
        // a click on the pill shakes the snow off; a shake while dragging sheds it too
        Island.PointerPressed += (_, e) =>
        {
            if (NewYearOn && _mode == Mode.Compact && !IsInteractive(e.Source as DependencyObject))
            {
                NewYearLayer.Shake(0.55);
                UpdateAtmosphereTimer();
            }
        };
        Island.PointerMoved += AtmosphereDragShake;
        ApplyAtmosphere();
    }

    /// <summary>Show or hide the New Year layer and start / stop its timer. Safe to call often.</summary>
    private void ApplyAtmosphere()
    {
        bool on = NewYearOn;
        NewYearLayer.IsVisible = on;
        NewYearLayer.Reduced = AtmosphereReduced;
        NewYearLayer.Compact = _mode is Mode.Compact or Mode.Toast or Mode.Claude;
        NewYearLayer.Docked = DockedNow;
        // No string over expanded navigation; the winter scene owns the compact string when present.
        bool navigationVisible = _mode == Mode.Expanded || ExpandedView.IsVisible;
        if (Season.SuppressGarland != navigationVisible)
        {
            Season.SuppressGarland = navigationVisible;
            Season.InvalidateVisual();
        }
        NewYearLayer.SuppressGarland = navigationVisible ||
            (Season.Kind == "winter" && Season.IsVisible);
        NewYearLayer.Radius = Radius(Math.Max(12, Island.Bounds.Height));
        if (on) NewYearLayer.InvalidateVisual();
        UpdateAtmosphereTimer();
    }

    private void UpdateAtmosphereTimer()
    {
        bool want = IsVisible && !_hidden && !_fullscreenHidden && !_gameMode
                    && NewYearLayer.IsVisible && (!AtmosphereReduced || NewYearLayer.Busy);
        if (want && !_atmosphereTimer.IsEnabled)
        {
            _atmosphereLast = System.Diagnostics.Stopwatch.GetTimestamp();
            _atmosphereTimer.Start();
        }
        else if (!want) _atmosphereTimer.Stop();
    }

    private void AtmosphereFrame()
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        double dt = System.Diagnostics.Stopwatch.GetElapsedTime(_atmosphereLast, now).TotalSeconds;
        _atmosphereLast = now;
        NewYearLayer.Compact = _mode is Mode.Compact or Mode.Toast or Mode.Claude;
        NewYearLayer.Docked = DockedNow;
        NewYearLayer.Radius = Radius(Math.Max(12, Island.Bounds.Height));
        if (NewYearLayer.IsVisible) NewYearLayer.Step(dt);
        // fireworks borrowed the layer out of season / switched off: give it back when they end
        if (!NewYearOn && !NewYearLayer.Busy && NewYearLayer.IsVisible)
            NewYearLayer.IsVisible = false;
        // fireworks want a smoother frame than the twinkle
        _atmosphereTimer.Interval = TimeSpan.FromMilliseconds(NewYearLayer.Busy ? 33 : 83);
        UpdateAtmosphereTimer();
    }

    // a shake while dragging: quick left-right reversals of the cursor shed the snow
    private readonly List<(DateTime At, double X)> _shakeSamples = [];
    private DateTime _shakeShedAt;

    private void AtmosphereDragShake(object? sender, MouseEventArgs e)
    {
        if (!NewYearOn || !_dragging || _mode != Mode.Compact) return;
        var now = DateTime.Now;
        _shakeSamples.Add((now, CursorDip().X));
        _shakeSamples.RemoveAll(s => now - s.At > TimeSpan.FromMilliseconds(650));
        int reversals = 0;
        double extreme = _shakeSamples[0].X;
        int dir = 0;
        foreach (var (_, x) in _shakeSamples.Skip(1))
        {
            if (dir >= 0 && x > extreme) extreme = x;
            if (dir <= 0 && x < extreme) extreme = x;
            if (dir >= 0 && extreme - x > 16) { reversals++; dir = -1; extreme = x; }
            else if (dir <= 0 && x - extreme > 16) { reversals++; dir = 1; extreme = x; }
        }
        if (reversals >= 2 && now - _shakeShedAt > TimeSpan.FromSeconds(1.2))
        {
            _shakeShedAt = now;
            _shakeSamples.Clear();
            NewYearLayer.Shake(1);
            UpdateAtmosphereTimer();
        }
    }

    /// <summary>
    /// Once a second on the existing slow tick: the season turning at midnight, the New Year
    /// fireworks, and the morning / evening card. Date compares only — nothing here wakes
    /// the frame loop or polls anything.
    /// </summary>
    private void AtmosphereTick()
    {
        if (Settings.ReadOnly || _demoMedia != null) return;
        var now = DateTime.Now;
        if (now.Date != _atmosphereDay)
        {
            _atmosphereDay = now.Date;
            ApplyAtmosphere();   // the season may have started or ended overnight
        }
        if (!Settings.Safe && Services.NewYear.FireworksDue(now, _settings.NewYearFireworksYear))
        {
            _settings.NewYearFireworksYear = now.Year;
            _settings.Save();
            if (NewYearOn && !_gameMode && !_fullscreenHidden) Fireworks(greet: true);
        }
        DayCardTick(now);
        ProfileAutoTick();   // 3.1.0: образ follows fullscreen / clock
        UpdateAtmosphereTimer();
    }

    /// <summary>Fireworks over the island (midnight, or the button in Settings to check them).</summary>
    private void Fireworks(bool greet)
    {
        if (_hidden) ShowIsland();
        NewYearLayer.IsVisible = true;   // the button works even out of season / switched off
        NewYearLayer.Reduced = AtmosphereReduced;
        NewYearLayer.Compact = _mode is Mode.Compact or Mode.Toast or Mode.Claude;
        NewYearLayer.Fireworks();
        UpdateAtmosphereTimer();
        if (greet)
            ShowToast("\uE823", L.T("С Новым годом!"), L.T("Пусть год будет добрым"), null,
                new SolidColorBrush(Color.FromRgb(0xFF, 0xD6, 0x0A)), ms: 9000, keep: true);
    }

    private void Fireworks_Click(object? sender, RoutedEventArgs e) => Fireworks(greet: false);

    private void NewYearMode_Checked(object? sender, RoutedEventArgs e)
    {
        if (_settingsLoading || !IsLoaded) return;
        _settings.NewYearMode = NewYearOnRadio.IsChecked == true ? "on"
            : NewYearOffRadio.IsChecked == true ? "off" : "auto";
        _settings.Save();
        ApplyAtmosphere();
    }
}
