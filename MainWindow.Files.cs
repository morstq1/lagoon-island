using System.IO;
using System.Windows;
using System.Windows.Controls;
using Lagoon.Services;
using Microsoft.Win32;

namespace Lagoon;

/// <summary>
/// "Files to the phone": a Wi-Fi page the phone opens by QR code, and the shared
/// @LagoonFiles_bot relay. One switch runs both receivers; while it is off nothing
/// listens and nothing polls. The switch is remembered, because the island folds
/// away when the mouse leaves — a transfer must not die with the panel. The QR link
/// carries a fresh one-time token on every start, so an old screenshot of the code
/// is useless after a restart. Pairing with the bot works with the switch off too:
/// the code screen is how the user connects in the first place.
/// </summary>
public partial class MainWindow
{
    private PhoneFileServer? _phoneServer;
    private LagoonFiles.Client? _lfClient;
    private LagoonFiles.Poller? _lfPoller;
    private string _lfError = "";
    private LagoonFiles.PairStart? _lfPairing;       // a code on screen, waiting for the bot
    private CancellationTokenSource? _lfPairPoll;
    private bool _lfBusy;                            // a connect/unlink call is in flight
    private bool _filesReady;
    private CancellationTokenSource? _lfStatusCheck;

    /// <summary>Where files from the phone land: the chosen folder, else Downloads\Lagoon.</summary>
    private string FilesReceiveFolder => _settings.FilesReceiveFolder.Length > 0
        ? _settings.FilesReceiveFolder
        : Path.Combine(DownloadWatcher.DownloadsFolder(), "Lagoon");

    private void InitFiles()
    {
        _filesReady = true;
        ApplyPhoneFiles();
        RenderFilesPage();
        // a pairing made earlier may have been undone from the bot while the
        // island was off: ask once, so the status line does not lie
        if (_settings.LagoonFilesPaired) _ = RefreshLagoonFilesStatusAsync();
    }

    private void ShutdownFiles()
    {
        _phoneServer?.Stop();
        _lfPoller?.Stop();
        _lfPairPoll?.Cancel();
        _lfStatusCheck?.Cancel();
    }

    /// <summary>Start or stop the Wi-Fi server and the Lagoon Files reader to match the settings.</summary>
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
            StartLagoonFilesPoller();
        }
        else
        {
            _phoneServer?.Stop();
            _phoneServer = null;
            _lfPoller?.Stop();
            _lfPoller = null;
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

        RenderLagoonFiles();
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

        bool tooBig = !LagoonFiles.CanSend(file.Size);
        var send = new Button
        {
            Style = (Style)FindResource("ToolChip"), Content = L.T("В Telegram"),
            Padding = new Thickness(11, 5, 11, 5), Margin = new Thickness(8, 0, 8, 0),
            IsEnabled = !tooBig,
            ToolTip = tooBig ? L.T("Больше 500 МБ: такой файл не пройдёт, отдайте по Wi-Fi")
                : LagoonFiles.IsBig(file.Size) ? L.T("Больше 50 МБ: бот пришлёт ссылку на скачивание") : null,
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
                   + (tooBig ? " · " + L.T("больше 500 МБ: не пройдёт, только по Wi-Fi")
                      : LagoonFiles.IsBig(file.Size) ? " · " + L.T("больше 50 МБ: бот пришлёт ссылку") : ""),
        });
        row.Children.Add(texts);
        return row;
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

    // ------------------------------------------------------------------ Lagoon Files (shared bot)

    /// <summary>The relay client, built once the computer has an identity; addresses are read live.</summary>
    private LagoonFiles.Client LagoonFilesClient()
    {
        if (_settings.EnsureLagoonFilesIdentity()) _settings.Save();
        return _lfClient ??= new LagoonFiles.Client(
            _settings.LagoonFilesComputerId, _settings.LagoonFilesSecret,
            () => LagoonFiles.CandidateUrls(_settings.LagoonFilesServerUrls),
            url =>
            {
                // every answer carries the server's current address: remember it
                var remembered = LagoonFiles.RememberServerUrl(_settings.LagoonFilesServerUrls, url);
                if (remembered.SequenceEqual(_settings.LagoonFilesServerUrls)) return;
                _settings.LagoonFilesServerUrls = remembered;
                _settings.SaveSoon();
                Dispatcher.BeginInvoke(RefreshFilesSettings);
            });
    }

    private string LagoonFilesStatusText()
    {
        if (_lfError.Length > 0) return _lfError;
        if (LagoonFiles.CandidateUrls(_settings.LagoonFilesServerUrls).Count == 0)
            return L.T("Сервер файлов недоступен. Укажите адрес в Настройки → Файлы.");
        if (_lfPairing != null) return L.T("Жду привязку…");
        if (_settings.LagoonFilesPaired)
            return L.F("Привязан: {0}. Файлы из чата с @LagoonFiles_bot падают в папку приёма сами, пока включено «Файлы на телефон».",
                _settings.LagoonFilesPairedName.Length > 0 ? _settings.LagoonFilesPairedName : "@LagoonFiles_bot");
        return L.T("Не привязан. Нажмите «Подключить Lagoon Files» — остров покажет код и QR для бота @LagoonFiles_bot.");
    }

    /// <summary>The Telegram tile on the Files page and its twin in Settings → Файлы.</summary>
    private void RenderLagoonFiles()
    {
        if (!_filesReady) return;
        bool paired = _settings.LagoonFilesPaired;
        bool pairing = _lfPairing != null;

        FilesLfStatus.Text = LagoonFilesStatusText();
        FilesLfConnect.Visibility = !paired && !pairing ? Visibility.Visible : Visibility.Collapsed;
        FilesLfConnect.IsEnabled = !_lfBusy;
        FilesLfUnlink.Visibility = paired && !pairing ? Visibility.Visible : Visibility.Collapsed;
        FilesLfUnlink.IsEnabled = !_lfBusy;
        FilesLfPairing.Visibility = pairing ? Visibility.Visible : Visibility.Collapsed;
        if (_lfPairing is { } pair)
        {
            FilesLfPairQr.Source = TextTools.QrCode(pair.BotUrl);
            FilesLfPairCode.Text = L.F("Код привязки: {0}", pair.Code);
            FilesLfCopyCode.Content = L.T("Копировать код");
        }
        RefreshFilesSettings();
    }

    private async void LfConnect_Click(object sender, RoutedEventArgs e)
    {
        if (_lfBusy || _lfPairing != null) return;
        _lfBusy = true;
        _lfError = "";
        RenderLagoonFiles();
        try
        {
            var pair = await LagoonFilesClient().PairStartAsync(Environment.MachineName, CancellationToken.None);
            _lfPairing = pair;
            _lfPairPoll?.Cancel();
            _lfPairPoll = new CancellationTokenSource();
            _ = PollPairingAsync(pair, _lfPairPoll.Token);
            // the code screen lives on the Files page: take the user there
            TabFiles.IsChecked = true;
            SetMode(Mode.Expanded);
            OnPageShown();
        }
        catch (Exception ex)
        {
            _lfError = L.T(ex.Message);
            ShowToast("", L.T("Не получилось"), _lfError);
        }
        finally
        {
            _lfBusy = false;
            RenderFilesPage();
        }
    }

    /// <summary>While the code is on screen: ask the relay every ~2 s whether the bot bound the chat.</summary>
    private async Task PollPairingAsync(LagoonFiles.PairStart pair, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow.AddSeconds(Math.Max(30, pair.ExpiresInSeconds));
        try
        {
            while (!ct.IsCancellationRequested && DateTime.UtcNow < deadline)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
                LagoonFiles.PairStatus status;
                try { status = await LagoonFilesClient().PairStatusAsync(ct); }
                catch (OperationCanceledException) { throw; }
                catch { continue; }   // a hiccup while waiting is not a verdict
                if (!status.Paired) continue;
                await Dispatcher.InvokeAsync(() =>
                {
                    _lfPairing = null;
                    _lfError = "";
                    _settings.LagoonFilesPaired = true;
                    _settings.LagoonFilesPairedName = PairedDisplayName(status.TgName);
                    _settings.Save();
                    ShowToast("\uE73E", L.T("Lagoon Files подключён"), _settings.LagoonFilesPairedName);
                    if (_settings.PhoneFilesEnabled) StartLagoonFilesPoller();
                    RenderFilesPage();
                });
                return;
            }
            if (!ct.IsCancellationRequested)
                await Dispatcher.InvokeAsync(() =>
                {
                    _lfPairing = null;
                    _lfError = L.T("Код привязки истёк. Нажмите «Подключить Lagoon Files» ещё раз.");
                    RenderFilesPage();
                });
        }
        catch (OperationCanceledException) { /* cancelled or replaced by a new code */ }
    }

    private static string PairedDisplayName(string? tgName)
    {
        var name = (tgName ?? "").Trim();
        if (name.Length == 0) return "@LagoonFiles_bot";
        // the relay sends a username or a plain name; only a username gets the @
        return !name.Contains(' ') && !name.StartsWith('@') ? "@" + name : name;
    }

    private void LfPairCancel_Click(object sender, RoutedEventArgs e)
    {
        _lfPairPoll?.Cancel();
        _lfPairing = null;
        RenderFilesPage();
    }

    private void LfOpenBot_Click(object sender, RoutedEventArgs e)
    {
        if (_lfPairing is not { } pair) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(pair.BotUrl)
                { UseShellExecute = true });
        }
        catch (Exception ex) { ShowToast("", L.T("Не получилось"), ex.Message); }
    }

    private async void LfCopyCode_Click(object sender, RoutedEventArgs e)
    {
        if (_lfPairing is not { } pair) return;
        try { Clipboard.SetText(pair.Code); }
        catch (Exception ex) { ShowToast("", L.T("Не получилось"), ex.Message); return; }
        FilesLfCopyCode.Content = L.T("Скопировано");
        await Task.Delay(TimeSpan.FromSeconds(1.5));
        // the code may have been replaced or pairing finished meanwhile
        if (_lfPairing?.Code == pair.Code)
            FilesLfCopyCode.Content = L.T("Копировать код");
    }

    private async void LfUnlink_Click(object sender, RoutedEventArgs e)
    {
        if (_lfBusy) return;
        _lfBusy = true;
        RenderLagoonFiles();
        try
        {
            await LagoonFilesClient().UnlinkAsync(CancellationToken.None);
            _settings.LagoonFilesPaired = false;
            _settings.LagoonFilesPairedName = "";
            _settings.Save();
            _lfPoller?.Stop();
            _lfPoller = null;
            _lfError = "";
            ShowToast("\uE73E", L.T("Компьютер отвязан от Lagoon Files"), null);
        }
        catch (Exception ex)
        {
            _lfError = L.T(ex.Message);
            ShowToast("", L.T("Не получилось"), _lfError);
        }
        finally
        {
            _lfBusy = false;
            RenderFilesPage();
        }
    }

    /// <summary>One status ask: refresh the cached pairing (and the server address) from the relay.</summary>
    private async Task RefreshLagoonFilesStatusAsync()
    {
        _lfStatusCheck?.Cancel();
        var check = new CancellationTokenSource();
        _lfStatusCheck = check;
        try
        {
            var status = await LagoonFilesClient().PairStatusAsync(check.Token);
            await Dispatcher.InvokeAsync(() =>
            {
                if (check.IsCancellationRequested) return;
                bool was = _settings.LagoonFilesPaired;
                _settings.LagoonFilesPaired = status.Paired;
                _settings.LagoonFilesPairedName = status.Paired ? PairedDisplayName(status.TgName) : "";
                if (was != status.Paired) _settings.Save();
                if (!status.Paired) { _lfPoller?.Stop(); _lfPoller = null; }
                _lfError = "";
                RenderFilesPage();
            });
        }
        catch (LagoonFiles.LagoonFilesException ex) when (ex.Code is "unauthorized")
        {
            // the relay does not know this identity any more: start pairing from scratch
            await Dispatcher.InvokeAsync(() =>
            {
                if (check.IsCancellationRequested) return;
                _settings.LagoonFilesPaired = false;
                _settings.LagoonFilesPairedName = "";
                _settings.Save();
                _lfPoller?.Stop();
                _lfPoller = null;
                RenderFilesPage();
            });
        }
        catch (OperationCanceledException) when (check.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!check.IsCancellationRequested)
            {
                _lfError = ex is LagoonFiles.LagoonFilesException ? L.T(ex.Message)
                    : L.T("Сервер файлов недоступен. Проверьте адрес в Настройки → Файлы.");
                RenderLagoonFiles();
            }
        }
        finally
        {
            if (ReferenceEquals(_lfStatusCheck, check)) _lfStatusCheck = null;
            check.Dispose();
        }
    }

    private void StartLagoonFilesPoller()
    {
        if (_lfPoller != null || !_settings.LagoonFilesPaired ||
            LagoonFiles.CandidateUrls(_settings.LagoonFilesServerUrls).Count == 0) return;
        var poller = new LagoonFiles.Poller(LagoonFilesClient(), () => FilesReceiveFolder);
        _lfPoller = poller;
        poller.FileReceived += path => Dispatcher.BeginInvoke(() =>
        {
            _lfError = "";
            // a lagoon-note / lagoon-clip .txt from the phone is taken in as text,
            // not left as a file in the receive folder
            if (PhoneSync.Classify(path) is var kind && kind != PhoneSync.Kind.None &&
                TryTakePhoneText(path, kind))
            {
                RenderFilesPage();
                return;
            }
            ShowToast("\uE8BD", L.T("Файл из Telegram"), Path.GetFileName(path),
                () => OpenInExplorer(path), ms: 5000);
            RenderFilesPage();
        });
        poller.Failed += msg => Dispatcher.BeginInvoke(() =>
        {
            if (!ReferenceEquals(_lfPoller, poller)) return;
            _lfError = L.T(msg);
            RenderLagoonFiles();
        });
        poller.Recovered += () => Dispatcher.BeginInvoke(() =>
        {
            if (!ReferenceEquals(_lfPoller, poller)) return;
            _lfError = "";
            RenderLagoonFiles();
        });
        poller.NotPaired += () => Dispatcher.BeginInvoke(() =>
        {
            if (!ReferenceEquals(_lfPoller, poller)) return;
            _lfPoller = null;
            _settings.LagoonFilesPaired = false;
            _settings.LagoonFilesPairedName = "";
            _settings.Save();
            RenderFilesPage();
        });
        poller.Start();
    }

    private async Task SendToTelegramAsync(string path, Button button)
    {
        if (!_settings.LagoonFilesPaired)
        {
            ShowToast("", L.T("Telegram ещё не привязан"),
                L.T("Подключите Lagoon Files во вкладке «Файлы» или в Настройки → Файлы — тогда файл уйдёт в ваш чат с ботом."));
            return;
        }
        if (!File.Exists(path)) { RenderFilesPage(); return; }
        var size = new FileInfo(path).Length;
        if (!LagoonFiles.CanSend(size))
        {
            ShowToast("", L.T("Файл больше 500 МБ"),
                L.T("Даже через сервер такой не пройдёт. Отдайте его по Wi-Fi — QR-код выше."));
            return;
        }
        button.IsEnabled = false;
        var caption = button.Content;
        var progress = new Progress<double>(done =>
            button.Content = L.F("Отправка… {0}%", (int)Math.Round(done * 100)));
        try
        {
            await LagoonFilesClient().SendFileAsync(path, progress, CancellationToken.None);
            _lfError = "";
            ShowToast("\uE73E", L.T("Отправлено в Telegram"), Path.GetFileName(path));
        }
        catch (LagoonFiles.LagoonFilesException ex) when (ex.Code is "not_paired" or "unauthorized")
        {
            _settings.LagoonFilesPaired = false;
            _settings.LagoonFilesPairedName = "";
            _settings.Save();
            _lfPoller?.Stop();
            _lfPoller = null;
            ShowToast("", L.T("Telegram ещё не привязан"),
                L.T("Подключите Lagoon Files во вкладке «Файлы» или в Настройки → Файлы — тогда файл уйдёт в ваш чат с ботом."));
            RenderFilesPage();
        }
        catch (Exception ex)
        {
            _lfError = L.T(ex.Message);
            ShowToast("", L.T("Не получилось"), _lfError);
            RenderLagoonFiles();
        }
        finally
        {
            button.Content = caption;
            button.IsEnabled = true;
        }
    }

    // ------------------------------------------------------------------ notes & clipboard sync

    private void ClipToPhone_Click(object sender, RoutedEventArgs e)
    {
        string text = "";
        try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); } catch { /* busy */ }
        if (string.IsNullOrWhiteSpace(text))
        {
            ShowToast("", L.T("В буфере нет текста"), L.T("Скопируйте текст — и отправьте его на телефон."));
            return;
        }
        _ = SendTextToPhoneAsync(text, PhoneSync.Kind.Clip);
    }

    private void NoteToPhone_Click(object sender, RoutedEventArgs e)
    {
        var note = NotesStore.Notes.FirstOrDefault();
        if (note == null)
        {
            ShowToast("", L.T("Заметок пока нет"), L.T("Напишите заметку во вкладке «Заметки» — и отправьте её на телефон."));
            return;
        }
        _ = SendTextToPhoneAsync(note.Text, PhoneSync.Kind.Note);
    }

    /// <summary>
    /// Send text to the paired chat as a small .txt through the same relay as files
    /// (the relay moves files; the telling name is how the other side knows).
    /// </summary>
    private async Task SendTextToPhoneAsync(string text, PhoneSync.Kind kind)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if (!_settings.LagoonFilesPaired)
        {
            ShowToast("", L.T("Telegram ещё не привязан"),
                L.T("Подключите Lagoon Files во вкладке «Файлы» — тогда текст уйдёт в ваш чат с ботом."));
            OpenTab(TabFiles);
            return;
        }
        var name = kind == PhoneSync.Kind.Note
            ? PhoneSync.NoteFileName(DateTime.Now) : PhoneSync.ClipFileName(DateTime.Now);
        var path = Path.Combine(Path.GetTempPath(), name);
        try
        {
            await File.WriteAllTextAsync(path, text);
            await LagoonFilesClient().SendFileAsync(path, null, CancellationToken.None);
            _lfError = "";
            PhoneSyncStatus.Visibility = Visibility.Visible;
            PhoneSyncStatus.Text = kind == PhoneSync.Kind.Note
                ? L.T("Заметка отправлена на телефон — она в вашем чате с @LagoonFiles_bot.")
                : L.T("Текст из буфера отправлен на телефон — он в вашем чате с @LagoonFiles_bot.");
            ShowToast("\uE73E", L.T("Отправлено на телефон"), Shorten(text.Replace("\n", " "), 70));
            RenderFilesPage();
        }
        catch (Exception ex)
        {
            _lfError = L.T(ex.Message);
            PhoneSyncStatus.Visibility = Visibility.Visible;
            PhoneSyncStatus.Text = _lfError;
            ShowToast("", L.T("Не получилось"), _lfError);
        }
        finally
        {
            try { File.Delete(path); } catch { /* temp will be cleaned by Windows */ }
        }
    }

    /// <summary>A lagoon-note / lagoon-clip file from the phone becomes a note / the clipboard.</summary>
    private bool TryTakePhoneText(string path, PhoneSync.Kind kind)
    {
        try
        {
            var text = File.ReadAllText(path).Trim();
            if (text.Length == 0) return false;
            if (kind == PhoneSync.Kind.Notify)
            {
                var (title, body) = PhoneSync.ParseNotify(text);
                ShowToast("\uE8BD", title.Length > 0 ? title : L.T("Уведомление с телефона"),
                    Shorten(body.Replace("\n", " "), 120), ms: 8000, keep: true);
            }
            else if (kind == PhoneSync.Kind.Note)
            {
                NotesStore.Notes.Insert(0, new Note { Text = text });
                NotesStore.Save();
                if (TabNotes.IsChecked == true) RenderNotes();
                ShowToast("\uE70B", L.T("Заметка с телефона"), Shorten(text.Replace("\n", " "), 80),
                    () => OpenTab(TabNotes), ms: 6000, keep: true);
            }
            else
            {
                Clipboard.SetText(text);
                ShowToast("\uE77F", L.T("Текст с телефона в буфере"), Shorten(text.Replace("\n", " "), 80),
                    ms: 6000, keep: true);
            }
            File.Delete(path);   // taken in: no stray .txt in the receive folder
            return true;
        }
        catch (Exception ex)
        {
            Log.Write("phone sync: take text: " + ex.Message);
            return false;   // left as an ordinary file, nothing is lost
        }
    }

    // ------------------------------------------------------------------ settings section

    /// <summary>The Lagoon Files block in Settings → Файлы: status, connect/unlink, the server address.</summary>
    private void RefreshFilesSettings()
    {
        if (!_filesReady) return;
        FilesFolderText.Text = FilesReceiveFolder;
        LfSettingsStatus.Text = LagoonFilesStatusText();
        LfSettingsConnect.Visibility = !_settings.LagoonFilesPaired && _lfPairing == null
            ? Visibility.Visible : Visibility.Collapsed;
        LfSettingsConnect.IsEnabled = !_lfBusy;
        LfSettingsUnlink.Visibility = _settings.LagoonFilesPaired && _lfPairing == null
            ? Visibility.Visible : Visibility.Collapsed;
        LfSettingsUnlink.IsEnabled = !_lfBusy;
        var current = LagoonFiles.CandidateUrls(_settings.LagoonFilesServerUrls).FirstOrDefault() ?? "";
        if (LfServerUrlBox.Text != current && !LfServerUrlBox.IsKeyboardFocusWithin)
            LfServerUrlBox.Text = current;
    }

    private void LfServerUrlApply_Click(object sender, RoutedEventArgs e)
    {
        var url = LagoonFiles.NormalizeServerUrl(LfServerUrlBox.Text);
        if (_lfBusy) return;
        if (LagoonFiles.CandidateUrls([url]).Count == 0)
        {
            ShowToast("", L.T("Не получилось"),
                L.T("Адрес выглядит неправильно. Вставьте адрес целиком, например https://…trycloudflare.com"));
            return;
        }
        _lfStatusCheck?.Cancel();
        _lfPairPoll?.Cancel();
        _lfPairing = null;
        // Explicit replacement: do not retry an obsolete relay with the user's secret.
        _settings.LagoonFilesServerUrls = [url];
        _settings.Save();
        LfServerUrlBox.Text = url;
        _lfError = "";
        // the reader may be sitting in backoff on the dead address: restart it now
        _lfPoller?.Stop();
        _lfPoller = null;
        if (_settings.PhoneFilesEnabled) StartLagoonFilesPoller();
        if (_settings.LagoonFilesPaired) _ = RefreshLagoonFilesStatusAsync();
        ShowToast("\uE73E", L.T("Адрес сервера сохранён"), url);
        RenderFilesPage();
    }
}
