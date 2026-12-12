using System.Windows;
using System.Windows.Controls;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The real-time translator card in Settings › Behavior, folded like the T9
/// card, plus the Home action and the pill badge. Off by default; while it is
/// on, the keyboard hook translates each finished sentence in other programs
/// (terminal punctuation + space, a short typing pause, or a long chunk) and
/// the badge in the pill shows the chosen language pair.
/// </summary>
public partial class MainWindow
{
    private bool _liveTranslateRefreshing;

    private (string From, string To) LiveTranslatePair => LiveTranslate.EffectivePair(
        _settings.LiveTranslateDirection, _settings.LiveTranslateFrom, _settings.LiveTranslateTo);

    private void RefreshLiveTranslateCard()
    {
        if (LiveTranslateBody == null) return;
        LiveTranslateBody.Visibility = _settings.LiveTranslateExpanded ? Visibility.Visible : Visibility.Collapsed;
        LiveTranslateToggle.Content = _settings.LiveTranslateExpanded ? L.T("Свернуть карточку") + " ▴" : L.T("Развернуть") + " ▾";
        LiveTranslateStatus.Text = _settings.LiveTranslateEnabled ? L.T("включён") : L.T("выключен");
        LiveTranslateSwitch.IsChecked = _settings.LiveTranslateEnabled;

        var (from, to) = LiveTranslatePair;
        _liveTranslateRefreshing = true;
        try
        {
            // refilled every time so the names follow the interface language
            LiveTranslateFromBox.Items.Clear();
            LiveTranslateFromBox.Items.Add(L.T("Авто (определять сам)"));
            foreach (var lang in LiveTranslate.Languages) LiveTranslateFromBox.Items.Add(L.T(lang.Name));
            LiveTranslateToBox.Items.Clear();
            foreach (var lang in LiveTranslate.Languages) LiveTranslateToBox.Items.Add(L.T(lang.Name));
            LiveTranslateFromBox.SelectedIndex = from == LiveTranslate.Auto
                ? 0
                : 1 + LiveTranslate.Languages.ToList().FindIndex(l => l.Code == from);
            LiveTranslateToBox.SelectedIndex =
                LiveTranslate.Languages.ToList().FindIndex(l => l.Code == to);
        }
        finally { _liveTranslateRefreshing = false; }

        LiveTranslateBadge.Visibility = _settings.LiveTranslateEnabled ? Visibility.Visible : Visibility.Collapsed;
        LiveTranslateBadgeText.Text = $"{BadgeCode(from)}→{BadgeCode(to)}";
    }

    private static string BadgeCode(string code) =>
        code == LiveTranslate.Auto ? "AUTO" : code.Split('-')[0].ToUpperInvariant();

    private void SaveLiveTranslatePair(string from, string to)
    {
        _settings.LiveTranslateFrom = from;
        _settings.LiveTranslateTo = to;
        // keep the legacy direction in step for older builds reading the same file
        _settings.LiveTranslateDirection = (from, to) switch
        {
            ("ru", "en") => LiveTranslate.RuToEn,
            ("en", "ru") => LiveTranslate.EnToRu,
            _ => LiveTranslate.Auto,
        };
        _settings.Save();
        LayoutSwitcher.ResetLiveTranslate();   // a half-typed sentence belongs to the old pair
        RefreshLiveTranslateCard();
    }

    private void LiveTranslatePair_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _liveTranslateRefreshing) return;
        int fromIndex = LiveTranslateFromBox.SelectedIndex;
        int toIndex = LiveTranslateToBox.SelectedIndex;
        if (fromIndex < 0 || toIndex < 0) return;
        string from = fromIndex == 0 ? LiveTranslate.Auto : LiveTranslate.Languages[fromIndex - 1].Code;
        string to = LiveTranslate.Languages[toIndex].Code;
        if (from == to) to = from == "en" ? "ru" : "en";   // same language both sides: nudge the target
        SaveLiveTranslatePair(from, to);
    }

    private void LiveTranslateSwap_Click(object sender, RoutedEventArgs e)
    {
        var (from, to) = LiveTranslatePair;
        // swapping out of auto pins the old target as the source and flips the target
        // across the old RU↔EN pair; a fixed pair simply trades places
        if (from == LiveTranslate.Auto)
            SaveLiveTranslatePair(to, to == "en" ? "ru" : "en");
        else
            SaveLiveTranslatePair(to, from);
    }

    private void LiveTranslateToggle_Click(object sender, RoutedEventArgs e)
    {
        _settings.LiveTranslateExpanded = !_settings.LiveTranslateExpanded;
        _settings.Save();
        RefreshLiveTranslateCard();
    }

    private void LiveTranslate_Click(object sender, RoutedEventArgs e) =>
        SetLiveTranslate(LiveTranslateSwitch.IsChecked == true);

    /// <summary>Home action / Ctrl+Alt+Y: flip the translator and say so on the pill.</summary>
    private void ToggleLiveTranslate() => SetLiveTranslate(!_settings.LiveTranslateEnabled, announce: true);

    private void SetLiveTranslate(bool on, bool announce = false)
    {
        _settings.LiveTranslateEnabled = on;
        _settings.Save();
        if (!on) LayoutSwitcher.ResetLiveTranslate();   // off means off, even for sentences in flight
        // the keyboard hook serves the layout switcher, T9 and the translator
        if ((_settings.AutoLayoutSwitch || _settings.T9Enabled || on) && !IsToolRun) LayoutSwitcher.Start();
        else LayoutSwitcher.Stop();
        RefreshLiveTranslateCard();
        BuildHome();
        if (announce)
            ShowToast("", on ? L.T("Переводчик включён") : L.T("Переводчик выключен"),
                on ? L.T("Печатайте в любой программе — предложения будут переводиться сами") : null,
                null, ms: 3500);
    }
}
