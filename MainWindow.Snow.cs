using System.Windows;
using System.Windows.Controls;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Desktop snow (3.1.0): the switch in the seasonal tile (beside the garland) and the
/// click-through snow window's life — on while the switch is on, hidden over a
/// full-screen app or game, lighter in Lite graphics.
/// </summary>
public partial class MainWindow
{
    private Views.DesktopSnowWindow? _snowWindow;
    private CheckBox? _snowSwitch;

    private void BuildSnowSwitch()
    {
        if (_snowSwitch != null) return;
        _snowSwitch = new CheckBox
        {
            Style = (Style)FindResource("Switch"),
            Content = L.T("Снег на рабочий стол"),
            ToolTip = L.T("Снег падает поверх рабочего стола; клики проходят сквозь него, нагрузка небольшая"),
            IsChecked = _settings.DesktopSnow,
        };
        _snowSwitch.Click += (_, _) =>
        {
            _settings.DesktopSnow = _snowSwitch.IsChecked == true;
            _settings.Save();
            UpdateDesktopSnow();
        };
        SnowHost.Children.Add(_snowSwitch);
        UpdateDesktopSnow();
    }

    private void RefreshSnowSwitch()
    {
        if (_snowSwitch != null) _snowSwitch.IsChecked = _settings.DesktopSnow;
    }

    /// <summary>Once a second on the slow tick and on the switch: show or hide the snow.</summary>
    private void UpdateDesktopSnow()
    {
        bool want = _settings.DesktopSnow && !Settings.Safe && !_fullscreenHidden && !_gameMode;
        if (!want)
        {
            if (_snowWindow?.IsVisible == true) _snowWindow.Hide();
            return;
        }
        _snowWindow ??= new Views.DesktopSnowWindow();
        _snowWindow.Lite = Lite;
        if (!_snowWindow.IsVisible)
        {
            _snowWindow.Show();
            _snowWindow.ExcludeFromCapture(_excluded == true);
        }
    }
}
