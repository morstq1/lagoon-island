using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The folder widget: the top level of a folder the user chose, as the file manager shows it — subfolders
/// first, then files, each with its real icon. A click opens the file (a subfolder opens in the file
/// manager); the header opens the whole folder and changes which folder it is. A folder that was deleted
/// or is on a drive that is gone says so on the card instead of failing. Dropping a folder on the card
/// makes it the one. Opening goes through xdg-open with the path as a single argument — a file's name
/// is never a command.
/// </summary>
public partial class MainWindow
{
    /// <summary>Chooses the folder widget's folder with the system dialog; the card follows at once.</summary>
    private void ChooseWidgetFolder(Action? after = null) => _ = ChooseWidgetFolderAsync(after);

    private async Task ChooseWidgetFolderAsync(Action? after)
    {
        try
        {
            string? start = Directory.Exists(_settings.WidgetFolderPath) ? _settings.WidgetFolderPath : null;
            string? picked = await Pickers.PickFolderAsync(this, L.T("Выбрать папку…"), start);
            if (picked != null)
            {
                _settings.WidgetFolderPath = picked;
                _settings.Save();
                TickWidgets();   // the card (and its gallery preview) re-reads the new folder
            }
        }
        catch (Exception e) { Log.Write("folder widget: choose: " + e.Message); }
        after?.Invoke();
    }

    /// <summary>Opens the folder widget's folder in the file manager (honestly, if it is no longer there).</summary>
    private void OpenWidgetFolder()
    {
        string path = _settings.WidgetFolderPath;
        if (!Directory.Exists(path))
        {
            ShowToast("\uE8B7", L.T("Папка недоступна"), path.Length > 0 ? path : L.T("Папка не выбрана"));
            return;
        }
        OpenPath(path);
    }

    /// <summary>Opens a file or folder the way a double click in the file manager would:
    /// xdg-open with the path as one argument, never through a shell.</summary>
    private void OpenPath(string path)
    {
        if (Settings.ReadOnly) return;   // demo pictures never open anything
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            ShowToast("\uE783", L.T("Не получилось"), Path.GetFileName(path));
            TickWidgets();   // it vanished under the card: re-read the folder
            return;
        }
        if (!LinuxEnv.Open(path))
            ShowToast("\uE783", L.T("Не получилось"), Path.GetFileName(path));
    }

    /// <summary>
    /// The card, built for a span of cols×rows cells (the opened view asks for 6×6): as many file tiles as
    /// fit, the rest behind a "+N" tile that opens the folder. The folder is re-read when it changes on
    /// disk (its write time, checked on the widget tick) and at least every 15 seconds.
    /// </summary>
    private Action FolderWidget(Grid body, int cols, int rows, bool expanded = false)
    {
        var accent = Acc(0xFF, 0xC8, 0x2E);
        bool compact = cols <= 2 && rows <= 2;
        double tileW = cols <= 2 ? 62 : cols >= 6 ? 80 : 76;
        double tileH = compact ? 50 : 74;
        double iconSize = compact ? 26 : 36;
        double bodyW = Spec.Span(cols) - 32;
        double bodyH = expanded ? 520 - 28 : Spec.Span(rows) - 28;
        int perRow = Math.Max(1, (int)(bodyW / tileW));
        int rowsFit = Math.Max(1, (int)((bodyH - (compact ? 26 : 36)) / tileH));
        int capacity = perRow * rowsFit;

        // header: the folder's name, open and change-folder buttons
        var title = W(L.T("Папка"), compact ? 12.5 : 13.5, FontWeights.SemiBold, accent);
        title.VerticalAlignment = VerticalAlignment.Center;
        var headIcon = Glyph("\uE8B7", compact ? 12 : 13, accent);
        headIcon.Margin = new Thickness(0, 0, 6, 0);
        double key = compact ? 24 : 28;
        var openKey = WKey(Glyph("\uE8DA", compact ? 11 : 12), null, null, OpenWidgetFolder, key, key, name: L.T("Открыть папку"));
        var changeKey = WKey(Glyph("\uE70F", compact ? 11 : 12), null, null, () => ChooseWidgetFolder(), key, key, name: L.T("Сменить папку…"));
        changeKey.Margin = new Thickness(6, 0, 0, 0);
        var keys = new StackPanel { Orientation = Orientation.Horizontal, Children = { openKey, changeKey } };
        var head = new DockPanel { Margin = new Thickness(0, 0, expanded ? 36 : 0, compact ? 2 : 6) };
        DockPanel.SetDock(keys, Dock.Right);
        head.Children.Add(keys);
        head.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { headIcon, title } });

        var tiles = new WrapPanel { VerticalAlignment = VerticalAlignment.Top };
        var state = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var content = new Grid { Children = { tiles, state } };
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        root.Children.Add(head);
        Grid.SetRow(content, 1);
        root.Children.Add(content);
        body.Children.Add(root);

        // a folder dropped on the card becomes its folder (like the photos widget takes its source)
        if (body.Parent is Grid view)
        {
            Avalonia.Input.DragDrop.SetAllowDrop(view, true);
            view.AddHandler(Avalonia.Input.DragDrop.DropEvent, (_, e) =>
            {
                if (_widgetsEditing || Settings.ReadOnly) return;
                var paths = Avalonia.Input.DataObjectExtensions.GetFiles(e.Data)
                    ?.Select(f => Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(f))
                    .Where(x => x != null).Cast<string>().ToArray();
                if (paths is not { Length: > 0 }) return;
                if (!Directory.Exists(paths[0])) return;
                _settings.WidgetFolderPath = paths[0];
                _settings.Save();
                TickWidgets();
            });
            view.AddHandler(Avalonia.Input.DragDrop.DragOverEvent, (_, e) =>
            {
                e.DragEffects = Avalonia.Input.DataObjectExtensions.GetFiles(e.Data)?.Any() == true
                    ? Avalonia.Input.DragDropEffects.Link : Avalonia.Input.DragDropEffects.None;
                e.Handled = true;
            });
        }

        FrameworkElement Tile(FolderWidgetEntry entry)
        {
            var stack = new StackPanel { Width = tileW - 6, VerticalAlignment = VerticalAlignment.Center };
            var icon = ShellIcons.Get(entry.Path, 64);
            if (icon != null)
            {
                var img = new Image { Width = iconSize, Height = iconSize, Source = icon, HorizontalAlignment = HorizontalAlignment.Center };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                stack.Children.Add(img);
            }
            else
            {
                var g = Glyph(entry.IsFolder ? "\uE8B7" : "\uE8A5", iconSize * 0.8, entry.IsFolder ? accent : Dim);
                g.HorizontalAlignment = HorizontalAlignment.Center;
                g.Height = iconSize;
                stack.Children.Add(g);
            }
            var name = W(entry.Name, compact ? 10.5 : 11);
            name.TextWrapping = TextWrapping.Wrap;
            name.TextAlignment = TextAlignment.Center;
            name.MaxHeight = compact ? 15 : 30;
            name.Margin = new Thickness(0, 3, 0, 0);
            stack.Children.Add(name);
            var path = entry.Path;
            return WKey(stack, Brushes.Transparent, null, () => OpenPath(path), tileW, tileH, 12, name: entry.Name);
        }

        void ShowState(string glyph, string text, string? sub, string button, Action click)
        {
            tiles.IsVisible = false;
            state.IsVisible = true;
            state.Children.Clear();
            var g = Glyph(glyph, compact ? 22 : 30, Dim);
            g.HorizontalAlignment = HorizontalAlignment.Center;
            state.Children.Add(g);
            var t = W(text, compact ? 12.5 : 14, FontWeights.SemiBold);
            t.TextWrapping = TextWrapping.Wrap;
            t.TextAlignment = TextAlignment.Center;
            t.Margin = new Thickness(4, 6, 4, 0);
            state.Children.Add(t);
            if (sub is { Length: > 0 })
            {
                var s = W(sub, 11, null, Dim);
                s.TextWrapping = TextWrapping.Wrap;
                s.TextAlignment = TextAlignment.Center;
                s.MaxHeight = 30;
                s.Margin = new Thickness(4, 3, 4, 0);
                state.Children.Add(s);
            }
            var b = Pill(button, click, null, double.NaN, 30);
            b.Padding = new Thickness(14, 0, 14, 0);
            b.HorizontalAlignment = HorizontalAlignment.Center;
            b.Margin = new Thickness(0, 10, 0, 0);
            state.Children.Add(b);
        }

        string shownKey = "-";
        string scannedPath = "\0";
        DateTime scannedAt = DateTime.MinValue, folderStamp = DateTime.MinValue;
        FolderWidgetListing listing = new(FolderWidgetStatus.NotChosen, [], 0, false);

        void Render()
        {
            string path = _settings.WidgetFolderPath;
            title.Text = listing.Status == FolderWidgetStatus.NotChosen || Settings.ReadOnly
                ? L.T("Папка")
                : FolderWidgetFiles.DisplayName(path);
            openKey.IsVisible = listing.Status == FolderWidgetStatus.Ok;
            switch (listing.Status)
            {
                case FolderWidgetStatus.NotChosen:
                    ShowState("\uE8B7", L.T("Папка не выбрана"), L.T("Выберите папку, чтобы видеть её файлы здесь"),
                              L.T("Выбрать папку…"), () => ChooseWidgetFolder());
                    return;
                case FolderWidgetStatus.Unavailable:
                    ShowState("\uE783", L.T("Папка недоступна"), path,
                              L.T("Сменить папку…"), () => ChooseWidgetFolder());
                    return;
            }
            if (listing.Entries.Count == 0)
            {
                ShowState("\uE8B7", L.T("Папка пуста"), null, L.T("Открыть папку"), OpenWidgetFolder);
                return;
            }
            state.IsVisible = false;
            tiles.IsVisible = true;
            tiles.Children.Clear();
            bool overflow = listing.Total > capacity;
            int take = overflow ? Math.Max(0, capacity - 1) : listing.Entries.Count;
            foreach (var entry in listing.Entries.Take(take)) tiles.Children.Add(Tile(entry));
            if (overflow)
            {
                int rest = listing.Total - take;
                var more = new StackPanel { Width = tileW - 6, VerticalAlignment = VerticalAlignment.Center };
                var plus = W($"+{rest}{(listing.TotalIsLowerBound ? "+" : "")}", 16, FontWeights.SemiBold, accent);
                plus.HorizontalAlignment = HorizontalAlignment.Center;
                var word = W(L.T("ещё"), 11, null, Dim);
                word.HorizontalAlignment = HorizontalAlignment.Center;
                more.Children.Add(plus);
                more.Children.Add(word);
                tiles.Children.Add(WKey(more, null, null, OpenWidgetFolder, tileW, tileH, 12, name: L.T("Открыть папку")));
            }
        }

        return () =>
        {
            string path = Settings.ReadOnly ? "" : _settings.WidgetFolderPath;
            var now = DateTime.Now;
            DateTime stamp = DateTime.MinValue;
            try { if (path.Length > 0) stamp = Directory.GetLastWriteTimeUtc(path); } catch { /* gone: the scan says so */ }
            bool stale = path != scannedPath || stamp != folderStamp || (now - scannedAt).TotalSeconds >= 15;
            if (!stale) return;
            scannedPath = path;
            folderStamp = stamp;
            scannedAt = now;
            listing = Settings.ReadOnly ? DemoFolderListing() : FolderWidgetFiles.Scan(path);
            string key = listing.Status + "|" + path + "|" + listing.Total + "|" +
                         string.Join("\n", listing.Entries.Take(capacity).Select(e => e.Path));
            if (key == shownKey) return;
            shownKey = key;
            Render();
        };
    }

    /// <summary>Demo pictures: a made-up folder, never the user's real files.</summary>
    private static FolderWidgetListing DemoFolderListing()
    {
        var entries = new[]
        {
            new FolderWidgetEntry("", "Фото", true),
            new FolderWidgetEntry("", "Работа", true),
            new FolderWidgetEntry("", "Отчёт.docx", false),
            new FolderWidgetEntry("", "Бюджет.xlsx", false),
            new FolderWidgetEntry("", "Презентация.pptx", false),
            new FolderWidgetEntry("", "Заметки.txt", false),
            new FolderWidgetEntry("", "Архив.zip", false),
            new FolderWidgetEntry("", "Музыка.mp3", false),
        };
        return new FolderWidgetListing(FolderWidgetStatus.Ok, entries, entries.Length, false);
    }
}
