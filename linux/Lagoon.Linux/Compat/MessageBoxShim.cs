// WPF MessageBox (Yes/No) на Linux: собственное модальное окно в стиле острова,
// асинхронное (Avalonia не умеет синхронные диалоги). Кнопки «Да»/«Нет»,
// по умолчанию фокус на «Нет», как в оригинале (MessageBoxResult.No).
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace System.Windows;

public enum MessageBoxButton { OK, OKCancel, YesNo, YesNoCancel }
public enum MessageBoxImage { None, Question, Warning, Error, Information }
public enum MessageBoxResult { None, OK, Cancel, Yes, No }

public static class MessageBox
{
    public static async Task<MessageBoxResult> ShowAsync(Avalonia.Controls.Window owner, string text, string caption,
        MessageBoxButton button = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.None,
        MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        var tcs = new TaskCompletionSource<MessageBoxResult>();
        var yes = new Button { Content = "Да", MinWidth = 84, HorizontalContentAlignment = HorizontalAlignment.Center };
        var no = new Button { Content = "Нет", MinWidth = 84, HorizontalContentAlignment = HorizontalAlignment.Center };
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        if (button is MessageBoxButton.YesNo or MessageBoxButton.YesNoCancel) { row.Children.Add(yes); row.Children.Add(no); }
        else { yes.Content = "OK"; row.Children.Add(yes); }

        var win = new Avalonia.Controls.Window
        {
            Title = caption, Width = 380, SizeToContent = SizeToContent.Height,
            SystemDecorations = Avalonia.Controls.SystemDecorations.None,
            TransparencyLevelHint = new[] { Avalonia.Controls.WindowTransparencyLevel.Transparent },
            Background = Brushes.Transparent, ShowInTaskbar = false, Topmost = true,
            WindowStartupLocation = Avalonia.Controls.WindowStartupLocation.CenterOwner,
            Content = new Border
            {
                CornerRadius = new CornerRadius(20), Padding = new Thickness(20, 18, 20, 16),
                Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x1C, 0x1C, 0x20)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Child = new StackPanel
                {
                    Spacing = 16,
                    Children =
                    {
                        new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 14,
                                        Foreground = Brushes.White },
                        row,
                    },
                },
            },
        };
        yes.Click += (_, _) => { tcs.TrySetResult(button == MessageBoxButton.OK ? MessageBoxResult.OK : MessageBoxResult.Yes); win.Close(); };
        no.Click += (_, _) => { tcs.TrySetResult(MessageBoxResult.No); win.Close(); };
        win.Closed += (_, _) => tcs.TrySetResult(defaultResult == MessageBoxResult.None ? MessageBoxResult.No : defaultResult);
        win.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Escape) win.Close();
            if (e.Key == Avalonia.Input.Key.Enter && defaultResult != MessageBoxResult.No) yes.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        };
        await win.ShowDialog(owner);
        return await tcs.Task;
    }
}
