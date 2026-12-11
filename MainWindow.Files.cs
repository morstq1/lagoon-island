using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Lagoon.Services;
using Microsoft.Win32;

namespace Lagoon;

/// <summary>
/// "Files to the phone": a Wi-Fi page the phone opens by QR code, and the user's own
/// Telegram bot. One switch runs both; while it is off nothing listens and nothing polls.
/// The switch is remembered, because the island folds away when the mouse leaves —
/// a transfer must not die with the panel. The QR link carries a fresh one-time token
/// on every start, so an old screenshot of the code is useless after a restart.
/// </summary>
public partial class MainWindow
{
    private PhoneFileServer? _phoneServer;
    private TelegramFiles.Client? _tgClient;
    private TelegramFiles.Poller? _tgPoller;
    private TelegramFiles.TgUpdate? _tgPending;      // a chat that wrote /start and waits for a yes
    private string _tgBotName = "";
    private string _tgError = "";
    private bool _filesReady;

    /// <summary>Where files from the phone land: the chosen folder, else Downloads\Lagoon.</summary>
    private string FilesReceiveFolder => _settings.FilesReceiveFolder.Length > 0
        ? _settings.FilesReceiveFolder
        : Path.Combine(DownloadWatcher.DownloadsFolder(), "Lagoon");

    private void InitFiles()
    {
        _filesReady = true;
        ApplyPhoneFiles();
        RenderFilesPage();
    }

    private void ShutdownFiles()
    {
        _phoneServer?.Stop();
        _tgPoller?.Stop();
    }

    /// <summary>Start or stop the Wi-Fi server and the Telegram reader to match the settings.</summary>
    private void ApplyPhoneFiles()
    {
        if (!_filesReady) return;
        if (_settings.PhoneFilesEnabled)
        {
            if (_phoneServer == null)
            {
                _phoneServer = new PhoneFileServer(FilesReceiveFolder, PhonePageTexts());
                _phoneServer.FileReceived += path => Dispatcher.BeginInvoke(() =>
                    ShowToast("\uE8B7", L.T("Файл с телефона"), Path.GetFileName(path),
                        () => OpenInExplorer(path), ms: 5000));
                _phoneServer.Failed += msg => Log.Write("phone files: " + msg);
                try { _phoneServer.Start(); }
                catch (Exception ex)
                {
                    Log.Write("phone files: server did not start: " + ex.Message);
                    _phoneServer = null;
                    ShowToast("", L.T("Не получилось"), L.T("Не удалось открыть раздачу по Wi-Fi на этом компьютере."));
                }
            }
            StartTelegramPoller();
        }
        else
        {
            _phoneServer?.Stop();
            _phoneServer = null;
            _tgPoller?.Stop();
            _tgPoller = null;
            _tgPending = null;
        }
        RenderFilesPage();
        RefreshFilesSettings();
    }

    private PhoneFileServer.PageTexts PhonePageTexts() => new(
        Title: L.T("Файлы · Lagoon"),
        FromPc: L.T("С компьютера"),
        NothingShared: L.T("Компьютер пока ничего не раздаёт. Добавьте файлы на острове, во вкладке «Файлы»."),
        ToPc: L.T("На компьютер"),
        Choose: L.T("Выбрать файлы"),
        Send: L.T("Отправить"),
        DoneFormat: L.T("Готово: принято файлов — {0}. Они уже на компьютере."),
        Hint: L.T("Телефон и компьютер должны быть в одной сети Wi-Fi. Страница работает, пока на острове включена раздача."));

    private static void OpenInExplorer(string path) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            "explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });

    // ------------------------------------------------------------------ the page

    private void RenderFilesPage()
    {
        if (!_filesReady) return;
        PhoneFilesSwitch.IsChecked = _settings.PhoneFilesEnabled;

        var server = _phoneServer;
        var lan = server is { IsRunning: true } ? PhoneFileServer.LanAddress() : null;
        if (server is { IsRunning: true } && lan != null)
        {
            var url = server.UrlFor(lan);
            FilesQrImage.Source = TextTools.QrCode(url);
            FilesQrFrame.Visibility = Visibility.Visible;
            FilesWifiStatus.Text = L.T("Наведите камеру телефона на код — откроется страница: скачать файлы с компьютера и отправить свои.");
            FilesWifiUrl.Text = url;
        }
        else
        {
            FilesQrFrame.Visibility = Visibility.Collapsed;
            FilesWifiUrl.Text = "";
            FilesWifiStatus.Text = !_settings.PhoneFilesEnabled
                ? L.T("Включите — остров покажет QR-код, по которому телефон откроет страницу обмена файлами. Телефон и компьютер должны быть в одной сети Wi-Fi.")
                : L.T("Компьютер не нашёл домашнюю сеть. Подключите его к Wi-Fi или кабелю и включите раздачу заново.");
        }

        FilesSharedList.Children.Clear();
        var shared = server?.SharedFiles ?? [];
        FilesSharedEmpty.Visibility = shared.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var file in shared)
            FilesSharedList.Children.Add(SharedRow(file));

        FilesTgStatus.Text = TelegramStatusText();
        FilesTgPending.Visibility = _tgPending != null ? Visibility.Visible : Visibility.Collapsed;
        if (_tgPending is { } pending)
            FilesTgPendingText.Text = L.F("Боту написал чат: {0}. Привязать его? Только из него остров будет принимать файлы, и только в него отправлять.",
                pending.Username != null ? $"{pending.ChatName} (@{pending.Username})" : pending.ChatName);
        Remeasure();
    }

    private UIElement SharedRow(PhoneFileServer.Shared file)
    {
        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
        var remove = new Button
        {
            Style = (Style)FindResource("GhostPill"), Content = "\uE711",
            FontFamily = (System.Windows.Media.FontFamily)FindResource("IconFont"),
            Padding = new Thickness(8, 4, 8, 4), ToolTip = L.T("Убрать из раздачи"),
        };
        remove.Click += (_, _) => { _phoneServer?.Unshare(file.Id); RenderFilesPage(); };
        DockPanel.SetDock(remove, Dock.Right);
        row.Children.Add(remove);

        bool tooBig = !TelegramFiles.CanSend(file.Size);
        var send = new Button
        {
            Style = (Style)FindResource("ToolChip"), Content = L.T("В Telegram"),
            Padding = new Thickness(11, 5, 11, 5), Margin = new Thickness(8, 0, 8, 0),
            IsEnabled = !tooBig,
            ToolTip = tooBig ? L.T("Больше 50 МБ: Telegram через бота такие не принимает, отдайте по Wi-Fi") : null,
        };
        send.Click += async (_, _) => await SendToTelegramAsync(file.Path, send);
        DockPanel.SetDock(send, Dock.Right);
        row.Children.Add(send);

        var texts = new StackPanel();
        texts.Children.Add(new TextBlock
        {
            Text = file.Name, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis,
        });
        texts.Children.Add(new TextBlock
        {
            Style = (Style)FindResource("Muted"), FontSize = 11,
            Text = DownloadWatcher.FormatBytes(file.Size)
                   + (tooBig ? " · " + L.T("больше 50 МБ: в Telegram не уйдёт, только по Wi-Fi") : ""),
        });
        row.Children.Add(texts);
        return row;
    }

    private string TelegramStatusText()
    {
        if (_settings.TelegramBotToken.Length == 0)
            return L.T("Бот не подключён. Создайте своего бота у @BotFather и вставьте его токен: Настройки → Файлы.");
        if (_tgError.Length > 0) return _tgError;
        if (_settings.TelegramChatId == 0)
            return _tgBotName.Length > 0
                ? L.F("Бот {0} на связи. Напишите ему /start с телефона — остров попросит подтвердить привязку.", _tgBotName)
                : L.T("Напишите боту /start с телефона — остров попросит подтвердить привязку.");
        return L.F("Привязан чат: {0}. Файлы из него падают в папку приёма сами.", _settings.TelegramChatName);
    }

    private void PhoneFilesSwitch_Click(object sender, RoutedEventArgs e)
    {
        _settings.PhoneFilesEnabled = PhoneFilesSwitch.IsChecked == true;
        _settings.Save();
        ApplyPhoneFiles();
    }

    private void FilesAdd_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Multiselect = true, Title = L.T("Файлы для телефона") };
        if (dialog.ShowDialog(this) == true) AddSharedFiles(dialog.FileNames);
    }

    /// <summary>Put files on the phone page (the server must be running to hold the list).</summary>
    private void AddSharedFiles(IEnumerable<string> paths)
    {
        if (!_settings.PhoneFilesEnabled)
        {
            _settings.PhoneFilesEnabled = true;
            _settings.Save();
            ApplyPhoneFiles();
        }
        int added = _phoneServer?.Share(paths) ?? 0;
        if (added == 0)
            ShowToast("", L.T("Не получилось"), L.T("Раздавать можно только файлы, не папки."));
        RenderFilesPage();
    }

    /// <summary>From the drop zone's "На телефон": share the files and open this page with the QR code.</summary>
    private void ShareDroppedToPhone(string[] files)
    {
        AddSharedFiles(files);
        _dropped = [];
        TabFiles.IsChecked = true;
        SetMode(Mode.Expanded);
        OnPageShown();
    }

    private void FilesPage_DragEnter(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void FilesPage_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            e.Handled = true;
            AddSharedFiles(files);
        }
    }

    private void FilesFolderOpen_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(FilesReceiveFolder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                "explorer.exe", $"\"{FilesReceiveFolder}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { ShowToast("", L.T("Не получилось"), ex.Message); }
    }

    private void FilesFolderPick_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = L.T("Папка для файлов с телефона") };
        if (dialog.ShowDialog(this) != true) return;
        _settings.FilesReceiveFolder = dialog.FolderName;
        _settings.Save();
        // the running server keeps the old folder: restart it, keeping the shared list
        if (_phoneServer is { } old)
        {
            var paths = old.SharedFiles.Select(s => s.Path).ToList();
            old.Stop();
            _phoneServer = null;
            ApplyPhoneFiles();
            _phoneServer?.Share(paths);
        }
        RenderFilesPage();
        RefreshFilesSettings();
    }

    // ------------------------------------------------------------------ Telegram

    private void StartTelegramPoller()
    {
        var token = _settings.TelegramBotToken;
        if (token.Length == 0 || _tgPoller != null) return;
        _tgClient = new TelegramFiles.Client(token);
        var poller = new TelegramFiles.Poller(_tgClient, _settings.TelegramChatId, _settings.TelegramUpdateOffset);
        _tgPoller = poller;
        poller.StartSeen += update => Dispatcher.BeginInvoke(() =>
        {
            _tgPending = update;
            RenderFilesPage();
            if (TabFiles.IsChecked != true || _mode != Mode.Expanded)
                ShowToast("\uE8BD", L.T("Telegram: чат просит привязку"),
                    L.F("{0} написал боту /start. Подтвердите во вкладке «Файлы», если это вы.", update.ChatName),
                    () => { TabFiles.IsChecked = true; Expand(); }, ms: 8000);
        });
        poller.FileSeen += async update =>
        {
            if (update.File is not { } file || _tgClient is not { } client) return;
            try
            {
                var saved = await client.DownloadAsync(file, FilesReceiveFolder, CancellationToken.None);
                _ = Dispatcher.BeginInvoke(() => ShowToast("\uE8BD", L.T("Файл из Telegram"),
                    Path.GetFileName(saved), () => OpenInExplorer(saved), ms: 5000));
            }
            catch (Exception ex)
            {
                _ = Dispatcher.BeginInvoke(() =>
                    ShowToast("", L.T("Не получилось"), L.T(ex.Message)));
            }
        };
        poller.Failed += msg => Dispatcher.BeginInvoke(() =>
        {
            _tgError = L.T(msg);
            RenderFilesPage();
            RefreshFilesSettings();
        });
        poller.OffsetMoved += offset =>
        {
            _settings.TelegramUpdateOffset = offset;
            _settings.SaveSoon();
        };
        poller.Start();
        _ = CheckBotAsync(_tgClient);
    }

    /// <summary>Ask Telegram who the bot is: proves the token works and gives the status line a name.</summary>
    private async Task CheckBotAsync(TelegramFiles.Client client)
    {
        try
        {
            var name = await client.BotNameAsync(CancellationToken.None);
            await Dispatcher.InvokeAsync(() =>
            {
                if (_tgClient != client) return;   // the token changed under us
                _tgBotName = name;
                _tgError = "";
                RenderFilesPage();
                RefreshFilesSettings();
            });
        }
        catch (TelegramFiles.TgException ex)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                if (_tgClient != client) return;
                _tgError = L.T(ex.Message);
                RenderFilesPage();
                RefreshFilesSettings();
            });
        }
    }

    private void RestartTelegram()
    {
        _tgPoller?.Stop();
        _tgPoller = null;
        _tgClient = null;
        _tgBotName = "";
        _tgError = "";
        _tgPending = null;
        ApplyPhoneFiles();
    }

    private void FilesTgConfirm_Click(object sender, RoutedEventArgs e)
    {
        if (_tgPending is not { } pending) return;
        _settings.TelegramChatId = pending.ChatId;
        _settings.TelegramChatName = pending.Username != null
            ? $"{pending.ChatName} (@{pending.Username})" : pending.ChatName;
        _settings.Save();
        if (_tgPoller != null) _tgPoller.BoundChatId = pending.ChatId;
        _tgPending = null;
        ShowToast("\uE73E", L.T("Чат привязан"), _settings.TelegramChatName);
        RenderFilesPage();
        RefreshFilesSettings();
    }

    private void FilesTgReject_Click(object sender, RoutedEventArgs e)
    {
        _tgPending = null;
        RenderFilesPage();
    }

    private async Task SendToTelegramAsync(string path, Button button)
    {
        if (_settings.TelegramBotToken.Length == 0 || _settings.TelegramChatId == 0)
        {
            ShowToast("", L.T("Telegram ещё не привязан"),
                L.T("Вставьте токен бота в Настройки → Файлы и напишите боту /start."));
            return;
        }
        if (!File.Exists(path)) { RenderFilesPage(); return; }
        var size = new FileInfo(path).Length;
        if (!TelegramFiles.CanSend(size))
        {
            ShowToast("", L.T("Файл больше 50 МБ"),
                L.T("Telegram через бота такие не принимает. Отдайте его по Wi-Fi — QR-код выше."));
            return;
        }
        button.IsEnabled = false;
        try
        {
            _tgClient ??= new TelegramFiles.Client(_settings.TelegramBotToken);
            await _tgClient.SendDocumentAsync(_settings.TelegramChatId, path, CancellationToken.None);
            ShowToast("\uE73E", L.T("Отправлено в Telegram"), Path.GetFileName(path));
        }
        catch (Exception ex)
        {
            ShowToast("", L.T("Не получилось"), L.T(ex.Message));
        }
        finally { button.IsEnabled = true; }
    }

    // ------------------------------------------------------------------ settings section

    /// <summary>The token box and status in Settings → Файлы. The saved token is never shown back.</summary>
    private void RefreshFilesSettings()
    {
        if (!_filesReady) return;
        FilesFolderText.Text = FilesReceiveFolder;
        TgUnbindButton.Visibility = _settings.TelegramChatId != 0 ? Visibility.Visible : Visibility.Collapsed;
        TgSettingsStatus.Text = _settings.TelegramBotToken.Length == 0
            ? L.T("Токен ещё не вставлен.")
            : _tgError.Length > 0 ? _tgError
            : _settings.TelegramChatId != 0
                ? L.F("Токен сохранён. Привязан чат: {0}.", _settings.TelegramChatName)
                : _tgBotName.Length > 0
                    ? L.F("Токен сохранён, бот {0} на связи. Напишите ему /start и подтвердите привязку во вкладке «Файлы».", _tgBotName)
                    : L.T("Токен сохранён. Включите «Файлы на телефон» во вкладке «Файлы» и напишите боту /start.");
    }

    private static readonly Regex BotTokenShape = new(@"^\d{5,}:[A-Za-z0-9_-]{30,}$", RegexOptions.Compiled);

    private void TgTokenBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_settingsLoading) return;
        var token = TgTokenBox.Password.Trim().Trim('"', '\'').Trim();
        // a half-typed token is not a token yet; the saved one stays until a whole new one arrives
        if (!BotTokenShape.IsMatch(token) || token == _settings.TelegramBotToken) return;
        _settings.TelegramBotToken = token;
        _settings.Save();
        TgTokenBox.Password = "";   // never keep showing it
        RestartTelegram();
        ShowToast("\uE73E", L.T("Токен бота сохранён"),
            L.T("Теперь напишите боту /start с телефона и подтвердите привязку во вкладке «Файлы»."));
    }

    private void TgTokenClear_Click(object sender, RoutedEventArgs e)
    {
        _settings.TelegramBotToken = "";
        _settings.TelegramChatId = 0;
        _settings.TelegramChatName = "";
        _settings.Save();
        TgTokenBox.Password = "";
        RestartTelegram();
    }

    private void TgUnbind_Click(object sender, RoutedEventArgs e)
    {
        _settings.TelegramChatId = 0;
        _settings.TelegramChatName = "";
        _settings.Save();
        if (_tgPoller != null) _tgPoller.BoundChatId = 0;
        RenderFilesPage();
        RefreshFilesSettings();
    }
}
