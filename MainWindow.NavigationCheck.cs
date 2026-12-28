#if DEBUG
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Lagoon.Services;

namespace Lagoon;

public partial class MainWindow
{
    // Run in a clean Windows test account/VM: --cover --run navcheck <folder>
    // Real WPF renders, not mockups. Do not use a profile with personal data.
    private async Task RunNavigationCheckAsync(string folder)
    {
        Directory.CreateDirectory(folder);
        var results = new List<string>();
        bool failed = false;
        void Check(bool condition, string message)
        {
            results.Add((condition ? "PASS " : "FAIL ") + message);
            failed |= !condition;
        }
        try
        {
            Settings.ReadOnly = true;
            _settings.ExpandOnHover = false;
            _settings.HiddenTabs = [];
            _settings.TabOrder = [];
            _settings.Character = "clawd";
            _settings.IslandPosition = "top";
            _settings.LiteGraphics = false;
            NoClickOutside = true;
            _demoIdle = true;
            UpdateMediaUi();
            ApplyTabLayout();
            foreach (bool docked in new[] { false, true })
            foreach (var (theme, newYear) in new[] { ("midnight", "off"), ("midnight", "on"), ("winter", "off"), ("winter", "on") })
            {
                string prefix = $"{(docked ? "notch" : "classic")}-{theme}-newyear-{newYear}";
                _pinnedOpen = false;
                _settings.Docked = docked;
                _settings.NewYearMode = newYear;
                ApplyThemePreset(BuiltInThemes.First(t => t.Id == theme));
                ApplyDock(animate: false);
                SetMode(Mode.Compact);
                await Task.Delay(1800);
                Check(_mode == Mode.Compact && NewYearLayer.Visibility == (newYear == "on" ? Visibility.Visible : Visibility.Collapsed), prefix + " compact mode and New Year visibility");
                SnapLive(folder, prefix + "-compact");
                _pinnedOpen = true;
                TabHome.IsChecked = true;
                Expand();
                foreach (var tab in Tabs)
                {
                    tab.IsChecked = true;
                    await Task.Delay(2000);
                    UpdateLayout();
                    string label = prefix + "-" + tab.Name;
                    Check(_mode == Mode.Expanded && CurrentPage.IsVisible && Tabs.Count(t => t.IsChecked == true) == 1 && tab.IsChecked == true, label + " active page");
                    var visible = TabStrip.Children.OfType<RadioButton>().Where(t => t.IsVisible).ToArray();
                    Check(visible.Length == 14 && visible.All(t => Math.Abs(t.ActualWidth - 34) < 1 && Math.Abs(t.ActualHeight - 34) < 1 && t.Opacity == 1 && t.IsEnabled), label + " 13 tabs + gear visible, 34x34");
                    Check(visible.Length == 14 && visible[^1] == TabSettings, label + " gear last in the row");
                    Check(TabArea.TranslatePoint(new Point(0, 0), ExpandedView).Y < PagesScroll.TranslatePoint(new Point(0, 0), ExpandedView).Y,
                          label + " tab row under the header, above the page (no bottom dock)");
                    if (visible.Length == 14)
                    {
                        var offsets = visible.Select(t => VisualTreeHelper.GetOffset(t)).ToArray();
                        Check(offsets.Zip(offsets.Skip(1), (a, b) => Math.Abs(b.X - a.X - 36) < 1 && Math.Abs(b.Y - a.Y) < 1).All(x => x), label + " one row, 2 DIP gaps");
                    }
                    Check(TabStrip.TestHasPill, label + " rubber selection present (gear included)");
                    {
                        var at = VisualTreeHelper.GetOffset(tab);
                        var pill = TabStrip.TestState;
                        Check(Math.Abs(pill.From - at.X) <= 2 && Math.Abs(pill.To - at.X - tab.ActualWidth) <= 2, label + " rubber settled under active tab");
                    }
                    Check(!Season.Compact && Season.SuppressGarland && NewYearLayer.SuppressGarland, label + " garlands suppressed");
                    SnapLive(folder, label);
                }
            }
        }
        catch (Exception ex) { Check(false, ex.ToString()); }
        File.WriteAllLines(Path.Combine(folder, "navigation-results.txt"), results);
        Application.Current.Shutdown(failed ? 1 : 0);
    }
}
#endif
