using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Settings → Supported programs, What's new, and the settings search (3.0.0).
/// Supported programs is honest by construction: Lagoon only watches whether a
/// program runs; where there is no public protocol the page says so and no text
/// ever flows between the programs. What's new renders the changelog embedded in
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

    private void BuildSupportedApps()
    {
        if (SupportedHost.Children.Count > 0) return;
        SupportedHost.Children.Add(SettingsMuted(
            L.T("Программы, рядом с которыми Lagoon работает аккуратно: остров только смотрит, запущена ли программа, и никогда не читает то, что она видит."), 0));

        // Axel Keys first
        var title = new TextBlock { Text = SupportedApps.AxelName, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 0) };
        _axelStatus = new TextBlock { FontSize = 12.5, Margin = new Thickness(0, 6, 0, 0) };
        _axelHintSwitch = new CheckBox
        {
            Style = (Style)FindResource("Switch"),
            Content = L.T("Учитывать Axel Keys"),
            ToolTip = L.T("Пока Axel Keys запущена, собственное исправление раскладки и опечаток Lagoon на паузе, чтобы слово не менялось дважды"),
        };
        _axelHintSwitch.Click += (_, _) =>
        {
            _settings.AxelHint = _axelHintSwitch.IsChecked == true;
            _settings.Save();
            SupportedApps.InvalidateAxelCache();
            RefreshAxelStatus();
        };
        var download = new Button
        {
            Style = (Style)FindResource("AccentPill"),
            Content = L.T("Скачать Axel Keys"),
            Padding = new Thickness(14, 7, 14, 7),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 10, 0, 0),
        };
        download.Click += (_, _) => OpenExternal(SupportedApps.AxelReleasesUrl);
        SupportedHost.Children.Add(SettingsTile(
            SettingsCaption(L.T("РАСКЛАДКА И ОПЕЧАТКИ")),
            title,
            SettingsMuted(L.T("Axel Keys исправляет раскладку и опечатки по всей системе, пока вы печатаете. Lagoon умеет то же самое сам, поэтому вдвоём они не работают: пока Axel Keys запущена, исправления Lagoon стоят на паузе.")),
            SettingsMuted(L.T("Честно о связи: публичного протокола у Axel Keys нет, поэтому остров не получает ваш текст и ничего ей не передаёт. Lagoon только проверяет, запущена ли программа.")),
            _axelStatus,
            _axelHintSwitch,
            download));
        RefreshAxelStatus();
        _axelTimer.Tick += (_, _) => { if (SupportedHost.IsVisible) RefreshAxelStatus(); };
        _axelTimer.Start();
    }

    private void RefreshAxelStatus()
    {
        if (_axelStatus == null) return;
        bool running = SupportedApps.AxelRunning();
        _axelStatus.Text = running
            ? (_settings.AxelHint
                ? L.T("Axel Keys запущена — исправления Lagoon на паузе")
                : L.T("Axel Keys запущена — подсказка выключена, исправляют оба"))
            : L.T("Axel Keys не запущена — исправляет Lagoon");
        if (_axelHintSwitch != null) _axelHintSwitch.IsChecked = _settings.AxelHint;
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
