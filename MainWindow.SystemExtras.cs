using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// System page cards: Windows notification history, the network monitor and disk cleanup.
/// Each is folded until opened; the heavy reads happen only then.
/// </summary>
public partial class MainWindow
{
    private static void FoldToggle(Button button, StackPanel body, Action onOpen)
    {
        bool open = body.Visibility != Visibility.Visible;
        body.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        button.Content = open ? L.T("Свернуть ▴") : L.T("Развернуть ▾");
        if (open) onOpen();
    }

    private TextBlock ExtraNote(string text) => new()
    {
        Text = text, Style = (Style)FindResource("Muted"), FontSize = 12, TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 3, 0, 3),
    };

    // ------------------------------------------------------------------ notification history

    private void NotifyHistoryToggle_Click(object sender, RoutedEventArgs e) =>
        FoldToggle(NotifyHistoryToggle, NotifyHistoryBody, () => _ = LoadNotifyHistoryAsync());

    private async Task LoadNotifyHistoryAsync()
    {
        NotifyHistoryList.Children.Clear();
        NotifyHistoryNote.Visibility = Visibility.Collapsed;
        NotifyHistorySettings.Visibility = Visibility.Collapsed;
        if (!_notifications.Available || NotificationMirror.CenterDisabled())
        {
            NotifyHistoryNote.Text = NotificationMirror.CenterDisabled()
                ? L.T("Центр уведомлений Windows выключен политикой системы — Windows не хранит уведомления, показывать нечего.")
                : L.T("Windows не разрешила острову читать уведомления. Разрешите доступ в настройках Windows — и здесь появится история.");
            NotifyHistoryNote.Visibility = Visibility.Visible;
            NotifyHistorySettings.Visibility = Visibility.Visible;
            Remeasure();
            return;
        }
        var history = await _notifications.HistoryAsync();
        if (history.Count == 0) NotifyHistoryList.Children.Add(ExtraNote(L.T("Уведомлений пока нет.")));
        foreach (var n in history)
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var when = new TextBlock
            {
                Text = n.At.Date == DateTime.Today ? n.At.ToString("HH:mm") : n.At.ToString("dd.MM HH:mm"),
                Style = (Style)FindResource("Muted"), FontSize = 11, Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(when, Dock.Right);
            row.Children.Add(when);
            var texts = new StackPanel();
            texts.Children.Add(new TextBlock
            {
                Text = n.App.Length > 0 && n.Title != n.App ? $"{n.App} · {n.Title}" : n.Title,
                FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
            });
            if (n.Body.Length > 0)
                texts.Children.Add(new TextBlock
                {
                    Text = n.Body, Style = (Style)FindResource("Muted"), FontSize = 11.5,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
            row.Children.Add(texts);
            NotifyHistoryList.Children.Add(row);
        }
        Remeasure();
    }

    private void NotifyHistorySettings_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:notifications") { UseShellExecute = true }); }
        catch (Exception ex) { Log.Write("notify settings: " + ex.GetType().Name); }
    }

    // ------------------------------------------------------------------ network monitor

    private readonly System.Windows.Threading.DispatcherTimer _networkTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private NetworkMonitor.Totals? _networkBefore;
    private DateTime _networkAt;

    private void NetworkToggle_Click(object sender, RoutedEventArgs e)
    {
        FoldToggle(NetworkToggle, NetworkBody, () =>
        {
            _networkBefore = NetworkMonitor.ReadTotals();
            _networkAt = DateTime.Now;
            RefreshNetwork();
            _networkTimer.Tick -= NetworkTick;
            _networkTimer.Tick += NetworkTick;
            _networkTimer.Start();
        });
        if (NetworkBody.Visibility != Visibility.Visible) _networkTimer.Stop();
    }

    private void NetworkTick(object? sender, EventArgs e)
    {
        if (NetworkBody.Visibility != Visibility.Visible || _mode != Mode.Expanded) { _networkTimer.Stop(); return; }
        RefreshNetwork();
    }

    private void RefreshNetwork()
    {
        var now = DateTime.Now;
        var totals = NetworkMonitor.ReadTotals();
        if (_networkBefore is { } before)
        {
            var (down, up) = NetworkMonitor.Speed(before, totals, (now - _networkAt).TotalSeconds);
            NetworkSummary.Text = L.F("↓ {0} · ↑ {1}", SpeedText(down), SpeedText(up));
        }
        _networkBefore = totals;
        _networkAt = now;

        NetworkList.Children.Clear();
        var programs = NetworkMonitor.Programs().Take(8).ToList();
        if (programs.Count == 0) NetworkList.Children.Add(ExtraNote(L.T("Открытых соединений сейчас нет.")));
        foreach (var p in programs)
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var count = new TextBlock
            {
                Text = L.F("{0} соедин.", p.Connections), Style = (Style)FindResource("Muted"), FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(count, Dock.Right);
            row.Children.Add(count);
            row.Children.Add(new TextBlock { Text = p.Name, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis });
            NetworkList.Children.Add(row);
        }
        Remeasure();
    }

    private static string SpeedText(double bytesPerSecond) => bytesPerSecond switch
    {
        >= 1 << 20 => $"{bytesPerSecond / (1 << 20):0.0} МБ/с",
        >= 1 << 10 => $"{bytesPerSecond / (1 << 10):0} КБ/с",
        _ => $"{bytesPerSecond:0} Б/с",
    };

    // ------------------------------------------------------------------ disk cleanup

    private void DiskToggle_Click(object sender, RoutedEventArgs e) =>
        FoldToggle(DiskToggle, DiskBody, () => _ = LoadDiskAsync());

    private async Task LoadDiskAsync()
    {
        DiskList.Children.Clear();
        DiskList.Children.Add(ExtraNote(L.T("Ищу большие файлы…")));
        Remeasure();
        var files = await Task.Run(() => DiskScan.Biggest(DiskScan.UserFolders(), 100L << 20));
        DiskList.Children.Clear();
        if (files.Count == 0)
            DiskList.Children.Add(ExtraNote(L.T("Больших файлов (от 100 МБ) в ваших папках не нашлось.")));
        foreach (var f in files)
        {
            var file = f;
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var del = new Button
            {
                Style = (Style)FindResource("ToolChip"), Content = L.T("В Корзину"),
                Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            del.Click += (_, _) =>
            {
                if (MessageBox.Show(this,
                        L.F("Отправить в Корзину?\n{0}\n{1}", file.Path, DiskScan.SizeText(file.Size)),
                        "Lagoon", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                    return;
                if (DiskScan.Recycle(file.Path)) { DiskList.Children.Remove(row); Remeasure(); }
                else ShowToast("\uE783", L.T("Не удалось удалить"), Path.GetFileName(file.Path));
            };
            DockPanel.SetDock(del, Dock.Right);
            row.Children.Add(del);
            var size = new TextBlock
            {
                Text = DiskScan.SizeText(f.Size), Style = (Style)FindResource("Muted"), FontSize = 11.5,
                Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(size, Dock.Right);
            row.Children.Add(size);
            var texts = new StackPanel();
            texts.Children.Add(new TextBlock { Text = Path.GetFileName(f.Path), FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis });
            texts.Children.Add(new TextBlock
            {
                Text = Path.GetDirectoryName(f.Path) ?? "", Style = (Style)FindResource("Muted"), FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            row.Children.Add(texts);
            DiskList.Children.Add(row);
        }
        Remeasure();
    }
}
