using System.Windows;
using System.Windows.Controls;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The real-time translator card in Settings › Behavior, folded like the T9
/// card, plus the Home action and the pill badge. Off by default; while it is
/// on, the keyboard hook translates each finished word in other programs and
/// the badge in the pill (RU→EN / EN→RU / RU↔EN) shows it is live.
/// </summary>
public partial class MainWindow
{
    private void RefreshLiveTranslateCard()
    {
        if (LiveTranslateBody == null) return;
        LiveTranslateBody.Visibility = _settings.LiveTranslateExpanded ? Visibility.Visible : Visibility.Collapsed;
        LiveTranslateToggle.Content = _settings.LiveTranslateExpanded ? L.T("Свернуть карточку") + " ▴" : L.T("Развернуть") + " ▾";
        LiveTranslateStatus.Text = _settings.LiveTranslateEnabled ? L.T("включён") : L.T("выключен");
        LiveTranslateSwitch.IsChecked = _settings.LiveTranslateEnabled;
        LiveTranslateDirectionBox.SelectedIndex = _settings.LiveTranslateDirection switch
        {
            LiveTranslate.RuToEn => 1,
            LiveTranslate.EnToRu => 2,
            _ => 0,
        };
        LiveTranslateBadge.Visibility = _settings.LiveTranslateEnabled ? Visibility.Visible : Visibility.Collapsed;
        LiveTranslateBadgeText.Text = _settings.LiveTranslateDirection switch
        {
            LiveTranslate.RuToEn => "RU→EN",
            LiveTranslate.EnToRu => "EN→RU",
            _ => "RU↔EN",
        };
    }

    private void LiveTranslateToggle_Click(object sender, RoutedEventArgs e)
    {
        _settings.LiveTranslateExpanded = !_settings.LiveTranslateExpanded;
        _settings.Save();
        RefreshLiveTranslateCard();
    }

    private void LiveTranslate_Click(object sender, RoutedEventArgs e) =>
        SetLiveTranslate(LiveTranslateSwitch.IsChecked == true);

    private void LiveTranslateDirection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        _settings.LiveTranslateDirection = LiveTranslateDirectionBox.SelectedIndex switch
        {
            1 => LiveTranslate.RuToEn,
            2 => LiveTranslate.EnToRu,
            _ => LiveTranslate.Auto,
        };
        _settings.Save();
        RefreshLiveTranslateCard();
    }

    /// <summary>Home action / Ctrl+Alt+Y: flip the translator and say so on the pill.</summary>
    private void ToggleLiveTranslate() => SetLiveTranslate(!_settings.LiveTranslateEnabled, announce: true);

    private void SetLiveTranslate(bool on, bool announce = false)
    {
        _settings.LiveTranslateEnabled = on;
        _settings.Save();
        if (!on) LayoutSwitcher.ResetLiveTranslate();   // off means off, even for words in flight
        // the keyboard hook serves the layout switcher, T9 and the translator
        if ((_settings.AutoLayoutSwitch || _settings.T9Enabled || on) && !IsToolRun) LayoutSwitcher.Start();
        else LayoutSwitcher.Stop();
        RefreshLiveTranslateCard();
        BuildHome();
        if (announce)
            ShowToast("", on ? L.T("Переводчик включён") : L.T("Переводчик выключен"),
                on ? L.T("Печатайте в любой программе — слова будут переводиться сами") : null,
                null, ms: 3500);
    }
}
