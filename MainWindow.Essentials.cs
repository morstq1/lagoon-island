using System.Windows;
using System.Windows.Controls;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Settings → «Важно»: the handful of settings people actually reach for, in one place.
/// Every control here drives the same setting as its full section — nothing is duplicated
/// in storage, and RefreshEssentials keeps both copies in step.
/// Also the compact tab strip: eight main tabs stay visible, the rest live behind «Ещё»
/// (the active secondary tab shows itself so the strip always says where you are).
/// </summary>
public partial class MainWindow
{
    private bool _fillingEssentials;

    private void RefreshEssentials()
    {
        if (EssNotch == null) return;
        _fillingEssentials = true;
        try
        {
            EssNotch.IsChecked = _settings.Docked;
            EssClassic.IsChecked = !_settings.Docked;
            EssDarkSwitch.IsChecked = _settings.DarkTheme;
            EssHoverSwitch.IsChecked = _settings.ExpandOnHover;
            EssYieldSwitch.IsChecked = _settings.YieldToCursor;
            EssAutostartSwitch.IsChecked = Autostart.IsEnabled;
            EssAutoUpdateSwitch.IsChecked = _settings.AutoUpdateCheck;
            EssNotifyIsland.IsChecked = _settings.NotifyDisplay != "system";
            EssNotifySystem.IsChecked = _settings.NotifyDisplay == "system";

            EssPositionBox.Items.Clear();
            foreach (var (id, name) in new[]
                     {
                         ("top", "Сверху по центру"), ("left", "Слева сбоку"),
                         ("right", "Справа сбоку"), ("taskbar", "На панели задач"),
                     })
                EssPositionBox.Items.Add(new ComboBoxItem { Content = L.T(name), Tag = id });
            EssPositionBox.SelectedIndex = Place switch
            {
                IslandPlace.Left => 1,
                IslandPlace.Right => 2,
                IslandPlace.Taskbar => 3,
                _ => 0,
            };

            if (LanguageBox.ItemsSource is System.Collections.IEnumerable options)
            {
                EssLanguageBox.ItemsSource = options;
                foreach (var o in options)
                    if (o is LanguageOption opt && opt.Code == _settings.Language)
                        EssLanguageBox.SelectedItem = o;
            }
        }
        finally { _fillingEssentials = false; }
    }

    private void EssStyle_Checked(object sender, RoutedEventArgs e)
    {
        if (_fillingEssentials || _settingsLoading || !IsLoaded) return;
        _settings.Docked = EssNotch.IsChecked == true;
        ApplyDock(animate: true);
        SavePosition();
        RefreshLookControls();
    }

    private void EssPosition_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_fillingEssentials || _settingsLoading) return;
        if (EssPositionBox.SelectedItem is ComboBoxItem { Tag: string id })
        {
            // same path as the full «Поведение» combo
            PositionBox.SelectedIndex = EssPositionBox.SelectedIndex;
        }
    }

    private void EssDark_Click(object sender, RoutedEventArgs e)
    {
        if (_settingsLoading) return;
        if ((EssDarkSwitch.IsChecked == true) != _settings.DarkTheme) ToggleTheme();
        RefreshEssentials();
    }

    private void EssBehavior_Click(object sender, RoutedEventArgs e)
    {
        _settings.ExpandOnHover = EssHoverSwitch.IsChecked == true;
        _settings.YieldToCursor = EssYieldSwitch.IsChecked == true;
        _settings.Save();
        HoverSwitch.IsChecked = _settings.ExpandOnHover;
        YieldSwitch.IsChecked = _settings.YieldToCursor;
    }

    private void EssAutostart_Click(object sender, RoutedEventArgs e)
    {
        try { Autostart.Set(EssAutostartSwitch.IsChecked == true); }
        catch (Exception ex) { ShowToast("", L.T("Автозапуск не изменён"), ex.Message); }
        EssAutostartSwitch.IsChecked = Autostart.IsEnabled;
        AutostartSwitch.IsChecked = Autostart.IsEnabled;
    }

    private void EssAutoUpdate_Click(object sender, RoutedEventArgs e)
    {
        _settings.AutoUpdateCheck = EssAutoUpdateSwitch.IsChecked == true;
        _settings.Save();
        AutoUpdateSwitch.IsChecked = _settings.AutoUpdateCheck;
    }

    private void EssLanguage_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_fillingEssentials || _settingsLoading) return;
        if (EssLanguageBox.SelectedItem is LanguageOption opt && opt.Code != _settings.Language)
            SwitchLanguage(opt.Code);
    }

    private void EssNotify_Checked(object sender, RoutedEventArgs e)
    {
        if (_fillingEssentials || _settingsLoading || !IsLoaded) return;
        _settings.NotifyDisplay = EssNotifySystem.IsChecked == true ? "system" : "island";
        _settings.Save();
    }

    private void EssGoLook_Click(object sender, RoutedEventArgs e) => OpenSettingsSection(1);
    private void EssGoCharacter_Click(object sender, RoutedEventArgs e) => OpenSettingsSection(2);

    private void OpenSettingsSection(int index)
    {
        if (index >= 0 && index < SettingsNav.Children.Count)
            ((RadioButton)SettingsNav.Children[index]).IsChecked = true;
    }

    // ================================================================ compact tab strip

    /// <summary>Tabs that always sit in the strip; the rest wait behind «Ещё».</summary>
    private RadioButton[] MainStripTabs => [TabHome, TabMusic, TabWeather, TabChat, TabTimer, TabFiles, TabSystem, TabSmartHome];

    private RadioButton[] SecondaryStripTabs => [TabClip, TabNotes, TabPasswords, TabCalendar, TabWidgets, TabMail];

    /// <summary>Secondary tabs hide unless they are the open page; «Ещё» stays last.</summary>
    private void ApplyStripCompaction()
    {
        foreach (var t in SecondaryStripTabs)
            if (!_settings.HiddenTabs.Contains(t.Name))
                t.Visibility = t.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (MoreTabsButton != null && TabStrip.Children.Contains(MoreTabsButton))
        {
            TabStrip.Children.Remove(MoreTabsButton);
            TabStrip.Children.Add(MoreTabsButton);
            MoreTabsButton.Visibility = SecondaryStripTabs.Any(t => !_settings.HiddenTabs.Contains(t.Name))
                ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void MoreTabs_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = MoreTabsButton,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
        };
        foreach (var tab in SecondaryStripTabs.Where(t => !_settings.HiddenTabs.Contains(t.Name)))
        {
            var item = new MenuItem { Header = tab.Content, IsCheckable = true, IsChecked = tab.IsChecked == true };
            var target = tab;
            item.Click += (_, _) => { target.IsChecked = true; };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }
}
