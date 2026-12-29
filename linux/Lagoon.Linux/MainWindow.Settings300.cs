using System.Windows;
using System.Windows.Controls;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Settings added in 3.0.0, built in code like the layout page:
/// search over the sections, "Поддерживаемые программы" (Axel Keys first),
/// "Что нового" from the shipped changelog, and the edge-curtain controls
/// in "Поведение". The two new sections sit before "Проверка" so the
/// existing nav indices keep their meaning.
/// </summary>
public partial class MainWindow
{
    private TextBox? _settingsSearch;
    private CheckBox? _curtainSwitch, _supportedHintSwitch, _axelPauseSwitch, _smartHintSwitch;
    private TextBlock? _axelStatus;

    private void BuildSettings300()
    {
        BuildSettingsSearch();
        BuildCurtainSettings();

        var supported = new StackPanel { Tag = "Поддерживаемые программы|", IsVisible = false };
        supported.Children.Add(BuildSupportedApps());
        var whatsNew = new StackPanel { Tag = "Что нового|", IsVisible = false };
        whatsNew.Children.Add(BuildWhatsNewPage());
        int at = Math.Max(0, SettingsSections.Children.Count - 1);   // before "Проверка"
        SettingsSections.Children.Insert(at, supported);
        SettingsSections.Children.Insert(at + 1, whatsNew);
    }

    private Border Tile(UIElement child) =>
        new() { Classes = { "Tile" }, Margin = new Thickness(0, 0, 0, 7), Child = child };

    private static TextBlock Muted(string text) =>
        new() { Classes = { "Muted" }, Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 6) };

    private CheckBox Switch(string text, bool on, Action<bool> apply)
    {
        var box = new CheckBox
        {
            Theme = (Avalonia.Styling.ControlTheme)this.FindResource("Switch"),
            Content = text, IsChecked = on,
        };
        box.Click += (_, _) => apply(box.IsChecked == true);
        return box;
    }

    // ------------------------------------------------------------------ search

    private void BuildSettingsSearch()
    {
        // 3.1.0: the nav sits in a ScrollViewer inside the dock
        if ((SettingsNav.Parent as Avalonia.Controls.ScrollViewer)?.Parent is not DockPanel dock) return;
        _settingsSearch = new TextBox
        {
            Watermark = L.T("Поиск настроек"),
            Height = 30,   // Windows 3.0.0 settings search height, exact
            Margin = new Thickness(0, 0, 0, 8),
            FontSize = 12.5,
        };
        DockPanel.SetDock(_settingsSearch, Dock.Top);
        dock.Children.Insert(1, _settingsSearch);
        _settingsSearch.TextChanged += (_, _) => FilterSettings(_settingsSearch.Text ?? "");
    }

    private void FilterSettings(string query)
    {
        query = query.Trim();
        var navs = SettingsNav.Children.OfType<RadioButton>().ToList();
        var sections = SettingsSections.Children.OfType<StackPanel>().ToList();
        RadioButton? first = null;
        for (int i = 0; i < navs.Count && i < sections.Count; i++)
        {
            bool hit = query.Length == 0
                || (navs[i].Content as string ?? "").Contains(query, StringComparison.OrdinalIgnoreCase)
                || SectionText(sections[i]).Contains(query, StringComparison.OrdinalIgnoreCase);
            navs[i].IsVisible = hit;
            if (hit) first ??= navs[i];
        }
        if (query.Length > 0 && first != null && first.IsChecked != true)
            first.IsChecked = true;
    }

    private static string SectionText(Avalonia.Controls.Control root)
    {
        var parts = new List<string>();
        void Walk(Avalonia.Controls.Control c)
        {
            if (c is TextBlock t && t.Text != null) parts.Add(t.Text);
            if (c is ContentControl { Content: string s }) parts.Add(s);
            if (c is Panel p) foreach (var child in p.Children.OfType<Avalonia.Controls.Control>()) Walk(child);
            if (c is Border { Child: Avalonia.Controls.Control b }) Walk(b);
            if (c is ScrollViewer { Content: Avalonia.Controls.Control v }) Walk(v);
        }
        Walk(root);
        return string.Join(" ", parts);
    }

    // ------------------------------------------------------------------ curtain

    private void BuildCurtainSettings()
    {
        var behavior = SettingsSections.Children.OfType<StackPanel>()
            .FirstOrDefault(s => (s.Tag as string ?? "").StartsWith("Поведение"));
        if (behavior == null) return;

        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = L.T("Шторка у края экрана"), FontSize = 13, Margin = new Thickness(0, 0, 0, 4) });
        stack.Children.Add(Muted(L.T("Смахните остров мышкой вбок за край экрана — он уберётся, а у края останется полупрозрачная карточка с персонажем, временем и бейджем. Потяните её обратно, нажмите на неё или сочетание клавиш шторки — остров вернётся. Клики рядом с карточкой проходят в программу под ней.")));
        _curtainSwitch = Switch(L.T("Шторка включена"), _settings.CurtainEnabled, on =>
        {
            _settings.CurtainEnabled = on;
            _settings.Save();
            if (!on && _curtained) RestoreFromCurtain();
        });
        stack.Children.Add(_curtainSwitch);

        var edgeRow = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var edgeBox = new ComboBox
        {
            Theme = (Avalonia.Styling.ControlTheme)this.FindResource("SoftCombo"),
            Width = 180,
            ItemsSource = new[] { L.T("Справа"), L.T("Слева") },
            SelectedIndex = _settings.CurtainEdge == "left" ? 1 : 0,
        };
        edgeBox.SelectionChanged += (_, _) =>
        {
            _settings.CurtainEdge = edgeBox.SelectedIndex == 1 ? "left" : "right";
            _settings.Save();
            if (_curtained) ShowCurtainCard();
        };
        DockPanel.SetDock(edgeBox, Dock.Right);
        edgeRow.Children.Add(edgeBox);
        edgeRow.Children.Add(new TextBlock { Text = L.T("Край карточки"), FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
        stack.Children.Add(edgeRow);

        stack.Children.Add(SliderRow(L.T("Размер карточки"), 48, 104, _settings.CurtainCardSize, v =>
        {
            _settings.CurtainCardSize = (int)Math.Round(v);
            _settings.Save();
            if (_curtained) ShowCurtainCard();
        }));
        stack.Children.Add(SliderRow(L.T("Непрозрачность карточки"), 30, 100, _settings.CurtainCardOpacity, v =>
        {
            _settings.CurtainCardOpacity = (int)Math.Round(v);
            _settings.Save();
            if (_curtained) ShowCurtainCard();
        }));

        var tuck = new Button
        {
            Theme = (Avalonia.Styling.ControlTheme)this.FindResource("GhostPill"),
            Content = L.T("Убрать остров за край сейчас"),
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(0, 6, 0, 0),
        };
        tuck.Click += (_, _) => { if (_settings.CurtainEnabled) TuckIsland(animate: true, CurtainEdgeSign * 500); };
        stack.Children.Add(tuck);
        behavior.Children.Add(Tile(stack));
    }

    private DockPanel SliderRow(string label, double min, double max, double value, Action<double> apply)
    {
        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var slider = new Slider
        {
            Minimum = min, Maximum = max, Value = value, Width = 180,
            VerticalAlignment = VerticalAlignment.Center,
        };
        slider.ValueChanged += (_, _) => apply(slider.Value);
        DockPanel.SetDock(slider, Dock.Right);
        row.Children.Add(slider);
        row.Children.Add(new TextBlock { Text = label, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    // ------------------------------------------------------------------ supported apps

    private StackPanel BuildSupportedApps()
    {
        var page = new StackPanel();
        page.Children.Add(Muted(L.T("Программы, с которыми остров умеет дружить. Lagoon не читает ваш текст и не общается с ними по сети — он только замечает, что программа запущена, и не мешает ей.")));

        foreach (var app in SupportedApps.All)
        {
            var stack = new StackPanel();
            var head = new DockPanel();
            var open = new Button
            {
                Theme = (Avalonia.Styling.ControlTheme)this.FindResource("GhostPill"),
                Content = L.T("Открыть страницу"),
                Padding = new Thickness(12, 6, 12, 6),
            };
            string url = app.Url;
            open.Click += (_, _) => LinuxEnv.Open(url);
            DockPanel.SetDock(open, Dock.Right);
            head.Children.Add(open);
            head.Children.Add(new TextBlock { Text = app.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            stack.Children.Add(head);
            stack.Children.Add(Muted(L.T(app.About)));
            if (app.Id == SupportedApps.AxelKeys.Id)
            {
                _axelStatus = Muted("");
                stack.Children.Add(_axelStatus);
                _axelPauseSwitch = Switch(L.T("Пока Axel Keys запущен, своя автораскладка на паузе"),
                    _settings.AxelPausesLayout, on => { _settings.AxelPausesLayout = on; _settings.Save(); });
                stack.Children.Add(_axelPauseSwitch);
            }
            page.Children.Add(Tile(stack));
        }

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

    /// <summary>Live Axel status, refreshed when the settings page opens.</summary>
    private void RefreshSupportedApps()
    {
        if (_axelStatus == null) return;
        _axelStatus.Text = SupportedApps.AxelRunning
            ? L.T("Axel Keys сейчас запущен — своя автораскладка стоит на паузе и не спорит с ним.")
            : L.T("Axel Keys сейчас не запущен. Скачайте его кнопкой ниже — остров сам заметит запуск.");
    }

    // ------------------------------------------------------------------ what's new

    private StackPanel BuildWhatsNewPage()
    {
        var page = new StackPanel();
        var links = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 7) };
        foreach (var (label, url) in new[]
                 {
                     (L.T("Канал Lagoon"), "https://t.me/Lagoon1sland"),
                     (L.T("Поддержка"), "https://t.me/lagoonhelp_bot"),
                 })
        {
            var b = new Button
            {
                Theme = (Avalonia.Styling.ControlTheme)this.FindResource("GhostPill"),
                Content = label, Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 0),
            };
            string target = url;
            b.Click += (_, _) => LinuxEnv.Open(target);
            links.Children.Add(b);
        }
        page.Children.Add(links);

        bool russian = L.Lang is "ru" or "uk";
        foreach (var release in Changelog.All(russian).Take(12))
        {
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = release.Date.Length > 0 ? $"Lagoon {release.Version} — {release.Date}" : $"Lagoon {release.Version}",
                FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4),
            });
            foreach (var line in release.Lines)
                stack.Children.Add(new TextBlock
                {
                    Text = "•  " + line, FontSize = 12.5, TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 3),
                });
            page.Children.Add(Tile(stack));
        }
        return page;
    }
}
