using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Settings → Supported programs, What's new, and the settings search (3.0.0).
/// Supported programs is honest by construction: no text ever flows between the
/// programs — Axel Keys (3.1.0) broadcasts only the kind of each fix and its state,
/// and the island credits it by name and icon. What's new renders the changelog embedded in
/// this build. Search indexes section names and the labels inside them and opens
/// the section a hit belongs to.
/// </summary>
public partial class MainWindow
{
    private TextBlock? _axelStatus;
    private CheckBox? _axelHintSwitch;
    private readonly System.Windows.Threading.DispatcherTimer _axelTimer =
        new() { Interval = TimeSpan.FromSeconds(3) };

    private Border SettingsTile(params UIElement[] rows)
    {
        var stack = new StackPanel();
        foreach (var r in rows) stack.Children.Add(r);
        return new Border { Style = (Style)FindResource("Tile"), Margin = new Thickness(0, 0, 0, 7), Child = stack };
    }

    private TextBlock SettingsCaption(string text) =>
        new() { Style = (Style)FindResource("Caption"), Text = text };

    private TextBlock SettingsMuted(string text, double top = 6) =>
        new() { Style = (Style)FindResource("Muted"), Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) };

    private static void OpenExternal(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Write("open url: " + ex.GetType().Name); }
    }

    // ------------------------------------------------------------------ supported programs

    private CheckBox? _axelFixesSwitch;

    private void BuildSupportedApps()
    {
        if (SupportedHost.Children.Count > 0) return;
        SupportedHost.Children.Add(SettingsMuted(
            L.T("Программы, рядом с которыми Lagoon работает аккуратно: остров никогда не читает то, что они видят."), 0));

        // Axel Keys first: its official icon and name, the author credited, the live
        // status from its signals, and separate buttons out to the author's places.
        var head = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        try
        {
            var icon = new Image
            {
                Source = new BitmapImage(new Uri("pack://application:,,,/Assets/axelkeys.png")),
                Width = 40, Height = 40, Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(icon, Dock.Left);
            head.Children.Add(icon);
        }
        catch { /* no icon in this build: the name still stands */ }
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = SupportedApps.AxelName, FontSize = 16, FontWeight = FontWeights.SemiBold });
        titles.Children.Add(SettingsMuted(L.T("Автор: Axel"), 1));
        head.Children.Add(titles);

        _axelStatus = new TextBlock { FontSize = 12.5, Margin = new Thickness(0, 8, 0, 0) };
        _axelHintSwitch = new CheckBox
        {
            Style = (Style)FindResource("Switch"),
            Content = L.T("Учитывать Axel Keys"),
            ToolTip = L.T("Пока Axel Keys исправляет, собственное исправление раскладки и опечаток Lagoon на паузе, чтобы слово не менялось дважды. На паузе Axel Keys — исправляет Lagoon"),
        };
        _axelHintSwitch.Click += (_, _) =>
        {
            _settings.AxelHint = _axelHintSwitch.IsChecked == true;
            _settings.Save();
            SupportedApps.InvalidateAxelCache();
            RefreshAxelStatus();
        };
        _axelFixesSwitch = new CheckBox
        {
            Style = (Style)FindResource("Switch"),
            Content = L.T("Показывать исправления Axel Keys"),
            ToolTip = L.T("Короткая плашка у острова: что именно исправлено (опечатка, раскладка, пробелы). Сам текст остров не получает"),
        };
        _axelFixesSwitch.Click += (_, _) =>
        {
            _settings.AxelShowFixes = _axelFixesSwitch.IsChecked == true;
            _settings.Save();
        };

        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        Button Link(string label, string url, bool accent = false)
        {
            var b = new Button
            {
                Style = (Style)FindResource(accent ? "AccentPill" : "GhostPill"),
                Content = label, Padding = new Thickness(13, 7, 13, 7), Margin = new Thickness(0, 0, 8, 8),
            };
            b.Click += (_, _) => OpenExternal(url);
            return b;
        }
        buttons.Children.Add(Link(L.T("Скачать"), AxelKeys.DownloadUrl, accent: true));
        buttons.Children.Add(Link(L.T("Сайт"), AxelKeys.SiteUrl));
        buttons.Children.Add(Link("Telegram", AxelKeys.TelegramUrl));
        buttons.Children.Add(Link("TikTok", AxelKeys.TikTokUrl));

        SupportedHost.Children.Add(SettingsTile(
            SettingsCaption(L.T("РАСКЛАДКА И ОПЕЧАТКИ")),
            head,
            SettingsMuted(L.T("Axel Keys исправляет раскладку и опечатки по всей системе, пока вы печатаете. Lagoon умеет то же самое сам, поэтому вдвоём они не работают: пока Axel Keys включена, исправления Lagoon стоят на паузе; стоит поставить её на паузу — Lagoon снова исправляет сам.")),
            SettingsMuted(L.T("Связь честная: Axel Keys сообщает острову только вид исправления и своё состояние (включена, пауза, закрывается) — ваш текст остров не получает и ничего ей не передаёт. Исправления на плашке подписаны Axel Keys, а не Lagoon.")),
            _axelStatus,
            _axelHintSwitch,
            _axelFixesSwitch,
            buttons));
        RefreshAxelStatus();
        _axelTimer.Tick += (_, _) => { if (SupportedHost.IsVisible) RefreshAxelStatus(); };
        _axelTimer.Start();
    }

    private void RefreshAxelStatus()
    {
        if (_axelStatus == null) return;
        var axel = SupportedApps.Axel;
        _axelStatus.Text =
            axel.Known && axel.Running && axel.Paused
                ? L.T("Axel Keys на паузе — исправляет Lagoon")
            : axel.Known && axel.Running
                ? _settings.AxelHint
                    ? L.T("Axel Keys включена — исправления Lagoon на паузе")
                    : L.T("Axel Keys включена — учёт выключен, исправляют оба")
            : SupportedApps.AxelRunning()
                ? L.T("Axel Keys запущена (старая версия без сигналов) — исправления Lagoon на паузе")
                : L.T("Axel Keys не запущена — исправляет Lagoon");
        if (_axelHintSwitch != null) _axelHintSwitch.IsChecked = _settings.AxelHint;
        if (_axelFixesSwitch != null) _axelFixesSwitch.IsChecked = _settings.AxelShowFixes;
    }

    // ------------------------------------------------------------------ what's new

    private void BuildWhatsNew()
    {
        if (WhatsNewHost.Children.Count > 0) return;
        var version = Updater.Current.ToString(3);
        var head = new DockPanel();
        var titles = new StackPanel();
        titles.Children.Add(new TextBlock { Text = "Lagoon " + version, FontSize = 17, FontWeight = FontWeights.SemiBold });
        titles.Children.Add(SettingsMuted(L.T("Автор — Lagoon"), 2));
        head.Children.Add(titles);
        var links = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var channel = new Button { Style = (Style)FindResource("GhostPill"), Content = L.T("Канал"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0) };
        channel.Click += (_, _) => OpenExternal(Services.WhatsNew.ChannelUrl);
        var support = new Button { Style = (Style)FindResource("GhostPill"), Content = L.T("Поддержка"), Padding = new Thickness(12, 6, 12, 6) };
        support.Click += (_, _) => OpenExternal(Services.WhatsNew.SupportUrl);
        links.Children.Add(channel);
        links.Children.Add(support);
        DockPanel.SetDock(links, Dock.Right);
        head.Children.Add(links);
        WhatsNewHost.Children.Add(SettingsTile(head));

        var releases = Services.WhatsNew.Embedded();
        bool russian = Loc.Lang == "ru";
        foreach (var release in releases.Take(8))
        {
            var rows = new List<UIElement>
            {
                new TextBlock
                {
                    Text = release.Version + (release.Date.Length > 0 ? " · " + release.Date : ""),
                    FontSize = 14, FontWeight = FontWeights.SemiBold,
                },
            };
            foreach (var item in Services.WhatsNew.ItemsFor(release, russian))
                rows.Add(SettingsMuted("•  " + item, 5));
            WhatsNewHost.Children.Add(SettingsTile(rows.ToArray()));
        }
        if (releases.Count > 8)
        {
            var all = new Button
            {
                Style = (Style)FindResource("GhostPill"),
                Content = L.T("Вся история версий"),
                Padding = new Thickness(12, 6, 12, 6),
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            all.Click += (_, _) => OpenExternal(Updater.ReleasesPage);
            WhatsNewHost.Children.Add(all);
        }
    }

    // ------------------------------------------------------------------ settings search

    private List<SettingsSearch.Entry> _settingsIndex = [];

    /// <summary>Index section names and every label inside them, as displayed.</summary>
    private void BuildSettingsSearchIndex()
    {
        _settingsIndex = [];
        for (int i = 0; i < SettingsSections.Children.Count; i++)
        {
            if (SettingsSections.Children[i] is not FrameworkElement section) continue;
            string name = i < SettingsNav.Children.Count && SettingsNav.Children[i] is RadioButton nav
                ? nav.Content?.ToString() ?? "" : ((string?)section.Tag ?? "").Split('|')[0];
            if (name.Length > 0) _settingsIndex.Add(new SettingsSearch.Entry(name, i, name));
            foreach (var label in LabelsIn(section))
                _settingsIndex.Add(new SettingsSearch.Entry(name, i, label));
        }
    }

    private static IEnumerable<string> LabelsIn(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            string? text = child switch
            {
                TextBlock tb => tb.Text,
                CheckBox cb => cb.Content as string,
                RadioButton rb => rb.Content as string,
                Button b => b.Content as string,
                _ => null,
            };
            if (!string.IsNullOrWhiteSpace(text) && text.Length <= 80) yield return text.Trim();
            foreach (var nested in LabelsIn(child)) yield return nested;
        }
    }

    private void SettingsSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        string query = SettingsSearchBox.Text;
        SettingsSearchPlaceholder.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        SettingsSearchResults.Children.Clear();
        var hits = SettingsSearch.Rank(_settingsIndex, query, limit: 6);
        SettingsSearchResults.Visibility = hits.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var hit in hits)
        {
            var row = new Button
            {
                Style = (Style)FindResource("GhostPill"),
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(0, 0, 0, 4),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Content = hit.Label == hit.Section ? hit.Section : hit.Label + " · " + hit.Section,
                ToolTip = hit.Section,
            };
            int index = hit.SectionIndex;
            row.Click += (_, _) =>
            {
                OpenSettingsSection(index);
                SettingsSearchBox.Text = "";
            };
            SettingsSearchResults.Children.Add(row);
        }
    }
}
