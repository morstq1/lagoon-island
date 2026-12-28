using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The morning / evening cards and the notification rules with the edge flash in the
/// app's colour. Everything here is quiet by default: the cards show once a day, the
/// checks ride the existing 1 s slow tick instead of waking the frame loop, and the
/// flash timer runs only while a flash is fading.
/// </summary>
public partial class MainWindow
{
    private readonly DateTime _dayRhythmStarted = DateTime.Now;
    private readonly DispatcherTimer _edgeFlashTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };

    /// <summary>Still decor instead of animation: static island, light graphics, or reduced motion.</summary>
    private bool FlashReduced => StaticIsland || Lite || Services.Motion.Reduced;

    // ------------------------------------------------------------------ morning / evening

    private void DayCardTick(DateTime now)
    {
        if (Settings.Safe || _hidden || _fullscreenHidden || _gameMode || FocusMode.IsOn) return;
        // let the island settle after launch (weather and calendar load) and never fight
        // the welcome steps or a toast that is already up
        if (now - _dayRhythmStarted < TimeSpan.FromSeconds(25)) return;
        if (!_settings.Onboarded || _mode is Mode.Toast or Mode.Claude or Mode.Command) return;
        var due = DayRhythm.Due(now, _settings.MorningCard, _settings.EveningCard,
            _settings.MorningCardOn, _settings.EveningCardOn);
        if (due == DayCard.None) return;
        // the morning card waits a little for the weather; after ten minutes it goes without
        if (due == DayCard.Morning && _lastWeather == null && now - _dayRhythmStarted < TimeSpan.FromMinutes(10)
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
        ShowToast("", L.T("Доброе утро"), string.Join(" · ", parts),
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
        ShowToast("", L.T("Итог дня"), string.Join(" · ", parts),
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

    /// <summary>A flash of the island's edge in the app's colour: its icon's colour when the
    /// notification gave a logo, else its brand colour (or a stable colour from its name).</summary>
    private void FlashEdge(string app, BitmapSource? logo = null)
    {
        if (!_settings.NotifyEdgeFlash || _hidden || _fullscreenHidden || _gameMode) return;
        var color = (logo != null ? DominantColor(logo) : null)
                    ?? Services.Theme.Parse(NotificationRules.AppColorHex(app))
                    ?? Color.FromRgb(0x0A, 0x84, 0xFF);
        EdgeFlashLayer.Flash(color, gentle: FlashReduced);
        if (!_edgeFlashTimer.IsEnabled)
        {
            _edgeFlashTimer.Tick -= EdgeFlashTick;
            _edgeFlashTimer.Tick += EdgeFlashTick;
            _edgeFlashTimer.Start();
        }
    }

    private void EdgeFlashTick(object? sender, EventArgs e)
    {
        if (!EdgeFlashLayer.Step()) _edgeFlashTimer.Stop();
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
        NotifyQuietRow.IsVisible = _settings.NotifyQuietHours;

        NotifyMuteChips.Children.Clear();
        foreach (var app in _settings.NotifySeenApps)
        {
            bool muted = NotificationRules.IsMuted(app, _settings.NotifyMutedApps);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = app, MaxWidth = 200, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            if (muted)
                row.Children.Add(new TextBlock
                {
                    Text = "", FontFamily = (FontFamily)this.FindResource("IconFont"), FontSize = 11,
                    Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                });
            var chip = Tip(new Button
            {
                Theme = (Avalonia.Styling.ControlTheme)this.FindResource(muted ? "AccentPill" : "GhostPill"),
                Padding = new Thickness(12, 5, 12, 5),
                Margin = new Thickness(0, 0, 6, 6),
                Content = row,
            }, muted ? L.T("Снова показывать уведомления этого приложения") : L.T("Не показывать уведомления этого приложения"));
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
        NotifyMuteEmpty.IsVisible = _settings.NotifySeenApps.Count == 0;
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
