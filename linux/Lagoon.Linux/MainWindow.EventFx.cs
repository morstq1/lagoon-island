using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Own sounds and pill animations per island event (Settings → Behaviour): battery full,
/// charger plugged in, a download done, a Discord call, a notification, a timer done,
/// an update ready. Each event has a switch, a sound (built-in or a file of one's own)
/// and an animation. The ping monitor settings live here too.
/// </summary>
public partial class MainWindow
{
    private bool _eventFxBuilt;

    private static (IslandEvent Event, string Name)[] EventNames =>
    [
        (IslandEvent.BatteryFull, L.T("Батарея заряжена полностью")),
        (IslandEvent.ChargerPlugged, L.T("Зарядка подключена")),
        (IslandEvent.DownloadDone, L.T("Загрузка готова")),
        (IslandEvent.DiscordCall, L.T("Звонок Discord")),
        (IslandEvent.Notification, L.T("Уведомление")),
        (IslandEvent.TimerDone, L.T("Таймер закончился")),
        (IslandEvent.UpdateReady, L.T("Обновление готово")),
    ];

    private EventFxChoice ChoiceFor(IslandEvent e) => EventFx.For(_settings.EventFx, e);

    /// <summary>Play the user's sound and pill animation for an event (if they left it on).</summary>
    private void FireEventFx(IslandEvent e)
    {
        var choice = ChoiceFor(e);
        if (!choice.Enabled) return;
        if (_settings.Sounds) EventFx.PlaySound(choice);
        PlayEventAnimation(choice.Animation);
    }

    private void PlayEventAnimation(string animation)
    {
        switch (animation)
        {
            case "pulse":
                Squish(1.07);
                Dispatcher.UIThread.InvokeAsync(async () => { await Task.Delay(180); Unsquish(0.6); });
                PulseGlow(Color.FromRgb(0x0A, 0x84, 0xFF));
                break;
            case "wave":
                Kick(6);
                break;
            case "flash":
                PlayChromatic(9);
                PulseGlow(Color.FromRgb(0x30, 0xD1, 0x58));
                break;
            case "jump":
                // the character hops: the whole pill gives a little springy bounce
                Squish(0.94);
                Dispatcher.UIThread.InvokeAsync(async () =>
                {
                    await Task.Delay(140);
                    Unsquish(1.4);
                    Kick(3);
                });
                break;
            case "shake":
                ShakeIsland();
                break;
        }
    }

    private void ShakeIsland()
    {
        if (MotionOff) return;
        // the island's transform group (scale, skew, translate) is shared with the
        // shadow and the liquid springs: shake its translate, never replace the group
        if (Island.RenderTransform is not TransformGroup group) return;
        var transform = group.Children.OfType<TranslateTransform>().FirstOrDefault();
        if (transform is null) return;
        var anim = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        foreach (var (ms, x) in new[] { (0, 0.0), (50, -5.0), (110, 5.0), (170, -3.0), (230, 3.0), (290, 0.0) })
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(x, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)),
                new SineEase { EasingMode = EasingMode.EaseInOut }));
        transform.BeginAnimation(TranslateTransform.XProperty, anim);
    }

    private bool? _wasCharging;
    private bool _batteryWasFull;

    /// <summary>Every 30 s with the battery watch: charger plugged in, and charge reaching full.</summary>
    private void CheckBatteryEvents()
    {
        if (ControlCenter.Battery() is not { } b) return;
        if (_wasCharging == false && b.Charging) FireEventFx(IslandEvent.ChargerPlugged);
        _wasCharging = b.Charging;
        bool full = b.Percent >= 100;
        if (full && !_batteryWasFull && b.Charging) FireEventFx(IslandEvent.BatteryFull);
        _batteryWasFull = full;
    }

    // ------------------------------------------------------------------ settings UI

    private void BuildEventFxSettings()
    {
        if (_eventFxBuilt) return;
        _eventFxBuilt = true;
        var host = EventFxHost;

        var title = new TextBlock { Text = L.T("ЗВУКИ И АНИМАЦИИ СОБЫТИЙ"), Classes = { "Caption" }, Margin = new Thickness(0, 0, 0, 6) };
        host.Children.Add(title);
        host.Children.Add(new TextBlock
        {
            Text = L.T("На каждое событие — свой звук и своя анимация пилюли. Кнопка справа показывает, как это будет."),
            Classes = { "Muted" }, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10),
        });

        foreach (var (ev, name) in EventNames)
            host.Children.Add(EventFxRow(ev, name));

        // ping monitor
        host.Children.Add(new TextBlock { Text = L.T("МОНИТОР ПИНГА"), Classes = { "Caption" }, Margin = new Thickness(0, 16, 0, 6) });
        var pingSwitch = new CheckBox
        {
            Theme = (Avalonia.Styling.ControlTheme)this.FindResource("Switch"), Content = L.T("Живой пинг и график в пилюле"),
            IsChecked = _settings.PingEnabled,
        };
        pingSwitch.Click += (_, _) =>
        {
            _settings.PingEnabled = pingSwitch.IsChecked == true;
            _settings.Save();
            ApplyPingSettings();
        };
        host.Children.Add(pingSwitch);
        host.Children.Add(new TextBlock
        {
            Text = L.T("Один маленький замер в секунду до выбранного хоста. В играх график виден в пилюле, потери подсвечиваются."),
            Classes = { "Muted" }, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
        });
        var hostRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var hostLabel = new TextBlock { Text = L.T("Хост"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Width = 92 };
        hostLabel.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        DockPanel.SetDock(hostLabel, Dock.Left);
        hostRow.Children.Add(hostLabel);
        var hostBox = new TextBox
        {
            Theme = (Avalonia.Styling.ControlTheme)this.FindResource("SoftBox"), Height = 30, Text = _settings.PingHost,
        };
        ToolTip.SetTip(hostBox, L.T("Пусто — шлюз вашей сети"));
        hostBox.LostFocus += (_, _) =>
        {
            _settings.PingHost = hostBox.Text?.Trim() ?? "";
            _settings.Save();
            ApplyPingSettings();
        };
        hostRow.Children.Add(hostBox);
        host.Children.Add(hostRow);
        var alwaysSwitch = new CheckBox
        {
            Theme = (Avalonia.Styling.ControlTheme)this.FindResource("Switch"), Content = L.T("Показывать всегда, а не только в играх"),
            IsChecked = _settings.PingAlways,
        };
        alwaysSwitch.Click += (_, _) =>
        {
            _settings.PingAlways = alwaysSwitch.IsChecked == true;
            _settings.Save();
            UpdatePingSlot();
        };
        host.Children.Add(alwaysSwitch);
    }

    private FrameworkElement EventFxRow(IslandEvent ev, string name)
    {
        var choice = ChoiceFor(ev);
        var row = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };

        var top = new DockPanel();
        var test = new Button
        {
            Theme = (Avalonia.Styling.ControlTheme)this.FindResource("GhostPill"), Content = L.T("Показать"),
            Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        test.Click += (_, _) =>
        {
            var c = ChoiceFor(ev);
            // honest status: a wanted sound that could not start says why
            if (!EventFx.PlaySound(c))
                ShowToast("\uE7BA", L.T("Звук не сыграл"),
                    EventFx.PlayerFor(c.Sound) is null
                        ? L.T("Не нашёл, чем играть звук: поставьте paplay, aplay или ffplay")
                        : L.T("Файл звука не нашёлся"));
            PlayEventAnimation(c.Animation);
        };
        DockPanel.SetDock(test, Dock.Right);
        top.Children.Add(test);
        var toggle = new CheckBox
        {
            Theme = (Avalonia.Styling.ControlTheme)this.FindResource("Switch"), Content = name, IsChecked = choice.Enabled,
            VerticalAlignment = VerticalAlignment.Center,
        };
        toggle.Click += (_, _) =>
        {
            var c = ChoiceFor(ev);
            c.Enabled = toggle.IsChecked == true;
            _settings.EventFx[ev.ToString()] = c;
            _settings.Save();
        };
        top.Children.Add(toggle);
        row.Children.Add(top);

        var pickers = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        pickers.Children.Add(EventFxPicker(
            L.T("Звук"), "FxSound" + ev,
            [("none", L.T("Без звука")), ("default", L.T("Обычный")), ("chime", L.T("Колокольчик")),
             ("pop", L.T("Хлопок")), ("ding", L.T("Динь")), ("soft", L.T("Мягкий")), ("drop", L.T("Капля")), ("file", L.T("Свой файл…"))],
            IsSoundFile(choice.Sound) ? "file" : choice.Sound,
            async id =>
            {
                var c = ChoiceFor(ev);
                if (id == "file")
                {
                    string? picked = await Compat.Pickers.PickFileAsync(this,
                        L.T("Свой звук события"),
                        L.T("Звук") + "|*.wav;*.mp3;*.ogg;*.flac");
                    if (picked is null) return;
                    c.Sound = picked;
                }
                else c.Sound = id;
                _settings.EventFx[ev.ToString()] = c;
                _settings.Save();
                EventFx.PlaySound(c);
            }));
        pickers.Children.Add(EventFxPicker(
            L.T("Анимация"), "FxAnim" + ev,
            [("none", L.T("Без анимации")), ("pulse", L.T("Пульс")), ("wave", L.T("Волна")),
             ("flash", L.T("Вспышка")), ("jump", L.T("Прыжок")), ("shake", L.T("Встряска"))],
            choice.Animation,
            id =>
            {
                var c = ChoiceFor(ev);
                c.Animation = id;
                _settings.EventFx[ev.ToString()] = c;
                _settings.Save();
                PlayEventAnimation(id);
                return Task.CompletedTask;
            }));
        row.Children.Add(pickers);
        return row;
    }

    private static bool IsSoundFile(string sound) =>
        sound.Contains('/') || sound.Contains('\\')
        || sound.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)
        || sound.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase);

    private FrameworkElement EventFxPicker(string label, string group, (string Id, string Name)[] options,
        string current, Func<string, Task> set)
    {
        var wrap = new StackPanel { Margin = new Thickness(0, 0, 14, 4) };
        wrap.Children.Add(new TextBlock { Text = label, Classes = { "Muted" }, Margin = new Thickness(2, 0, 0, 4) });
        var chips = new WrapPanel();
        foreach (var (id, text) in options)
        {
            var chip = new RadioButton
            {
                Theme = (Avalonia.Styling.ControlTheme)this.FindResource("Segment"), GroupName = group, Content = text,
                IsChecked = current == id, Margin = new Thickness(0, 0, 4, 4),
            };
            var captured = id;
            chip.IsCheckedChanged += (_, _) => { if (chip.IsChecked == true) _ = set(captured); };
            chips.Children.Add(chip);
        }
        wrap.Children.Add(chips);
        return wrap;
    }
}
