using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Quick one-line reminders on the Timer page, screen time by app on the
/// System page, and the internet speed check in the control centre.
/// </summary>
public partial class MainWindow
{
    // ================================================================ quick reminders

    private void QuickReminder_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) QuickReminderAdd_Click(sender, e);
    }

    private void QuickReminderAdd_Click(object sender, RoutedEventArgs e)
    {
        var parsed = QuickReminder.Parse(QuickReminderBox.Text, DateTime.Now);
        if (parsed == null)
        {
            QuickReminderHint.Text = L.T("Не понял. Примеры: «через 20 минут позвонить», «в 18:30 созвон», «завтра в 9:00 к врачу».");
            QuickReminderHint.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
            return;
        }
        AddQuickReminder(parsed);
        QuickReminderBox.Clear();
        Keyboard.ClearFocus();
    }

    /// <summary>Save a parsed reminder; it rings through the calendar check with a chime, like the rest.</summary>
    private void AddQuickReminder(QuickReminder.Parsed parsed)
    {
        _settings.Reminders.Add(new Reminder { Title = parsed.Title, When = parsed.When });
        _settings.Save();
        QuickReminderHint.Text = L.T("Напомню ") + parsed.When.ToString(L.T("dd.MM в HH:mm")) + " · " + parsed.Title;
        QuickReminderHint.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        RenderQuickReminders();
        if (TabCalendar.IsChecked == true) RenderCalendar();
    }

    /// <summary>The active reminders under the one-line box, soonest first, each cancellable.</summary>
    private void RenderQuickReminders()
    {
        if (QuickRemindersList == null) return;
        QuickRemindersList.Children.Clear();
        var now = DateTime.Now;
        foreach (var r in _settings.Reminders.Where(r => r.When > now.AddMinutes(-2)).OrderBy(r => r.When).Take(6))
        {
            var reminder = r;
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var when = r.When.Date == now.Date ? r.When.ToString("HH:mm")
                : r.When.Date == now.Date.AddDays(1) ? L.T("Завтра") + " " + r.When.ToString("HH:mm")
                : r.When.ToString("dd.MM HH:mm");
            row.Children.Add(new TextBlock
            {
                Text = when + " · " + AlarmService.Until(r.When - now),
                Style = (Style)FindResource("Muted"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center,
            });
            var title = new TextBlock
            {
                Text = r.Title, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(title, 1);
            row.Children.Add(title);
            var cancel = new Button
            {
                Style = (Style)FindResource("IconButton"), Content = "\uE711", Width = 26, Height = 26,
                FontSize = 11, ToolTip = L.T("Отменить напоминание"),
            };
            cancel.Click += (_, _) =>
            {
                _settings.Reminders.Remove(reminder);
                _settings.Save();
                RenderQuickReminders();
                if (TabCalendar.IsChecked == true) RenderCalendar();
            };
            Grid.SetColumn(cancel, 2);
            row.Children.Add(cancel);
            QuickRemindersList.Children.Add(row);
        }
        Remeasure();
    }

    // ================================================================ screen time

    private int _screenSampleCount;
    private bool _screenWeek;

    /// <summary>
    /// From the slow tick (once a second): every 5 s credit those 5 s to the app
    /// in front. The island itself, the desktop shell and a user who walked away
    /// (no input for 2 minutes) are not counted. Saved once a minute and on exit.
    /// </summary>
    private void SampleScreenTime()
    {
        if (Settings.ReadOnly || ++_screenSampleCount % 5 != 0) return;
        try
        {
            if (Native.IdleSeconds() > 120) return;
            var fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == _hwnd || OwnsWindow(fg)) return;
            var cls = Native.ClassName(fg);
            if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return;
            Native.GetWindowThreadProcessId(fg, out uint pid);
            if (pid == 0) return;
            string app;
            using (var p = Process.GetProcessById((int)pid))
                app = p.ProcessName;
            if (app.Length == 0 || app.Equals("Lagoon", StringComparison.OrdinalIgnoreCase)) return;
            ScreenTimeStore.Data.Add(DateTime.Today, PrettyAppName(app), 5);
            if (_screenSampleCount % 60 == 0) ScreenTimeStore.Save();
            if (_mode == Mode.Expanded && TabSystem.IsChecked == true && ScreenTimeBody.Visibility == Visibility.Visible)
                RenderScreenTime();
        }
        catch { /* a process that just exited: the next sample gets the next app */ }
    }

    /// <summary>"chrome" → "Chrome", "Code" stays "Code": a name a person recognises.</summary>
    private static string PrettyAppName(string process) =>
        process.Length == 0 ? process : char.ToUpperInvariant(process[0]) + process[1..];

    private void ScreenTimeToggle_Click(object sender, RoutedEventArgs e)
    {
        bool open = ScreenTimeBody.Visibility != Visibility.Visible;
        ScreenTimeBody.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        ScreenTimeToggle.Content = open ? L.T("Свернуть ▴") : L.T("Развернуть ▾");
        if (open) RenderScreenTime();
        Remeasure();
    }

    private void ScreenTimeRange_Click(object sender, RoutedEventArgs e)
    {
        _screenWeek = (sender as Button)?.Tag as string == "week";
        RenderScreenTime();
    }

    private void RenderScreenTime()
    {
        if (ScreenTimeList == null) return;
        var today = DateTime.Today;
        var from = _screenWeek ? today.AddDays(-6) : today;
        var top = ScreenTimeStore.Data.Top(from, today);
        var total = ScreenTimeStore.Data.Total(from, today);
        ScreenTimeSummary.Text = total > 0
            ? L.F("сегодня {0}", ScreenTimeData.Format(ScreenTimeStore.Data.Total(today, today)))
            : "";
        ScreenTimeToday.Opacity = _screenWeek ? 0.55 : 1;
        ScreenTimeWeek.Opacity = _screenWeek ? 1 : 0.55;

        ScreenTimeList.Children.Clear();
        if (top.Count == 0)
        {
            ScreenTimeList.Children.Add(new TextBlock
            {
                Text = L.T("Пока пусто — статистика собирается, пока остров запущен."),
                Style = (Style)FindResource("Muted"), FontSize = 12,
            });
            Remeasure();
            return;
        }
        long longest = top[0].Seconds;
        foreach (var (app, seconds) in top)
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
            row.Children.Add(new TextBlock
            {
                Text = app, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            });
            var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center };
            track.SetResourceReference(Border.BackgroundProperty, "TrackBg");
            var fill = new Border
            {
                Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left,
                Width = Math.Max(6, 250.0 * seconds / longest),
            };
            fill.SetResourceReference(Border.BackgroundProperty, "AccentBlue");
            var bar = new Grid { VerticalAlignment = VerticalAlignment.Center };
            bar.Children.Add(track);
            bar.Children.Add(fill);
            Grid.SetColumn(bar, 1);
            row.Children.Add(bar);
            var time = new TextBlock
            {
                Text = ScreenTimeData.Format(seconds), Style = (Style)FindResource("Muted"), FontSize = 11.5,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(time, 2);
            row.Children.Add(time);
            ScreenTimeList.Children.Add(row);
        }
        Remeasure();
    }

    // ================================================================ internet speed

    private bool _speedBusy;
    private string _speedSub = "";

    /// <summary>The control-centre speed tile: ping, download, upload; progress in the tile and under it.</summary>
    private async Task RunSpeedTestAsync()
    {
        if (_speedBusy) return;
        _speedBusy = true;
        SpeedStatus.Visibility = Visibility.Visible;
        try
        {
            var result = await SpeedTest.MeasureAsync(phase => Dispatcher.BeginInvoke(() =>
            {
                _speedSub = phase switch
                {
                    "ping" => L.T("пинг…"),
                    "down" => L.T("загрузка…"),
                    _ => L.T("отдача…"),
                };
                Paint("speed", true, _speedSub);
                SpeedStatus.Text = L.T("Проверяю скорость интернета: ") + _speedSub;
                Remeasure();
            }), CancellationToken.None);
            _speedSub = "↓ " + SpeedTest.Format(result.DownMbps);
            Paint("speed", true, _speedSub);
            SpeedStatus.Text = L.F("Интернет: загрузка {0} · отдача {1} · пинг {2:0} мс",
                SpeedTest.Format(result.DownMbps), SpeedTest.Format(result.UpMbps), result.PingMs);
            ShowToast("\uE701", L.T("Скорость интернета"),
                L.F("↓ {0} · ↑ {1} · пинг {2:0} мс",
                    SpeedTest.Format(result.DownMbps), SpeedTest.Format(result.UpMbps), result.PingMs),
                ms: 5000);
        }
        catch (Exception ex)
        {
            Log.Write("speed test: " + ex.Message);
            _speedSub = L.T("нет связи");
            Paint("speed", false, _speedSub);
            SpeedStatus.Text = L.T("Не удалось проверить скорость: нет связи с сервером проверки. Проверьте интернет и попробуйте ещё раз.");
            ShowToast("", L.T("Не получилось"), L.T("Нет связи с сервером проверки скорости."));
        }
        finally
        {
            _speedBusy = false;
            Remeasure();
        }
    }
}
