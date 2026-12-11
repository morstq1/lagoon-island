using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Settings > Behavior: the user's own words the automatic layout switching
/// must never fix, on top of the built-in exceptions ("пк", "тг", "лол", …).
/// Stored lower case in <see cref="Settings.LayoutNeverConvertWords"/> and
/// handed to <see cref="LayoutSwitcher"/> as a fresh snapshot on every change,
/// so the keyboard hook thread always reads a whole, finished list.
/// </summary>
public partial class MainWindow
{
    /// <summary>Rebuild the exception-word chips and sync the switcher with the stored list.</summary>
    private void RefreshLayoutExceptions()
    {
        _settings.LayoutNeverConvertWords ??= [];
        // tidy what an older/hand-edited file may hold: lower case, no empties, no duplicates
        var tidy = new List<string>();
        foreach (var word in _settings.LayoutNeverConvertWords)
        {
            var normalized = LayoutSwitcher.NormalizeNeverConvertWord(word);
            if (normalized.Length > 0 && !tidy.Contains(normalized)) tidy.Add(normalized);
        }
        _settings.LayoutNeverConvertWords = tidy;
        LayoutSwitcher.SetUserNeverConvert(tidy);

        LayoutExceptionChips.Children.Clear();
        foreach (var word in tidy)
        {
            var b = new Button { Style = (Style)FindResource("GhostPill"), Padding = new Thickness(12, 5, 10, 5),
                                 Margin = new Thickness(0, 0, 6, 6), ToolTip = L.T("Убрать") };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = word, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis,
                                             VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = "  ✕", Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center });
            b.Content = row;
            var w = word;
            b.Click += (_, _) =>
            {
                _settings.LayoutNeverConvertWords.Remove(w);
                _settings.Save();
                RefreshLayoutExceptions();
                Remeasure();
            };
            LayoutExceptionChips.Children.Add(b);
        }
        LayoutExceptionsEmpty.Visibility = tidy.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void LayoutExceptionAdd_Click(object sender, RoutedEventArgs e) => AddLayoutExceptions();

    private void LayoutExceptionBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) AddLayoutExceptions();
    }

    /// <summary>Add the typed word (several at once, separated by spaces or commas, also work).</summary>
    private void AddLayoutExceptions()
    {
        _settings.LayoutNeverConvertWords ??= [];
        bool changed = false;
        foreach (var part in LayoutExceptionBox.Text.Split(
                     new[] { ' ', '\t', ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var word = LayoutSwitcher.NormalizeNeverConvertWord(part);
            if (word.Length == 0 || word.Length > 64) continue;   // the hook never buffers a longer word
            if (_settings.LayoutNeverConvertWords.Contains(word)) continue;
            _settings.LayoutNeverConvertWords.Add(word);
            changed = true;
        }
        LayoutExceptionBox.Text = "";
        if (!changed) return;
        _settings.Save();
        RefreshLayoutExceptions();
        Remeasure();
    }
}
