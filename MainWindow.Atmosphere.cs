using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The atmosphere package: the New Year mode (garland, settled snow, frost, fireworks on
/// 1 January), the morning / evening cards, and the notification rules with the edge flash
/// in the app's colour. Everything here is quiet by default: no timer runs while the mode is
/// off or out of season, the cards show once a day, and the checks ride the existing 1 s
/// slow tick instead of waking the frame loop.
/// </summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _atmosphereTimer = new(DispatcherPriority.Render);
    private DateTime _atmosphereLast;
    private DateTime _atmosphereDay = DateTime.Today;
    private readonly DateTime _atmosphereStarted = DateTime.Now;

    private bool NewYearOn => !Settings.Safe && Services.NewYear.Effective(_settings.NewYearMode, DateTime.Now);

    /// <summary>Still decor instead of animation: static island, light graphics (which the low
    /// battery already switches on), or Windows' reduced motion.</summary>
    private bool AtmosphereReduced => StaticIsland || Lite || Services.Motion.Reduced;

    private void InitAtmosphere()
    {
        _atmosphereTimer.Interval = TimeSpan.FromMilliseconds(83);   // a gentle twinkle needs ~12 fps
        _atmosphereTimer.Tick += (_, _) => Measure("atmosphere", AtmosphereFrame);
        // a click on the pill shakes the snow off; a shake while dragging sheds it too
        Island.PreviewMouseLeftButtonDown += (_, _) =>
        {
            if (NewYearOn && _mode == Mode.Compact && !IsInteractive(Mouse.DirectlyOver as DependencyObject))
            {
                NewYearLayer.Shake(0.55);
                UpdateAtmosphereTimer();
            }
        };
        Island.PreviewMouseMove += AtmosphereDragShake;
        ApplyAtmosphere();
    }

    /// <summary>Show or hide the New Year layer and start / stop its timer. Safe to call often.</summary>
    private void ApplyAtmosphere()
    {
        bool on = NewYearOn;
        NewYearLayer.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        NewYearLayer.Reduced = AtmosphereReduced;
        NewYearLayer.Compact = _mode is Mode.Compact or Mode.Toast or Mode.Claude;
        NewYearLayer.Docked = DockedNow;
        // No string over expanded navigation; the winter scene owns the compact string when present.
        bool navigationVisible = _mode == Mode.Expanded || ExpandedView.Visibility == Visibility.Visible;
        if (Season.SuppressGarland != navigationVisible)
        {
            Season.SuppressGarland = navigationVisible;
            Season.InvalidateVisual();
        }
        NewYearLayer.SuppressGarland = navigationVisible ||
            (Season.Kind == "winter" && Season.Visibility == Visibility.Visible);
        NewYearLayer.Radius = Radius(Math.Max(12, Island.ActualHeight));
        if (on) NewYearLayer.InvalidateVisual();
        UpdateAtmosphereTimer();
    }

    private void UpdateAtmosphereTimer()
    {
        bool want = IsVisible && !_hidden && !_fullscreenHidden && !_gameMode
                    && (EdgeFlashLayer.Flashing
                        || (NewYearLayer.IsVisible && (!AtmosphereReduced || NewYearLayer.Busy)));
        if (want && !_atmosphereTimer.IsEnabled)
        {
            _atmosphereLast = DateTime.UtcNow;
            _atmosphereTimer.Start();
        }
        else if (!want) _atmosphereTimer.Stop();
    }

    private void AtmosphereFrame()
    {
        var now = DateTime.UtcNow;
        double dt = (now - _atmosphereLast).TotalSeconds;
        _atmosphereLast = now;
        NewYearLayer.Compact = _mode is Mode.Compact or Mode.Toast or Mode.Claude;
        NewYearLayer.Docked = DockedNow;
        NewYearLayer.Radius = Radius(Math.Max(12, Island.ActualHeight));
        if (NewYearLayer.IsVisible) NewYearLayer.Step(dt);
        // fireworks borrowed the layer out of season / switched off: give it back when they end
        if (!NewYearOn && !NewYearLayer.Busy && NewYearLayer.IsVisible)
            NewYearLayer.Visibility = Visibility.Collapsed;
        EdgeFlashLayer.Step();
        // fireworks and the edge flash want a smoother frame than the twinkle
        _atmosphereTimer.Interval = TimeSpan.FromMilliseconds(
            NewYearLayer.Busy || EdgeFlashLayer.Flashing ? 33 : 83);
        UpdateAtmosphereTimer();
    }

    // a shake while dragging: quick left-right reversals of the cursor shed the snow
    private readonly List<(DateTime At, double X)> _shakeSamples = [];
    private DateTime _shakeShedAt;

    private void AtmosphereDragShake(object sender, MouseEventArgs e)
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
        LookAutoTick();       // the auto look preset follows the hour / full screen (3.1.0)
        UpdateDesktopSnow();  // desktop snow hides over a full-screen app, returns after
        UpdateAtmosphereTimer();
    }

    /// <summary>Fireworks over the island (midnight, or the button in Settings to check them).</summary>
    private void Fireworks(bool greet)
    {
        if (_hidden) ShowIsland();
        NewYearLayer.Visibility = Visibility.Visible;   // the button works even out of season / switched off
        NewYearLayer.Reduced = AtmosphereReduced;
        NewYearLayer.Compact = _mode is Mode.Compact or Mode.Toast or Mode.Claude;
        NewYearLayer.Fireworks();
        UpdateAtmosphereTimer();
        if (greet)
            ShowToast("\uE823", L.T("С Новым годом!"), L.T("Пусть год будет добрым"), null,
                new SolidColorBrush(Color.FromRgb(0xFF, 0xD6, 0x0A)), ms: 9000, keep: true);
    }

    private void Fireworks_Click(object sender, RoutedEventArgs e) => Fireworks(greet: false);

    private void NewYearMode_Checked(object sender, RoutedEventArgs e)
    {
        if (_settingsLoading || !IsLoaded) return;
        _settings.NewYearMode = NewYearOnRadio.IsChecked == true ? "on"
            : NewYearOffRadio.IsChecked == true ? "off" : "auto";
        _settings.Save();
        ApplyAtmosphere();
    }

    // ------------------------------------------------------------------ morning / evening

    private void DayCardTick(DateTime now)
    {
        if (Settings.Safe || _hidden || _fullscreenHidden || _gameMode || FocusMode.IsOn) return;
        // let the island settle after launch (weather and calendar load) and never fight
        // the welcome steps or a toast that is already up
        if (now - _atmosphereStarted < TimeSpan.FromSeconds(25)) return;
        if (!_settings.Onboarded || _mode is Mode.Toast or Mode.Claude or Mode.Command) return;
        var due = DayRhythm.Due(now, _settings.MorningCard, _settings.EveningCard,
            _settings.MorningCardOn, _settings.EveningCardOn);
        if (due == DayCard.None) return;
        // the morning card waits a little for the weather; after ten minutes it goes without
        if (due == DayCard.Morning && _lastWeather == null && now - _atmosphereStarted < TimeSpan.FromMinutes(10)
            && now.TimeOfDay < TimeSpan.FromHours(11.83)) return;

        if (due == DayCard.Morning)
        {
            _settings.MorningCardOn = now.ToString("yyyy-MM-dd");
            _settings.Save();
            WhenNotTyping(ShowMorningCard);
        }
        else
        {
            _settings.EveningCardOn = now.ToString("yyyy-MM-dd");
            _settings.Save();
            WhenNotTyping(ShowEveningCard);
        }
    }

    private void ShowMorningCard()
    {
        var parts = new List<string>();
        if (_lastWeather is { } w)
            parts.Add(L.F("{0} {1}, днём до {2}", WeatherService.Describe(w.Code), Deg(w.Temp), Deg(w.Max)));
        var today = _calendar.Upcoming(2).Where(e => e.Start.Date == DateTime.Today).ToList();
        if (today.Count > 0)
        {
            var first = today[0];
            parts.Add(first.AllDay
                ? L.F("Событий сегодня: {0}, первое — «{1}»", today.Count, first.Title)
                : L.F("Событий сегодня: {0}, первое в {1} — «{2}»", today.Count, first.Start.ToString("HH:mm"), first.Title));
        }
        else parts.Add(L.T("Событий сегодня нет"));
        int todos = _settings.WidgetTodos.Count(t => !t.Done);
        if (todos > 0) parts.Add(L.F("Дел в списке: {0}", todos));
        ShowToast("\uE706", L.T("Доброе утро"), string.Join(" · ", parts),
            () => OpenTab(TabHome), new SolidColorBrush(Color.FromRgb(0xFF, 0x9F, 0x0A)), ms: 10000, keep: true);
    }

    private void ShowEveningCard()
    {
        var parts = new List<string>();
        if (_settings.PomodoroCountedOn.Date == DateTime.Today && _settings.PomodoroDone > 0)
            parts.Add(L.F("Фокус-сессий: {0}", _settings.PomodoroDone));
        int done = _settings.WidgetTodos.Count(t => t.Done);
        if (done > 0) parts.Add(L.F("Дел отмечено сделанными: {0}", done));
        if (_settings.WaterDay == DateTime.Today.ToString("yyyy-MM-dd") && _settings.WaterCount > 0)
            parts.Add(L.F("Стаканов воды: {0} из {1}", _settings.WaterCount, Math.Max(1, _settings.WaterGoal)));
        long screen = ScreenTimeStore.Data.Total(DateTime.Today, DateTime.Today);
        if (screen >= 600) parts.Add(L.F("За компьютером: {0}", ScreenTimeData.Format(screen)));
        var tomorrow = _calendar.Upcoming(2).FirstOrDefault(e => e.Start.Date == DateTime.Today.AddDays(1));
        parts.Add(tomorrow == null
            ? L.T("Завтра событий нет")
            : tomorrow.AllDay
                ? L.F("Завтра: «{0}»", tomorrow.Title)
                : L.F("Завтра первое в {0} — «{1}»", tomorrow.Start.ToString("HH:mm"), tomorrow.Title));
        ShowToast("\uE708", L.T("Итог дня"), string.Join(" · ", parts),
            () => OpenTab(TabHome), new SolidColorBrush(Color.FromRgb(0x5E, 0x5C, 0xE6)), ms: 10000, keep: true);
    }

    // ------------------------------------------------------------------ notification rules

    /// <summary>The rules against one app right now (quiet hours, muted list).</summary>
    private NotifyVerdict NotifyVerdictFor(string app) => NotificationRules.Decide(
        app, DateTime.Now, _settings.NotifyQuietHours, _settings.NotifyQuietFrom, _settings.NotifyQuietTo,
        _settings.NotifyMutedApps);

    /// <summary>Remember an app whose notifications arrived, so Settings can offer to mute it.</summary>
    private void RememberSeenApp(string app)
    {
        app = app.Trim();
        if (app.Length == 0 || _settings.NotifySeenApps.Contains(app, StringComparer.OrdinalIgnoreCase)) return;
        _settings.NotifySeenApps.Insert(0, app);
        while (_settings.NotifySeenApps.Count > 24) _settings.NotifySeenApps.RemoveAt(_settings.NotifySeenApps.Count - 1);
        _settings.Save();
        if (_mode == Mode.Expanded && TabSettings.IsChecked == true) RefreshNotifyRulesUi();
    }

    /// <summary>A flash of the island's edge in the app's colour: its icon's colour when Windows
    /// gave a logo, else its brand colour (or a stable colour from its name).</summary>
    private void FlashEdge(string app, System.Windows.Media.Imaging.BitmapSource? logo = null)
    {
        if (!_settings.NotifyEdgeFlash || _hidden || _fullscreenHidden || _gameMode) return;
        var color = (logo != null ? DominantColor(logo) : null)
                    ?? Theme.Parse(NotificationRules.AppColorHex(app))
                    ?? Color.FromRgb(0x0A, 0x84, 0xFF);
        EdgeFlashLayer.Flash(color, gentle: AtmosphereReduced);
        UpdateAtmosphereTimer();
    }

    /// <summary>The mute chips and quiet-hours labels in Settings, rebuilt from the settings.</summary>
    private void RefreshNotifyRulesUi()
    {
        NotifyQuietSwitch.IsChecked = _settings.NotifyQuietHours;
        NotifyFlashSwitch.IsChecked = _settings.NotifyEdgeFlash;
        MorningCardSwitch.IsChecked = _settings.MorningCard;
        EveningCardSwitch.IsChecked = _settings.EveningCard;
        NotifyQuietFromLabel.Text = $"{_settings.NotifyQuietFrom:00}:00";
        NotifyQuietToLabel.Text = $"{_settings.NotifyQuietTo:00}:00";
        NotifyQuietRow.Visibility = _settings.NotifyQuietHours ? Visibility.Visible : Visibility.Collapsed;

        NotifyMuteChips.Children.Clear();
        foreach (var app in _settings.NotifySeenApps)
        {
            bool muted = NotificationRules.IsMuted(app, _settings.NotifyMutedApps);
            var chip = new Button
            {
                Style = (Style)FindResource(muted ? "AccentPill" : "GhostPill"),
                Padding = new Thickness(12, 5, 12, 5),
                Margin = new Thickness(0, 0, 6, 6),
                ToolTip = muted ? L.T("Снова показывать уведомления этого приложения") : L.T("Не показывать уведомления этого приложения"),
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = app, MaxWidth = 200, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            if (muted)
                row.Children.Add(new TextBlock
                {
                    Text = "\uE711", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 11,
                    Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                });
            chip.Content = row;
            var name = app;
            chip.Click += (_, _) =>
            {
                if (NotificationRules.IsMuted(name, _settings.NotifyMutedApps))
                    _settings.NotifyMutedApps.RemoveAll(m => NotificationRules.IsMuted(name, [m]));
                else
                    _settings.NotifyMutedApps.Add(name);
                _settings.Save();
                RefreshNotifyRulesUi();
                Remeasure();
            };
            NotifyMuteChips.Children.Add(chip);
        }
        NotifyMuteEmpty.Visibility = _settings.NotifySeenApps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void NotifyRules_Click(object sender, RoutedEventArgs e)
    {
        if (_settingsLoading) return;
        _settings.NotifyQuietHours = NotifyQuietSwitch.IsChecked == true;
        _settings.NotifyEdgeFlash = NotifyFlashSwitch.IsChecked == true;
        _settings.MorningCard = MorningCardSwitch.IsChecked == true;
        _settings.EveningCard = EveningCardSwitch.IsChecked == true;
        _settings.Save();
        RefreshNotifyRulesUi();
        Remeasure();
    }

    /// <summary>"Only the app, no text" (3.1.0): mirrored messages show no sender and no text.</summary>
    private void NotifyHideText_Click(object sender, RoutedEventArgs e)
    {
        if (_settingsLoading) return;
        _settings.NotifyHideText = NotifyHideTextSwitch.IsChecked == true;
        _settings.Save();
    }

    private void NotifyQuietFrom_Click(object sender, RoutedEventArgs e)
    {
        int d = (sender as FrameworkElement)?.Tag?.ToString() == "+" ? 1 : -1;
        _settings.NotifyQuietFrom = (_settings.NotifyQuietFrom + d + 24) % 24;
        _settings.Save();
        RefreshNotifyRulesUi();
    }

    private void NotifyQuietTo_Click(object sender, RoutedEventArgs e)
    {
        int d = (sender as FrameworkElement)?.Tag?.ToString() == "+" ? 1 : -1;
        _settings.NotifyQuietTo = (_settings.NotifyQuietTo + d + 24) % 24;
        _settings.Save();
        RefreshNotifyRulesUi();
    }
}
