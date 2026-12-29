using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// 3.1.0 settings: «Образы» cards, «Части острова» (what Alt+click opens),
/// «Скрипт», the Axel Keys section, and honest captions where Linux cannot do
/// what Windows can (screenshot hiding, Axel correction signal, Wayland snow).
/// </summary>
public partial class MainWindow
{
    private void BuildSettings310()
    {
        var sections = SettingsSections.Children.OfType<StackPanel>().ToList();
        StackPanel? Find(string prefix) =>
            sections.FirstOrDefault(s => ((string)s.Tag).StartsWith(prefix, StringComparison.Ordinal));

        // «Образы» right after «Важно»
        var profiles = new StackPanel { Tag = "Образы|", IsVisible = false };
        profiles.Children.Add(BuildProfilesPage());
        SettingsSections.Children.Insert(Math.Min(1, SettingsSections.Children.Count), profiles);

        // «Части острова» after «Внешний вид»
        var parts = new StackPanel { Tag = "Части острова|", IsVisible = false };
        parts.Children.Add(BuildPartsPage());
        var look = Find("Внешний вид");
        int at = look != null ? SettingsSections.Children.IndexOf(look) + 1 : SettingsSections.Children.Count - 1;
        SettingsSections.Children.Insert(at, parts);

        // «Скрипт» before the Axel Keys section
        var script = new StackPanel { Tag = "Скрипт|", IsVisible = false };
        script.Children.Add(BuildScriptPage());
        var supported = Find("Поддерживаемые программы");
        int sat = supported != null ? SettingsSections.Children.IndexOf(supported)
                                    : Math.Max(0, SettingsSections.Children.Count - 1);
        SettingsSections.Children.Insert(sat, script);

        // the supported-apps section becomes the Axel Keys section
        if (supported != null)
        {
            supported.Tag = "Axel Keys|\uE8BD";
            supported.Children.Clear();
            supported.Children.Add(BuildAxelPage());
        }

        BuildBehavior310(Find("Поведение"));
        BuildLook310(Find("Внешний вид"));
        RefreshProfileCards();
    }

    private UIElement ChoiceRow(string label, string group, (string Id, string Name)[] options,
        Func<string> get, Action<string> set)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var name = new TextBlock { Text = label, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Width = 118 };
        DockPanel.SetDock(name, Dock.Left);
        row.Children.Add(name);
        var chips = new WrapPanel();
        foreach (var (id, text) in options)
        {
            var chip = new RadioButton
            {
                Theme = (Avalonia.Styling.ControlTheme)this.FindResource("Segment"),
                GroupName = group, Content = text, IsChecked = get() == id,
                Margin = new Thickness(0, 0, 4, 4),
            };
            chip.IsCheckedChanged += (_, _) =>
            {
                if (chip.IsChecked != true) return;
                set(id);
                _settings.Save();
            };
            chips.Children.Add(chip);
        }
        row.Children.Add(chips);
        return row;
    }

    // ------------------------------------------------------------------ profiles page

    private StackPanel BuildProfilesPage()
    {
        var page = new StackPanel();
        page.Children.Add(Muted(L.T("Образ — готовый набор: тема, шрифт часов, форма острова и обложки, рамка и персонаж одним нажатием. Alt+клик по части свёрнутой пилюли открывает настройки именно этой части.")));
        var grid = new WrapPanel();
        foreach (var profile in Profiles.All)
        {
            var theme = BuiltInThemes.FirstOrDefault(t => t.Id == profile.ThemeId);
            var island = theme != null ? Services.Theme.Parse(theme.Island) ?? Colors.Black : Colors.Black;
            var accent = theme != null ? Services.Theme.Parse(theme.Accent) ?? Colors.LimeGreen : Colors.LimeGreen;
            var pill = new Border
            {
                Width = 86, Height = 22, HorizontalAlignment = HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(profile.IslandShape == "strict" ? 5 : profile.IslandShape == "soft" ? 11 : 11),
                Background = new SolidColorBrush(island),
                BorderBrush = new SolidColorBrush(profile.BorderColor.Length > 0
                    ? Services.Theme.Parse(profile.BorderColor) ?? accent : accent),
                BorderThickness = new Thickness(Math.Max(1, profile.BorderWidth)),
                Child = new TextBlock
                {
                    Text = "12:30", FontSize = 11, FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    FontFamily = profile.ClockFont.Length > 0 ? new FontFamily(profile.ClockFont) : FontFamily,
                },
            };
            var stack = new StackPanel();
            stack.Children.Add(pill);
            stack.Children.Add(new TextBlock
            {
                Text = L.T(profile.Name), FontSize = 14, FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 8, 0, 2),
            });
            string character = Views.CharacterView.All.FirstOrDefault(c => c.Id == profile.Character).Name ?? profile.Character;
            stack.Children.Add(new TextBlock
            {
                Classes = { "Muted" }, FontSize = 11.5, TextWrapping = TextWrapping.Wrap,
                Text = $"{L.T(theme?.Name ?? profile.ThemeId)} · {character}",
            });
            var card = new Border
            {
                Width = 238, Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 0, 8, 8),
                CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(2),
                Cursor = Cursors.Hand, Child = stack, Tag = profile.Id,
            };
            card.SetResourceReference(Border.BackgroundProperty, "ChipBg");
            string id = profile.Id;
            card.PointerReleased += (_, _) =>
            {
                _settings.ProfileAuto = false;   // a hand-picked look stays until auto is back on
                ApplyProfile(id);
            };
            _profileCards.Add(card);
            grid.Children.Add(card);
        }
        page.Children.Add(grid);

        var auto = new StackPanel();
        _profileAutoSwitch = Switch(L.T("Переключать образ автоматически"), _settings.ProfileAuto, on =>
        {
            _settings.ProfileAuto = on;
            _settings.Save();
            if (on) ProfileAutoTick(force: true);
            RefreshProfileCards();
        });
        auto.Children.Add(_profileAutoSwitch);
        _profileStatus = Muted("");
        auto.Children.Add(_profileStatus);
        page.Children.Add(Tile(auto));
        return page;
    }

    // ------------------------------------------------------------------ parts page

    private StackPanel BuildPartsPage()
    {
        var page = new StackPanel();
        page.Children.Add(Muted(L.T("Каждая часть пилюли настраивается отдельно. Сюда же ведёт Alt+клик по части свёрнутого острова: по часам, обложке, персонажу или погоде.")));

        var clock = new StackPanel();
        clock.Children.Add(new TextBlock { Text = L.T("Часы"), FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        clock.Children.Add(ChoiceRow(L.T("Шрифт часов"), "ClockFont310",
            [("", L.T("Как остров")), ("Inter", "Inter"), ("Georgia", "Georgia"),
             ("Cascadia Code", "Cascadia"), ("DejaVu Sans", "DejaVu"), ("DejaVu Serif", "Serif")],
            () => _settings.ClockFont,
            v => { _settings.ClockFont = v; ApplyPartLook(); }));
        page.Children.Add(Tile(clock));

        var cover = new StackPanel();
        cover.Children.Add(new TextBlock { Text = L.T("Обложка музыки"), FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        cover.Children.Add(ChoiceRow(L.T("Форма обложки"), "CoverShape310",
            [("rounded", L.T("Скруглённая")), ("circle", L.T("Круг")), ("disc", L.T("Пластинка"))],
            () => _settings.CoverShape,
            v => { _settings.CoverShape = v; ApplyPartLook(); }));
        page.Children.Add(Tile(cover));

        var island = new StackPanel();
        island.Children.Add(new TextBlock { Text = L.T("Остров"), FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        island.Children.Add(ChoiceRow(L.T("Форма острова"), "IslandShape310",
            [("capsule", L.T("Капсула")), ("soft", L.T("Мягкая")), ("strict", L.T("Строгая"))],
            () => _settings.IslandShape,
            v => { _settings.IslandShape = v; ApplyPartLook(); CaptureFrost(); }));
        island.Children.Add(ChoiceRow(L.T("Рамка"), "BorderColor310",
            [("", L.T("Как тема")), ("#0A84FF", L.T("Синяя")), ("#30D158", L.T("Зелёная")),
             ("#FF9F0A", L.T("Оранжевая")), ("#FF5C8A", L.T("Розовая")), ("#FFFFFF", L.T("Белая"))],
            () => _settings.BorderColor,
            v => { _settings.BorderColor = v; ApplyPartLook(); }));
        island.Children.Add(SliderRow(L.T("Толщина рамки"), 0, 4, _settings.BorderWidth, v =>
        {
            _settings.BorderWidth = Math.Round(v * 2) / 2;
            _settings.SaveSoon();
            ApplyPartLook();
        }));
        page.Children.Add(Tile(island));
        return page;
    }

    // ------------------------------------------------------------------ script page

    private StackPanel BuildScriptPage()
    {
        var page = new StackPanel();
        var stack = new StackPanel();
        stack.Children.Add(Muted(L.T("Скрипты из вашей папки запускаются по очереди, первая строка их вывода показывается на острове. Запускаются только файлы из этой папки, асинхронно и с таймаутом — остров не ждёт.")));
        stack.Children.Add(Switch(L.T("Строка скрипта на острове"), _settings.ScriptLineEnabled, on =>
        {
            _settings.ScriptLineEnabled = on;
            _settings.Save();
            ApplyScriptLine();
        }));
        var folderRow = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var pick = new Button
        {
            Theme = (Avalonia.Styling.ControlTheme)this.FindResource("GhostPill"),
            Content = L.T("Папка скриптов…"), Padding = new Thickness(12, 6, 12, 6),
        };
        var folderLabel = new TextBlock
        {
            Classes = { "Muted" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(10, 0, 0, 0),
            Text = _settings.ScriptFolder.Length > 0 ? _settings.ScriptFolder : L.T("папка не выбрана"),
        };
        pick.Click += async (_, _) =>
        {
            var picked = await Pickers.PickFolderAsync(this, L.T("Папка скриптов"),
                _settings.ScriptFolder.Length > 0 ? _settings.ScriptFolder : null);
            if (picked == null) return;
            _settings.ScriptFolder = picked;
            _settings.Save();
            folderLabel.Text = picked;
            ApplyScriptLine();
        };
        DockPanel.SetDock(pick, Dock.Left);
        folderRow.Children.Add(pick);
        folderRow.Children.Add(folderLabel);
        stack.Children.Add(folderRow);
        stack.Children.Add(SliderRow(L.T("Интервал, секунд"), 5, 600, _settings.ScriptIntervalSec, v =>
        {
            _settings.ScriptIntervalSec = (int)Math.Round(v);
            _settings.SaveSoon();
            ApplyScriptLine();
        }));
        stack.Children.Add(SliderRow(L.T("Таймаут, секунд"), 1, 60, _settings.ScriptTimeoutSec, v =>
        {
            _settings.ScriptTimeoutSec = (int)Math.Round(v);
            _settings.SaveSoon();
        }));
        var runNow = new Button
        {
            Theme = (Avalonia.Styling.ControlTheme)this.FindResource("GhostPill"),
            Content = L.T("Запустить сейчас"), Padding = new Thickness(12, 6, 12, 6),
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0),
        };
        runNow.Click += async (_, _) => await RunScriptLineAsync(force: true);
        stack.Children.Add(runNow);
        _scriptStatus = Muted(_scriptLineText.Length > 0 ? _scriptLineText : L.T("Пока ничего не запускалось."));
        stack.Children.Add(_scriptStatus);
        page.Children.Add(Tile(stack));
        return page;
    }

    // ------------------------------------------------------------------ Axel Keys page

    private StackPanel BuildAxelPage()
    {
        var page = new StackPanel();
        var head = new StackPanel();
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        try
        {
            var icon = new Image
            {
                Width = 44, Height = 44, Margin = new Thickness(0, 0, 12, 0),
                Source = new Avalonia.Media.Imaging.Bitmap(Avalonia.Platform.AssetLoader.Open(
                    new Uri("avares://Lagoon/Assets/axelkeys-icon.png"))),
            };
            titleRow.Children.Add(icon);
        }
        catch { /* the icon is decoration; the section works without it */ }
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = "Axel Keys", FontSize = 17, FontWeight = FontWeights.SemiBold });
        titles.Children.Add(new TextBlock { Classes = { "Muted" }, FontSize = 12, Text = L.T("Автор: Axel") });
        titleRow.Children.Add(titles);
        head.Children.Add(titleRow);
        head.Children.Add(Muted(L.T("Умный ввод: исправляет раскладку и опечатки по мере набора. Lagoon не читает ваш текст и не общается с Axel Keys по сети — остров только замечает, что программа запущена, и не мешает ей.")));
        _axelStatus = Muted("");
        head.Children.Add(_axelStatus);
        head.Children.Add(Muted(L.T("Честно про показ исправлений: сигнал «было → стало» Axel Keys отдаёт только на Windows. На Linux такого сигнала нет, поэтому остров не может показывать исправления Axel Keys — переключатель ниже сохранён для паритета, но на Linux он ничего не включает.")));
        head.Children.Add(Switch(L.T("Показывать исправления Axel Keys у пилюли (на Linux недоступно)"),
            _settings.AxelShowCorrections, on => { _settings.AxelShowCorrections = on; _settings.Save(); }));
        _axelPauseSwitch = Switch(L.T("Пока Axel Keys запущен, своя автораскладка на паузе"),
            _settings.AxelPausesLayout, on => { _settings.AxelPausesLayout = on; _settings.Save(); });
        head.Children.Add(_axelPauseSwitch);
        var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        foreach (var (label, url) in new[]
                 {
                     (L.T("Скачать .deb"), "https://github.com/axelsadovv/Axel-Keys/releases/latest/download/AxelKeys-linux-amd64.deb"),
                     (L.T("Сайт"), "https://axelsadovv.github.io/axelkeys/"),
                     ("Telegram", "https://t.me/AxelTech9"),
                     ("TikTok", "https://www.tiktok.com/@axelsadov"),
                 })
        {
            var b = new Button
            {
                Theme = (Avalonia.Styling.ControlTheme)this.FindResource("GhostPill"),
                Content = label, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 8),
            };
            string target = url;
            b.Click += (_, _) => LinuxEnv.Open(target);
            buttons.Children.Add(b);
        }
        head.Children.Add(buttons);
        page.Children.Add(Tile(head));

        var hints = new StackPanel();
        _supportedHintSwitch = Switch(L.T("Подсказывать про поддерживаемые программы"),
            _settings.SupportedAppsHint, on => { _settings.SupportedAppsHint = on; _settings.Save(); });
        hints.Children.Add(_supportedHintSwitch);
        _smartHintSwitch = Switch(L.T("Подсказка у пилюли после исправления ввода"),
            _settings.SmartInputHint, on => { _settings.SmartInputHint = on; _settings.Save(); });
        hints.Children.Add(_smartHintSwitch);
        hints.Children.Add(Muted(L.T("Умный ввод исправляет раскладку и опечатки и показывает «было → стало». Клавиша Pause сразу после исправления возвращает набранное. Терминалы, менеджеры паролей и сам остров умный ввод не трогает.")));
        if (LinuxEnv.IsWayland)
            hints.Children.Add(Muted(L.T("На Wayland умный ввод недоступен: композитор не даёт программам видеть чужие нажатия. Он работает в сессии X11.")));
        page.Children.Add(Tile(hints));
        RefreshSupportedApps();
        return page;
    }

    // ------------------------------------------------------------------ appended tiles

    private void BuildBehavior310(StackPanel? behavior)
    {
        if (behavior == null) return;
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = L.T("Сообщения и команды"), FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        stack.Children.Add(Switch(L.T("Скрывать текст сообщений"), _settings.HideMessageText, on =>
        {
            _settings.HideMessageText = on;
            _settings.Save();
        }));
        stack.Children.Add(Muted(L.T("Всплывающее уведомление покажет только приложение и отправителя, без самого текста сообщения.")));
        stack.Children.Add(Switch(L.T("Таймер боковой пилюлей при музыке"), _settings.TimerSidePill, on =>
        {
            _settings.TimerSidePill = on;
            _settings.Save();
            UpdateLive();
        }));
        stack.Children.Add(Muted(L.T("Горячие клавиши окружения: второй запуск передаёт команду живому острову — на GNOME Wayland повесьте в Параметрах → Клавиатура команду «lagoon --toggle» (ещё: --command, --screenshot, --timer 10, --settings; полный список — lagoon --help).")));
        behavior.Children.Add(Tile(stack));

        // honest caption under the capture switch: on Linux there is no such API
        if (CaptureSwitch.Parent is Panel panel)
        {
            int i = panel.Children.IndexOf(CaptureSwitch);
            var note = Muted(L.T("На Linux недоступно: ни X11, ни Wayland не дают программе прятать окно от чужих скриншотов и демонстрации экрана. Настройка сохранена для паритета с Windows, но остров на снимках будет виден."));
            note.Margin = new Thickness(0, 2, 0, 6);
            panel.Children.Insert(i + 1, note);
        }
    }

    private void BuildLook310(StackPanel? look)
    {
        if (look == null) return;
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = L.T("Снег на рабочий стол"), FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        stack.Children.Add(Switch(L.T("Снег поверх рабочего стола"), _settings.DesktopSnow, on =>
        {
            _settings.DesktopSnow = on;
            _settings.Save();
            ApplyDesktopSnow();
        }));
        stack.Children.Add(Muted(LinuxEnv.IsWayland
            ? L.T("На Wayland композитор сам решает, где окну быть и пропускать ли клики сквозь него: снег покажется, но клики сквозь него и точное положение не гарантируются. На X11 клики проходят насквозь точно. В облегчённой графике снег неподвижен.")
            : L.T("Прозрачное окно поверх рабочего стола, клики проходят насквозь. Нужен композитор: без него окно не покажется, чтобы не закрывать экран белым листом. В облегчённой графике снег неподвижен и его меньше.")));
        look.Children.Add(Tile(stack));
    }
}
