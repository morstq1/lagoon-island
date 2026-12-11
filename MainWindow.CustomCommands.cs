using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The user's own command-bar commands (Settings &gt; Actions): a name to type in the command bar and
/// what it opens — a program, a site, a folder or a file, worked out from the value itself
/// (<see cref="CustomCommands.Classify"/>). The list lives in the settings; the command bar picks the
/// commands up by name next to the built-in ones (see BuildCommands).
/// </summary>
public partial class MainWindow
{
    private CustomCommand? _editingCommand;

    /// <summary>Rebuilds the list of own commands. The editor fields below it are left as they are.</summary>
    private void RefreshCustomCommandRows()
    {
        if (CustomCommandRows == null) return;
        CustomCommandRows.Children.Clear();
        foreach (var command in _settings.CustomCommands)
        {
            var delete = new Button
            {
                Style = (Style)FindResource("GhostPill"), Content = L.T("Удалить"),
                Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            var edit = new Button
            {
                Style = (Style)FindResource("GhostPill"), Content = L.T("Изменить"),
                Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            var c = command;
            edit.Click += (_, _) => EditCustomCommand(c);
            delete.Click += (_, _) =>
            {
                _settings.CustomCommands.Remove(c);
                if (_editingCommand == c) CancelCustomCommandEdit();
                _settings.Save();
                RefreshCustomCommandRows();
                Remeasure();
            };
            DockPanel.SetDock(delete, Dock.Right);
            DockPanel.SetDock(edit, Dock.Right);

            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(new TextBlock { Text = c.Name, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis });
            texts.Children.Add(new TextBlock
            {
                Text = c.Value, Style = (Style)FindResource("Muted"), Margin = new Thickness(0, 1, 10, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });

            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            row.Children.Add(delete);
            row.Children.Add(edit);
            row.Children.Add(texts);
            CustomCommandRows.Children.Add(row);
        }
        CustomCommandsEmpty.Visibility = _settings.CustomCommands.Count == 0
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void EditCustomCommand(CustomCommand command)
    {
        _editingCommand = command;
        CustomCommandNameBox.Text = command.Name;
        CustomCommandValueBox.Text = command.Value;
        CustomCommandSaveButton.Content = L.T("Сохранить");
        CustomCommandCancelButton.Visibility = Visibility.Visible;
        CustomCommandStatus.Text = "";
        CustomCommandNameBox.Focus();
        Keyboard.Focus(CustomCommandNameBox);
        Remeasure();
    }

    private void CancelCustomCommandEdit()
    {
        _editingCommand = null;
        CustomCommandNameBox.Text = "";
        CustomCommandValueBox.Text = "";
        CustomCommandSaveButton.Content = L.T("Добавить");
        CustomCommandCancelButton.Visibility = Visibility.Collapsed;
        CustomCommandStatus.Text = "";
    }

    private void CustomCommandCancel_Click(object sender, RoutedEventArgs e)
    {
        CancelCustomCommandEdit();
        Remeasure();
    }

    private void CustomCommandSave_Click(object sender, RoutedEventArgs e) => SaveCustomCommand();

    private void CustomCommandBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        SaveCustomCommand();
    }

    /// <summary>Adds the command from the editor fields, or saves the one being edited. Empty fields are refused.</summary>
    private void SaveCustomCommand()
    {
        var name = CustomCommandNameBox.Text.Trim();
        var value = CustomCommandValueBox.Text.Trim();
        if (!CustomCommands.IsValid(name, value))
        {
            CustomCommandStatus.Text = L.T("Заполните имя и значение.");
            return;
        }
        if (_settings.CustomCommands.Any(c => c != _editingCommand &&
                c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            CustomCommandStatus.Text = L.T("Команда с таким именем уже есть.");
            return;
        }
        if (_editingCommand == null) _settings.CustomCommands.Add(new CustomCommand { Name = name, Value = value });
        else { _editingCommand.Name = name; _editingCommand.Value = value; }
        _settings.Save();
        CancelCustomCommandEdit();
        RefreshCustomCommandRows();
        Remeasure();
    }

    /// <summary>Fill the value from the Windows picker instead of typing a path.</summary>
    private void CustomCommandFile_Click(object sender, RoutedEventArgs e)
    {
        if (PickPath(folder: false, L.T("Добавить файл или программу"), L.T("Все файлы") + "|*.*") is { } path)
            CustomCommandValueBox.Text = path;
    }

    private void CustomCommandFolder_Click(object sender, RoutedEventArgs e)
    {
        if (PickPath(folder: true, L.T("Добавить папку")) is { } path)
            CustomCommandValueBox.Text = path;
    }
}
