using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Lagoon.Services;
using Lagoon.Views;

namespace Lagoon;

/// <summary>
/// The tree widget ("Ёлка", in the "Для души" group): a New Year tree drawn in code that the
/// user decorates — clicking a bauble slot hangs or takes off an ornament, the garland
/// lights twinkle (still with light graphics / a static island / paused widgets), and the
/// card counts the days to 1 January. Opened, it also offers "decorate all / take all off"
/// and the lights switch. The state lives in the settings, so the tree stays dressed.
/// </summary>
public partial class MainWindow
{
    private Action TreeWidget(Grid body, bool expanded = false)
    {
        var accent = Acc(0x30, 0xD1, 0x58);
        var tree = new Views.TreeView();
        var caption = Caption("\uE789", L.T("Ёлка"), accent);   // star: E734 is not in the Linux icon font
        var days = W("", expanded ? 15 : 12.5, FontWeights.SemiBold);
        days.HorizontalAlignment = HorizontalAlignment.Center;
        days.TextAlignment = TextAlignment.Center;
        var hint = W(L.T("Нажимайте на игрушки, чтобы нарядить ёлку"), 11, null, Dim);
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        hint.TextAlignment = TextAlignment.Center;
        hint.TextWrapping = TextWrapping.Wrap;

        var stack = new DockPanel();
        DockPanel.SetDock(caption, Dock.Top);
        stack.Children.Add(caption);
        var bottom = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        bottom.Children.Add(days);
        if (expanded) bottom.Children.Add(hint);
        DockPanel.SetDock(bottom, Dock.Bottom);
        stack.Children.Add(bottom);
        stack.Children.Add(tree);
        body.Children.Add(stack);

        if (expanded)
        {
            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 34),
            };
            void Changed() { _settings.Save(); TickWidgets(); }
            var all = Pill(L.T("Нарядить всё"), () =>
            {
                _settings.TreeOrnaments = Enumerable.Range(0, Services.NewYear.OrnamentSlots).ToList();
                Changed();
            }, null, double.NaN, 30);
            var none = Pill(L.T("Снять игрушки"), () => { _settings.TreeOrnaments = []; Changed(); }, null, double.NaN, 30);
            var lights = Pill(L.T("Гирлянда"), () => { _settings.TreeLights = !_settings.TreeLights; Changed(); }, null, double.NaN, 30);
            foreach (var b in new[] { all, none, lights }) { b.Padding = new Thickness(12, 0, 12, 0); b.Margin = new Thickness(3, 0, 3, 0); buttons.Children.Add(b); }
            body.Children.Add(buttons);
        }

        // clicking a slot hangs / takes off that bauble — only on the desktop card and its
        // opened view, never in the gallery preview (there a click adds the widget)
        tree.PointerReleased += (_, e) =>
        {
            if (_widgetsEditing || !OnDesktopCard(tree)) return;
            int slot = tree.SlotAt(e.GetPosition(tree));
            if (slot < 0) return;
            e.Handled = true;
            if (!_settings.TreeOrnaments.Remove(slot)) _settings.TreeOrnaments.Add(slot);
            _settings.TreeOrnaments = Services.NewYear.CleanOrnaments(_settings.TreeOrnaments);
            _settings.Save();
            TickWidgets();
        };

        // the twinkle: a slow timer that lives only while this card is on screen with its
        // lights on; it stops itself when the card goes away
        var twinkle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        twinkle.Tick += (_, _) =>
        {
            if (Avalonia.Controls.TopLevel.GetTopLevel(tree) == null || !tree.IsVisible || !_settings.TreeLights
                || AtmosphereReduced || _settings.WidgetsPaused)
            {
                twinkle.Stop();
                return;
            }
            tree.Step(0.12);
        };

        string shown = "", _treeState = "";
        return () =>
        {
            tree.Ornaments = _settings.TreeOrnaments;
            tree.Lights = _settings.TreeLights;
            tree.Reduced = AtmosphereReduced || _settings.WidgetsPaused;
            var now = DateTime.Now;
            string text = Services.NewYear.JustCelebrated(now)
                ? L.T("С Новым годом!")
                : Services.NewYear.DaysToNewYear(now) switch
                {
                    1 => L.T("Завтра Новый год"),
                    var d => L.F("До Нового года: {0} дн.", d),
                };
            if (text != shown) { shown = text; days.Text = text; }
            // a still tree (lights off / light graphics) redraws only when its state changes
            string state = string.Join(",", _settings.TreeOrnaments) + _settings.TreeLights + tree.Reduced;
            if (state != _treeState || (_settings.TreeLights && !tree.Reduced))
            {
                _treeState = state;
                tree.InvalidateVisual();
            }
            if (_settings.TreeLights && !tree.Reduced && Avalonia.Controls.TopLevel.GetTopLevel(tree) != null && tree.IsVisible
                && !twinkle.IsEnabled)
                twinkle.Start();
        };
    }

    /// <summary>Is this element part of a desktop widget card (not the gallery, not a preview)?</summary>
    private static bool OnDesktopCard(DependencyObject element)
    {
        for (var d = element; d != null; d = VisualTreeHelper.GetParent(d))
            if (d is DesktopWidgetWindow) return true;
        return false;
    }
}
