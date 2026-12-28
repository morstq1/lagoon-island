using System.Windows;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The T9 card in Settings › Behavior: folded like the Zapret card — title,
/// on/off status and an expand button; inside, the master switch and what
/// T9 does or does not do. T9 is off by default and only runs when the user
/// turns it on here.
/// </summary>
public partial class MainWindow
{
    private void RefreshT9Card()
    {
        T9Body.Visibility = _settings.T9Expanded ? Visibility.Visible : Visibility.Collapsed;
        T9Toggle.Content = _settings.T9Expanded ? L.T("Свернуть карточку") + " ▴" : L.T("Развернуть") + " ▾";
        T9Status.Text = _settings.T9Enabled ? L.T("включён") : L.T("выключен");
        T9Switch.IsChecked = _settings.T9Enabled;
        T9TyposSwitch.IsChecked = _settings.T9FixTypos;
        T9CapitalizeSwitch.IsChecked = _settings.T9Capitalize;
        T9PeriodSwitch.IsChecked = _settings.T9Period;
        T9SpacesSwitch.IsChecked = _settings.T9Spaces;
        T9DoubleSpaceSwitch.IsChecked = _settings.T9DoubleSpacePeriod;
        SmartHintsSwitch.IsChecked = _settings.SmartInputHints;
        bool on = _settings.T9Enabled;
        T9TyposSwitch.IsEnabled = on;
        T9CapitalizeSwitch.IsEnabled = on;
        T9PeriodSwitch.IsEnabled = on;
        T9SpacesSwitch.IsEnabled = on;
        T9DoubleSpaceSwitch.IsEnabled = on;
    }

    private void SmartHints_Click(object sender, RoutedEventArgs e)
    {
        _settings.SmartInputHints = SmartHintsSwitch.IsChecked == true;
        _settings.Save();
    }

    private void T9Toggle_Click(object sender, RoutedEventArgs e)
    {
        _settings.T9Expanded = !_settings.T9Expanded;
        _settings.Save();
        RefreshT9Card();
    }

    private void T9_Click(object sender, RoutedEventArgs e)
    {
        _settings.T9Enabled = T9Switch.IsChecked == true;
        _settings.T9FixTypos = T9TyposSwitch.IsChecked == true;
        _settings.T9Capitalize = T9CapitalizeSwitch.IsChecked == true;
        _settings.T9Period = T9PeriodSwitch.IsChecked == true;
        _settings.T9Spaces = T9SpacesSwitch.IsChecked == true;
        _settings.T9DoubleSpacePeriod = T9DoubleSpaceSwitch.IsChecked == true;
        _settings.Save();
        // the keyboard hook serves both the layout switcher and T9
        if ((_settings.AutoLayoutSwitch || _settings.T9Enabled || _settings.LiveTranslateEnabled) && !IsToolRun) LayoutSwitcher.Start();
        else LayoutSwitcher.Stop();
        RefreshT9Card();
    }
}
