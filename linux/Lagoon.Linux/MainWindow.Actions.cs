using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lagoon.Services;
using Lagoon.Views;

namespace Lagoon;

/// <summary>Home tab: quick actions (screenshots, OCR, QR, colour picker, clean text, recording, command).</summary>
public partial class MainWindow
{
    // colour of each action's icon chip (iOS Control Centre style)
    private static readonly Dictionary<string, (string Top, string Bottom)> ActionColors = new()
    {
        ["region"] = ("#3A9BFF", "#0A6CE0"), ["full"] = ("#7B79F7", "#4B49C9"), ["ocr"] = ("#FFB340", "#F08A00"),
        ["qr"] = ("#4AE06F", "#22B348"), ["picker"] = ("#FF5C7F", "#E0264F"), ["cleantext"] = ("#6FDBFF", "#2BA6D6"),
        ["record"] = ("#FF6B61", "#E0352B"), ["command"] = ("#A0A0A8", "#6C6C74"),
        ["translate"] = ("#5AB0FF", "#0A84FF"), ["pin"] = ("#64D2FF", "#32ADE6"),
        ["livetranslate"] = ("#30D158", "#248A3D"),
        ["screentranslate"] = ("#BF5AF2", "#8944AB"), ["summary"] = ("#FF9F0A", "#E07B00"), ["ocrclip"] = ("#FFB340", "#F08A00"),
        ["lock"] = ("#5E5CE6", "#3634A3"), ["reading"] = ("#30B0C7", "#1B7F99"),
        ["videodl"] = ("#FF6482", "#D6336C"),
    };

    private static Brush ChipBrush(string id)
    {
        var (top, bottom) = ActionColors.GetValueOrDefault(id, ("#3A9BFF", "#0A6CE0"));
        var b = WpfBrush.Linear(
            (Color)ColorConverter.ConvertFromString(top), (Color)ColorConverter.ConvertFromString(bottom), 90);
        b.Freeze();
        return b;
    }

    public static readonly (string Id, string Glyph, string Label)[] AllActions =
    [
        ("region", "", L.T("Область")),
        ("full", "", L.T("Весь экран")),
        ("ocr", "", L.T("Текст с экрана")),
        ("qr", "", L.T("QR-код")),
        ("picker", "", L.T("Пипетка")),
        ("cleantext", "", L.T("Чистый текст")),
        ("record", "", L.T("Запись экрана")),
        ("command", "", L.T("Команда")),
        ("translate", "\uE774", L.T("Перевести")),
        ("pin", "\uE718", L.T("Закрепить окно")),
        ("livetranslate", "\uE774", L.T("Переводчик")),
        ("screentranslate", "\uE774", L.T("Перевести область")),
        ("summary", "\uE8A5", L.T("Пересказ")),
        ("ocrclip", "\uE8B8", L.T("Текст с картинки")),
        ("lock", "\uE72E", L.T("Блокировка")),
        ("reading", "\uE736", L.T("Режим чтения")),
        ("videodl", "\uE896", L.T("Скачать видео")),
        ("shazam", "\uE720", L.T("Распознать музыку")),
    ];

    private readonly ScreenRecording _recording = new();
    private bool _busy;

    private void InitHome() => BuildHome();

    // three big ones get a wide tile, the rest are round buttons - like Control Centre
    private static readonly HashSet<string> WideActions = ["region", "full", "ocr"];

    private static Brush TintBrush(string hex, byte alpha = 0x2E)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex);
        var b = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        b.Freeze();
        return b;
    }

    private static Brush TintText(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    private void BuildHome()
    {
        ActionsGrid.Children.Clear();
        var chosen = AllActions.Where(a => _settings.Actions.Contains(a.Id)).ToList();
        var wide = chosen.Where(a => WideActions.Contains(a.Id)).ToList();
        var round = chosen.Where(a => !WideActions.Contains(a.Id)).ToList();
        double wideWidth = wide.Count == 0 ? 0 : Math.Floor((568 - 8.0 * wide.Count) / wide.Count);
        // round actions: balanced rows of at most 5, so every label fits on
        // one line at 11px (14 in one row squeezed cells to 40px on Windows;
        // 7 per row wrapped Russian labels onto two lines)
        int roundRows = round.Count == 0 ? 1 : (int)Math.Ceiling(round.Count / 5.0);
        int roundCols = round.Count == 0 ? 1 : (int)Math.Ceiling(round.Count / (double)roundRows);
        double roundWidth = round.Count == 0 ? 0 : Math.Floor(572.0 / roundCols);

        foreach (var (id, glyph, label) in wide.Concat(round))
        {
            bool rec = id == "record" && _recording.IsRecording;
            bool liveOn = id == "livetranslate" && _settings.LiveTranslateEnabled;
            var (top, _) = ActionColors.GetValueOrDefault(id, ("#3A9BFF", "#0A6CE0"));
            var b = new Button
            {
                Theme = (Avalonia.Styling.ControlTheme)this.FindResource(WideActions.Contains(id) ? "WideAction" : "RoundAction"),
                Tag = rec ? "\uE71A" : glyph,
                Content = rec ? L.T("Стоп") : liveOn ? L.T("Переводчик: вкл") : label,
                Width = WideActions.Contains(id) ? wideWidth : roundWidth,
            };
            if (WideActions.Contains(id)) b.Background = ChipBrush(id);
            else
            {
                ToolTip.SetTip(b, label);   // the full name, in case the cell label ellipsizes
                // round: coloured line icon on a quiet circle; recording fills it red
                b.Foreground = TintText(top);
                b.Background = rec ? TintBrush("#FF453A", 0xFF) : liveOn ? TintBrush(top, 0xFF) : TintBrush(top, 0x22);
                if (rec || liveOn) b.Foreground = Brushes.White;
            }
            b.Click += (_, _) => _ = RunAction(id);
            ActionsGrid.Children.Add(b);
        }

        bool actions = _settings.HomeActions && ActionsGrid.Children.Count > 0;
        ActionsGrid.IsVisible = actions;
        HomeMusic.IsVisible = _settings.HomeMusic;
        HomeWeather.IsVisible = _settings.HomeWeather;
        HomeStrips.IsVisible = _settings.HomeMusic || _settings.HomeWeather;
        HomeStrips.Margin = new Thickness(4, actions ? 2 : 0, 4, 0);
        HomeApps.IsVisible = _settings.HomeApps;

        // weather alone stretches over the whole row
        if (!_settings.HomeMusic)
        {
            Grid.SetColumn(HomeWeather, 0);
            Grid.SetColumnSpan(HomeWeather, 2);
            HomeWeather.Width = double.NaN;
            HomeWeather.Margin = new Thickness(0);
        }
        else
        {
            Grid.SetColumn(HomeWeather, 1);
            Grid.SetColumnSpan(HomeWeather, 1);
            HomeWeather.Width = 176;
            HomeWeather.Margin = new Thickness(8, 0, 0, 0);
        }

        if (!actions && !_settings.HomeMusic && !_settings.HomeWeather)
        {
            // never leave Home empty
            HomeStrips.IsVisible = true;
            HomeMusic.IsVisible = true;
        }
        Remeasure();
    }

    public async Task RunAction(string id)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            switch (id)
            {
                case "region": await RegionScreenshotAsync(); break;
                case "full": await FullScreenshotAsync(); break;
                case "ocr": await OcrFromScreenAsync(); break;
                case "qr": await QrFromScreenAsync(); break;
                case "picker": await PickColorAsync(); break;
                case "cleantext": CleanClipboard(); break;
                case "record": ToggleRecording(); break;
                case "command": RunCommand(); break;
                case "translate": await TranslateSelectionAsync(); break;
                case "pin": TogglePinWindow(); break;
                case "livetranslate": ToggleLiveTranslate(); break;
                case "screentranslate": await TranslateScreenRegionAsync(); break;
                case "summary": await SummarizeClipboardAsync(); break;
                case "ocrclip": await OcrClipboardAsync(); break;
                case "lock": await LockIslandAsync(); break;
                case "reading": ToggleReadingMode(); break;
                case "videodl": OpenVideoDownload(); break;
                case "shazam": OpenTab(TabMusic); await RecognizeMusicAsync(); break;
            }
        }
        catch (Exception ex)
        {
            Log.Write($"action {id}: {ex}");
            ShowToast("", L.T("Не получилось"), ex.Message);
        }
        finally { _busy = false; }
    }

    /// <summary>Take a picture of the desktop without the island in it.</summary>
    private async Task<(BitmapSource Image, Avalonia.PixelRect Bounds)> CaptureWithoutIslandAsync()
    {
        if (_mode != Mode.Compact) SetMode(Mode.Compact);
        Root.BeginAnimation(OpacityProperty, null);
        Root.Opacity = 0;
        await Task.Delay(160);
        try { return await CaptureService.CaptureDesktopAsync(); }
        finally { if (!_fullscreenHidden) Root.Opacity = 1; }
    }

    private async Task<BitmapSource?> PickRegionAsync()
    {
        var (desktop, _) = await CaptureWithoutIslandAsync();
        var picked = await RegionPicker.PickRegionAsync(desktop);
        return picked?.Image;
    }

    /// <summary>A full-screen program (a game) is in front: a snapshot must not open windows and take its focus.</summary>
    private bool FullscreenInFront => _hwnd != IntPtr.Zero && Native.IsFullscreenAppActive(_hwnd);

    private async Task RegionScreenshotAsync()
    {
        // in a game the region picker would take the focus: the whole screen is saved instead
        if (FullscreenInFront) { await FullScreenshotAsync(); return; }
        var img = await PickRegionAsync();
        if (img != null) ShotTaken(img);
    }

    private async Task HideForShot()
    {
        if (_mode != Mode.Compact) SetMode(Mode.Compact);
        Root.BeginAnimation(OpacityProperty, null);   // a fade that has ended would hold it visible
        Root.Opacity = 0;
        await Task.Delay(160);
    }

    private async Task FullScreenshotAsync()
    {
        bool game = FullscreenInFront;
        await HideForShot();
        BitmapSource img;
        try { img = await CaptureService.CaptureMonitorUnderCursorAsync(); }
        finally { if (!_fullscreenHidden) Root.Opacity = 1; }
        ShotTaken(img, quick: game);
    }

    /// <summary>The editor, or (chosen in Settings, or in a game) saved and copied with only the island's notice.</summary>
    private void ShotTaken(BitmapSource img, bool quick = false)
    {
        if (!quick && !_settings.ScreenshotQuick) { new ScreenshotEditor(img).Show(); return; }
        var path = CaptureService.SavePng(img);
        bool copied = false;
        try { System.Windows.Clipboard.SetImage(img); copied = true; }
        catch (Exception ex) { Log.Write("screenshot to clipboard: " + ex.Message); }   // another program holds the clipboard
        ShowToast("\uE722", copied ? L.T("Снимок сохранён и скопирован") : L.T("Снимок сохранён, но не скопирован: буфер обмена занят"),
            System.IO.Path.GetFileName(path), () => new ScreenshotEditor(img).Show());
        // the user's own choice, as after saving in the editor; never in a game (it would take the game's focus)
        if (_settings.ScreenshotReveal && !quick) CaptureService.Reveal(path);
    }


    private async Task OcrFromScreenAsync()
    {
        var img = await PickRegionAsync();
        if (img == null) return;
        var text = await CaptureService.RecognizeTextAsync(img);
        if (text.Length == 0)
        {
            ShowToast("", L.T("Текст не найден"), L.T("Попробуйте выделить крупнее"));
            return;
        }
        System.Windows.Clipboard.SetText(text);
        ShowToast("", "Текст скопирован", text.Replace(Environment.NewLine, " "), () =>
        {
            var editor = new ScreenshotEditor(img);
            editor.Show();
            _ = editor.RunOcrAsync();
        });
    }

    /// <summary>Pick a region, read its text (OCR) and translate it; the result shows in the island.</summary>
    private async Task TranslateScreenRegionAsync()
    {
        var img = await PickRegionAsync();
        if (img == null) return;
        var text = await CaptureService.RecognizeTextAsync(img);
        if (text.Length == 0)
        {
            ShowToast("\uE774", L.T("Текст не найден"), L.T("Попробуйте выделить крупнее"));
            return;
        }
        // any language the OCR read, into the user's translation language (auto-detected source)
        text = text.Trim();
        if (text.Length > 4000) text = text[..4000];
        ShowToast("\uE774", L.T("Перевожу…"), text.Replace(Environment.NewLine, " "), ms: 4000);
        try
        {
            var (result, from, to) = await CaptureService.TranslateDetailedAsync(text, _settings.TranslateTarget);
            OpenTab(TabClip);
            ClipSegText.IsChecked = true;
            BuildTextTools();
            TextToolsBox.Text = result;
            TextToolsStatus.Text = $"{from.ToUpperInvariant()} → {to.ToUpperInvariant()} · " +
                                   L.T("исходный текст: ") + text.Replace(Environment.NewLine, " ");
            Remeasure();
        }
        catch (Exception ex)
        {
            Log.Write("translate screen region: " + ex.Message);
            ShowToast("", L.T("Не получилось"), L.T("Нет связи с сервисом перевода"));
        }
    }

    private async Task QrFromScreenAsync()
    {
        var img = await PickRegionAsync();
        if (img == null) return;
        var text = CaptureService.DecodeQr(img);
        if (text == null)
        {
            ShowToast("", L.T("QR-код не найден"), L.T("Выделите код целиком"));
            return;
        }
        System.Windows.Clipboard.SetText(text);
        bool link = Services.SafeShell.IsWebUrl(text);
        ShowToast("", link ? L.T("Ссылка из QR — нажмите, чтобы открыть") : L.T("QR-код скопирован"), text,
            link ? () => Services.SafeShell.OpenUrl(text) : null, ms: 4500);
    }

    private async Task PickColorAsync()
    {
        var (desktop, _) = await CaptureWithoutIslandAsync();
        var c = await RegionPicker.PickColorAsync(desktop);
        if (c is not Color color) return;
        var hex = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        System.Windows.Clipboard.SetText(hex);
        ShowToast("", L.F("{0} скопирован", hex), $"rgb({color.R}, {color.G}, {color.B})", null, new SolidColorBrush(color));
    }

    private void CleanClipboard()
    {
        if (!System.Windows.Clipboard.ContainsText())
        {
            ShowToast("", L.T("В буфере нет текста"), null);
            return;
        }
        var clean = CaptureService.CleanText(System.Windows.Clipboard.GetText());
        System.Windows.Clipboard.SetText(clean); // plain text only: formatting, links and styles are gone
        ShowToast("", L.T("Текст очищен"), L.T("Без форматирования, лишних пробелов и невидимых символов"));
    }

    private void RunCommand()
    {
        var cmd = _settings.Command.Trim();
        if (cmd.Length == 0)
        {
            OpenTab(TabSettings);
            Dispatcher.UIThread.BeginInvoke(() =>
            {
                CommandBox.Focus();
                CommandBox.BringIntoView();
            }, Avalonia.Threading.DispatcherPriority.Loaded);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe", "/c start \"\" " + cmd)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            });
            ShowToast("", L.T("Команда запущена"), cmd);
        }
        catch (Exception e) { ShowToast("", L.T("Не удалось запустить"), e.Message); }
    }

    // ------------------------------------------------------------------ recording

    private void InitRecording()
    {
        _recording.Finished += (path, error) => Dispatcher.UIThread.BeginInvoke(() =>
        {
            BuildHome();
            UpdateEyesVisibility();
            if (_mode == Mode.Compact) MorphTo(TargetSize(Mode.Compact));
            if (path != null)
                ShowToast("", L.T("Запись сохранена"), System.IO.Path.GetFileName(path),
                    () => Process.Start(new ProcessStartInfo("xdg-open", System.IO.Path.GetDirectoryName(path) ?? path) { UseShellExecute = false }), ms: 5000);
            else
            {
                Log.Write("recording failed: " + error);
                ShowToast("", L.T("Запись не удалась"), error);
            }
        });
    }

    private void ToggleRecording()
    {
        if (_recording.IsRecording)
        {
            _recording.Stop();
            return;
        }
        _recording.Start(_settings.RecordSystemAudio, _settings.RecordMicrophone);
        BuildHome();
        if (_mode != Mode.Compact) SetMode(Mode.Compact);
        UpdateEyesVisibility();
        MorphTo(TargetSize(Mode.Compact));
        var what = (_settings.RecordSystemAudio, _settings.RecordMicrophone) switch
        {
            (true, true) => L.T("со звуком и микрофоном"),
            (true, false) => L.T("со звуком компьютера"),
            (false, true) => L.T("с микрофоном"),
            _ => L.T("без звука"),
        };
        ShowToast("", L.T("Запись экрана началась"),
            HotkeyOn("record") ? L.F("{0} · стоп: {1} или кнопка на «Главной»", what, DisplayHotkey("record"))
                               : L.F("{0} · стоп: кнопка на «Главной»", what),
            null, (Brush)this.FindResource("Danger"), ms: 2200);
    }
}
