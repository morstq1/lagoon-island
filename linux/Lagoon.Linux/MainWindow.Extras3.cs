using System.IO;
using System.Windows;
using System.Windows.Controls;
using Lagoon.Services;

namespace Lagoon;

/// <summary>Reading mode, backup reminder, saved Wi-Fi passwords (System tab tiles).</summary>
public partial class MainWindow
{
    private ReadingMode? _reading;

    private void ToggleReadingMode()
    {
        _reading ??= new ReadingMode(_hwnd);
        _reading.Dim = _settings.ReadingDim;
        _reading.Toggle();
        if (ReadingToggleButton != null)
            ReadingToggleButton.Content = _reading.IsOn ? L.T("Режим чтения: вкл") : L.T("Режим чтения");
        ShowToast("\uE736", L.T("Режим чтения"),
            _reading.IsOn
                ? L.T("Всё, кроме активного окна, затемнено. Ещё раз Ctrl+Alt+J — выключить.")
                : L.T("Выключен."));
    }

    private void ReadingToggle_Click(object sender, RoutedEventArgs e) => ToggleReadingMode();

    private void ReadingDim_Changed(object sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_settings == null) return;
        _settings.ReadingDim = e.NewValue;
        if (_reading != null) { _reading.Dim = e.NewValue; _reading.RefreshDim(); }
    }

    private void LockNow_Click(object sender, RoutedEventArgs e) => _ = LockIslandAsync();

    private void LockOnce_Click(object sender, RoutedEventArgs e) => _ = LockIslandAsync(forceAsk: true);

    private void ForgetLock_Click(object sender, RoutedEventArgs e)
    {
        ForgetLockCode();
        ShowToast("\uE72E", L.T("Экран блокировки"), L.T("Сохранённый код забыт — в следующий раз остров спросит новый."));
    }

    // ------------------------------------------------------------------ backup

    private void RenderBackupTile()
    {
        if (BackupStatus == null) return;
        ReadingDimSlider.Value = _settings.ReadingDim;
        var last = BackupReminder.ParseLast(_settings.BackupLast);
        string folders = _settings.BackupFolders.Count == 0
            ? L.T("Папки не выбраны.")
            : L.F("Папки: {0}", string.Join(", ", _settings.BackupFolders.Select(System.IO.Path.GetFileName)));
        string dest = _settings.BackupDest.Length == 0 ? L.T("Место копии не выбрано.") : L.F("Копия в: {0}", _settings.BackupDest);
        string when = last == null
            ? L.T("Копии ещё не было.")
            : L.F("Последняя копия: {0} дн. назад, напоминание каждые {1} дн.",
                BackupReminder.DaysSince(last, DateTime.Now), _settings.BackupPeriodDays);
        BackupStatus.Text = folders + "\n" + dest + "\n" + when;
    }

    /// <summary>Called on launch: a calm reminder when the copy is overdue, never a silent copy.</summary>
    private void CheckBackupReminder()
    {
        if (_settings.BackupFolders.Count == 0 || _settings.BackupDest.Length == 0) return;
        var last = BackupReminder.ParseLast(_settings.BackupLast);
        if (!BackupReminder.IsDue(last, _settings.BackupPeriodDays, DateTime.Now)) return;
        ShowToast("\uE8B7", L.T("Напоминание о бэкапе"),
            last == null
                ? L.T("Копии выбранных папок ещё не было. Система → «Сделать копию сейчас».")
                : L.F("Последняя копия была {0} дн. назад. Система → «Сделать копию сейчас».",
                    BackupReminder.DaysSince(last, DateTime.Now)),
            () => OpenTab(TabSystem), ms: 9000);
    }

    private async void BackupAddFolder_Click(object sender, RoutedEventArgs e)
    {
        var picked = await StorageProvider.OpenFolderPickerAsync(new Avalonia.Platform.Storage.FolderPickerOpenOptions
        { Title = L.T("Папка для бэкапа"), AllowMultiple = false });
        string? path = picked.FirstOrDefault() is { } f ? Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(f) : null;
        if (path == null) return;
        if (!_settings.BackupFolders.Contains(path)) _settings.BackupFolders.Add(path);
        _settings.Save();
        RenderBackupTile();
        Remeasure();
    }

    private async void BackupDest_Click(object sender, RoutedEventArgs e)
    {
        var picked = await StorageProvider.OpenFolderPickerAsync(new Avalonia.Platform.Storage.FolderPickerOpenOptions
        { Title = L.T("Куда складывать копии"), AllowMultiple = false });
        string? path = picked.FirstOrDefault() is { } f ? Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(f) : null;
        if (path == null) return;
        _settings.BackupDest = path;
        _settings.Save();
        RenderBackupTile();
        Remeasure();
    }

    private void BackupPeriod_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && int.TryParse(tag, out int days))
        {
            _settings.BackupPeriodDays = days;
            _settings.Save();
            RenderBackupTile();
        }
    }

    private async void BackupNow_Click(object sender, RoutedEventArgs e)
    {
        if (_settings.BackupFolders.Count == 0 || _settings.BackupDest.Length == 0)
        {
            ShowToast("\uE7BA", L.T("Бэкап"), L.T("Сначала выберите папки и куда копировать."));
            return;
        }
        BackupProgress.IsVisible = true;
        BackupProgress.Text = L.T("Копирую…");
        Remeasure();
        try
        {
            var (files, bytes, target) = await Task.Run(() => BackupReminder.CopyAsync(
                _settings.BackupFolders, _settings.BackupDest,
                (done, total) => Dispatcher.UIThread.BeginInvoke(() =>
                    BackupProgress.Text = L.F("Копирую: {0} из {1} файлов…", done, total))));
            _settings.BackupLast = DateTime.Now.ToString("o");
            _settings.Save();
            BackupProgress.Text = L.F("Готово: {0} файлов, {1:0.0} МБ → {2}", files, bytes / 1048576.0, target);
            RenderBackupTile();
        }
        catch (Exception ex)
        {
            BackupProgress.Text = L.F("Не получилось: {0}", ex.Message);
        }
        Remeasure();
    }

    // ------------------------------------------------------------------ saved Wi-Fi

    private async void WifiProfilesShow_Click(object sender, RoutedEventArgs e)
    {
        WifiProfilesList.Children.Clear();
        WifiProfilesList.Children.Add(new TextBlock { Text = L.T("Смотрю сохранённые сети…"), FontSize = 12 });
        Remeasure();
        try
        {
            var names = await WifiProfiles.ListAsync();
            WifiProfilesList.Children.Clear();
            if (names.Count == 0)
                WifiProfilesList.Children.Add(new TextBlock
                {
                    Text = L.T("Сохранённых сетей не нашлось (или Windows не отдала список)."),
                    FontSize = 12, TextWrapping = TextWrapping.Wrap,
                });
            foreach (string name in names) WifiProfilesList.Children.Add(WifiProfileRow(name));
        }
        catch (Exception ex)
        {
            WifiProfilesList.Children.Clear();
            WifiProfilesList.Children.Add(new TextBlock
            {
                Text = L.F("Windows не отдала список сетей: {0}", ex.Message),
                FontSize = 12, TextWrapping = TextWrapping.Wrap,
            });
        }
        Remeasure();
    }

    private FrameworkElement WifiProfileRow(string ssid)
    {
        var grid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var label = new TextBlock { Text = ssid, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(label);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var show = Ghost(L.T("Пароль"));
        show.Margin = new Thickness(0, 0, 6, 0);
        var copy = Ghost(L.T("Копировать"));
        copy.Margin = new Thickness(0, 0, 6, 0);
        var qr = Ghost(L.T("QR гостям"));
        buttons.Children.Add(show);
        buttons.Children.Add(copy);
        buttons.Children.Add(qr);
        Grid.SetColumn(buttons, 1);
        grid.Children.Add(buttons);

        async Task<string?> Key()
        {
            try
            {
                var (key, _) = await WifiProfiles.KeyAsync(ssid);
                if (key == null)
                    ShowToast("\uE7BA", L.T("Пароли Wi-Fi"),
                        L.F("Для «{0}» пароль не сохранён или Windows отказала — попробуйте от имени администратора.", ssid));
                return key;
            }
            catch (Exception ex)
            {
                ShowToast("\uE7BA", L.T("Пароли Wi-Fi"), L.F("Windows отказала: {0}", ex.Message));
                return null;
            }
        }
        show.Click += async (_, _) =>
        {
            if (await Key() is { } key) label.Text = ssid + "  ·  " + key;
        };
        copy.Click += async (_, _) =>
        {
            if (await Key() is { } key)
            {
                System.Windows.Clipboard.SetText(key);
                ShowToast("\uE73E", L.T("Пароли Wi-Fi"), L.F("Пароль от «{0}» скопирован.", ssid));
            }
        };
        qr.Click += async (_, _) =>
        {
            try
            {
                var (key, security) = await WifiProfiles.KeyAsync(ssid);
                WifiSsidBox.Text = ssid;
                WifiPassBox.Text = key ?? "";
                WifiWpa.IsChecked = security == "WPA";
                WifiWep.IsChecked = security == "WEP";
                WifiOpen.IsChecked = security == "nopass";
                OpenTab(TabFiles);
                BuildWifiQr();
            }
            catch (Exception ex)
            {
                ShowToast("\uE7BA", L.T("Пароли Wi-Fi"), L.F("Windows отказала: {0}", ex.Message));
            }
        };
        return grid;
    }
}
