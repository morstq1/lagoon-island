using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Lagoon;

/// <summary>
/// The character in the open menu: it watches what you do. Buttons make it hop, switching a page
/// makes it bounce and look, turning something on makes it happy, typing makes it type along.
/// Poke any character and it shows one of seven emotions.
/// </summary>
public partial class MainWindow
{
    private DateTime _menuTypedAt;

    private Views.CharacterMood? MenuBuddyMood() =>
        DateTime.Now - _menuTypedAt < TimeSpan.FromMilliseconds(700) ? Views.CharacterMood.Typing : null;

    private void InitBuddyReactions()
    {
        ExpandedView.AddHandler(Avalonia.Input.InputElement.PointerPressedEvent, new MouseButtonEventHandler((_, e) =>
        {
            if (!MenuBuddy.IsVisible || e.Source is not DependencyObject d) return;
            if (FindUp<ButtonBase>(d) is { } b && b is not ToggleButton) MenuBuddy.Hop(0.45);
        }), Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);

        ExpandedView.AddHandler(ToggleButton.IsCheckedChangedEvent, new RoutedEventHandler((_, e) =>
        {
            if (_settingsLoading || !MenuBuddy.IsVisible || !Island.IsPointerOver) return;
            if (e.Source is ToggleButton { IsChecked: true })
            {
                if (e.Source is RadioButton { GroupName: "Tabs" }) MenuBuddy.Hop(0.9);   // new page: bounce
                else if (e.Source is CheckBox) MenuBuddy.Cheer();                        // switched on: yay
                else MenuBuddy.Hop(0.5);
            }
            else if (e.Source is CheckBox) MenuBuddy.Hop(0.35);
        }), Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);

        ExpandedView.AddHandler(Avalonia.Input.InputElement.KeyDownEvent, new KeyEventHandler((_, e) =>
        {
            if (e.Source is TextBoxBase)
            {
                _menuTypedAt = DateTime.Now;
                if (e.Key == Key.Enter) MenuBuddy.Hop(0.7);
            }
        }), Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private static T? FindUp<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null)
        {
            if (d is T t) return t;
            d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return null;
    }

    /// <summary>Was the click on a character? Then it reacts instead of the island.</summary>
    private bool TryEmote(Avalonia.Input.PointerEventArgs e)
    {
        foreach (var ch in new[] { Character, MenuBuddy, ChatBuddy })
        {
            if (!ch.IsVisible || ch.Kind == "none") continue;
            var p = e.GetPosition(ch);
            if (p.X < -4 || p.Y < -4 || p.X > ch.Bounds.Width + 4 || p.Y > ch.Bounds.Height + 4) continue;
            ch.Emote();
            Kick(1.2);
            return true;
        }
        return false;
    }
}
