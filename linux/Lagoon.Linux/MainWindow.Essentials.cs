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
/// Linux parity port of Windows 2.21.1–2.21.5; autostart is the XDG autostart entry, honestly
/// labelled «Запускать при входе в систему», and the island-style segments map onto the
/// Linux style cards: «Чёлка» is the black notch, «Классический» the floating pill.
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
        bool notch = EssNotch.IsChecked == true;
        if (notch == _settings.Docked && (!notch || _settings.NotchBlack)) return;
        // same state the style cards write: the notch is docked by shape, black by fill
        _settings.NotchBlack = notch;
        _settings.Docked = notch;
        ApplyPhoto();   // photo/glass step aside for the notch, and come back after it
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

}
