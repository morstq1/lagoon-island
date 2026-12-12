using System.Windows;
using System.Windows.Media;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Two hotkey tools: translate the selected text in the active app (RU ↔ EN,
/// direction by the text itself) and pin one window above all the others
/// with a frame in the island theme's accent colour.
/// </summary>
public partial class MainWindow
{
    // ================================================================ translate selection

    private bool _translating;
    /// <summary>While the selection is being copied, the clipboard history keeps out of it.</summary>
    private bool _capturingSelection;

    /// <summary>
    /// Ctrl+Alt+L (or the Home action): take the selection in the active app with a
    /// careful Ctrl+C (the clipboard is put back afterwards), translate it and show
    /// the result in the island's text tools, where Copy is one click away.
    /// </summary>
    private async Task TranslateSelectionAsync()
    {
        if (_translating) return;
        _translating = true;
        try
        {
            var text = await CaptureSelectionAsync();
            if (string.IsNullOrWhiteSpace(text))
            {
                ShowToast("\uE774", L.T("Переводчик"), L.T("Выделите текст в приложении и нажмите сочетание ещё раз."));
                return;
            }
            await TranslateAndShowAsync(text.Trim());
        }
        finally { _translating = false; }
    }

    /// <summary>Translate a known text (command bar) and show it the same way.</summary>
    private async Task TranslateAndShowAsync(string text)
    {
        if (text.Length > 4000) text = text[..4000];
        var dir = TranslateDirection.Detect(text);
        if (dir == null)
        {
            ShowToast("\uE774", L.T("Переводчик"), L.T("В этом тексте нечего переводить."));
            return;
        }
        ShowToast("\uE774", L.T("Перевожу…"), Shorten(text.Replace("\n", " "), 80), ms: 4000);
        try
        {
            var result = await CaptureService.TranslatePairAsync(text, dir.Value.From, dir.Value.To);
            OpenTab(TabClip);
            ClipSegText.IsChecked = true;
            BuildTextTools();
            TextToolsBox.Text = result;
            TextToolsStatus.Text = $"{dir.Value.From.ToUpperInvariant()} → {dir.Value.To.ToUpperInvariant()} · " +
                                   L.T("исходный текст: ") + Shorten(text.Replace("\n", " "), 90);
            Remeasure();
        }
        catch (Exception ex)
        {
            Log.Write("translate selection: " + ex.Message);
            ShowToast("", L.T("Не получилось"), L.T("Нет связи с сервисом перевода"));
        }
    }

    /// <summary>
    /// The selection in the foreground app, via Ctrl+C. The clipboard's previous
    /// content (text, image or files) is restored right after, so translating
    /// never eats what the user had copied. Null when nothing is selected.
    /// </summary>
    private async Task<string?> CaptureSelectionAsync()
    {
        // from the island itself (the Home action) the copy must go to the app the
        // user was in: give it the focus back first, its selection is still there
        var fg = Native.GetForegroundWindow();
        if ((fg == _hwnd || OwnsWindow(fg)) && _lastExternalWindow != IntPtr.Zero && Native.IsWindow(_lastExternalWindow))
        {
            Native.SetForegroundWindow(_lastExternalWindow);
            await Task.Delay(180);
        }
        // wait for the hotkey's own modifiers to come up, or Ctrl+Alt+C is not Copy
        for (int i = 0; i < 40 && (Native.KeyDown(0x11) || Native.KeyDown(0x12) || Native.KeyDown(0x10)); i++)
            await Task.Delay(25);
        _capturingSelection = true;
        try { return await CaptureSelectionCoreAsync(); }
        finally { _capturingSelection = false; }
    }

    private async Task<string?> CaptureSelectionCoreAsync()
    {

        IDataObject? saved = null;
        string? savedText = null;
        try
        {
            saved = Clipboard.GetDataObject();
            if (Clipboard.ContainsText()) savedText = Clipboard.GetText();
        }
        catch { /* clipboard busy: still try the copy, there is just nothing to restore */ }

        // a sentinel, so "nothing selected" is told apart from "the same text again"
        var sentinel = "\u0001lagoon-" + Guid.NewGuid().ToString("N");
        try { Clipboard.SetText(sentinel); } catch { return null; }

        Native.keybd_event(0x11, 0, 0, UIntPtr.Zero);          // Ctrl down
        Native.keybd_event(0x43, 0, 0, UIntPtr.Zero);          // C down
        Native.keybd_event(0x43, 0, 2, UIntPtr.Zero);          // C up
        Native.keybd_event(0x11, 0, 2, UIntPtr.Zero);          // Ctrl up

        string? selected = null;
        for (int i = 0; i < 20; i++)
        {
            await Task.Delay(40);
            try
            {
                if (!Clipboard.ContainsText()) continue;
                var now = Clipboard.GetText();
                if (now != sentinel) { selected = now; break; }
            }
            catch { /* clipboard busy for a moment */ }
        }

        // put the user's clipboard back exactly as it was
        try
        {
            if (saved != null) Clipboard.SetDataObject(saved, copy: true);
            else if (savedText != null) Clipboard.SetText(savedText);
            else Clipboard.Clear();
        }
        catch (Exception ex) { Log.Write("translate selection: clipboard restore: " + ex.Message); }

        return string.IsNullOrWhiteSpace(selected) ? null : selected;
    }

    // ================================================================ pin a window on top

    private readonly PinnedWindow _pinned = new();
    private bool _pinWired;

    /// <summary>The frame colour: the theme accent when one is chosen, else the island's light blue.</summary>
    private Color PinAccent() =>
        _settings.AccentColor.Length > 0 && Theme.Parse(_settings.AccentColor) is Color c
            ? c : Color.FromRgb(0x5A, 0xB0, 0xFF);

    /// <summary>
    /// Ctrl+Alt+P, the Home action or the System tile: pin the active window above
    /// all the others (clicking elsewhere never covers it), framed in the theme
    /// accent. Pressing it on the pinned window unpins; on another window the pin
    /// moves there. From inside the island it takes the window the user was in.
    /// </summary>
    private void TogglePinWindow()
    {
        if (!_pinWired)
        {
            _pinWired = true;
            _pinned.Released += () => Dispatcher.BeginInvoke(() =>
            {
                RenderPinStatus();
                ShowToast("\uE718", L.T("Окно закрыто"), L.T("Закрепление снято само."));
            });
        }

        var fg = Native.GetForegroundWindow();
        var target = fg != IntPtr.Zero && fg != _hwnd && !OwnsWindow(fg) ? fg : _lastExternalWindow;
        target = PinnedWindow.RootWindow(target);
        // the desktop and the taskbar are not windows anyone means to pin;
        // pinning them silently did nothing and looked like the feature died
        if (target == IntPtr.Zero || !Native.IsWindow(target) || OwnsWindow(target)
            || Native.ClassName(target) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
        {
            ShowToast("\uE718", L.T("Закрепить окно"), L.T("Сначала откройте окно, которое нужно закрепить поверх других."));
            return;
        }

        if (_pinned.Handle == target)
        {
            var title = _pinned.Title;
            _pinned.Unpin();
            RenderPinStatus();
            ShowToast("\uE718", L.T("Откреплено"), title.Length > 0 ? title : null);
            return;
        }

        var result = _pinned.Pin(target, PinAccent());
        RenderPinStatus();
        if (!result.Ok)
        {
            // honest diagnostics: the code tells the next live test apart
            // (5 = the window runs as administrator, 1400 = it just closed)
            ShowToast("\uE718", L.T("Не получилось закрепить"),
                L.F("Windows отказала (код ошибки {0}). Чаще всего окно запущено от имени администратора — такое поверх других не закрепить.", result.Error),
                ms: 5000);
            return;
        }
        ShowToast("\uE718", L.T("Закреплено поверх других"),
            _pinned.Title.Length > 0 ? _pinned.Title : L.T("Клик по другим окнам его не спрячет. Ещё раз то же сочетание — открепить."),
            ms: 4000);
    }

    private void PinToggle_Click(object sender, RoutedEventArgs e) => TogglePinWindow();

    /// <summary>The System tile says what is pinned (or how to pin), and its button follows.</summary>
    private void RenderPinStatus()
    {
        if (PinStatus == null) return;
        if (_pinned.IsPinned)
        {
            var title = _pinned.Title;
            PinStatus.Text = L.F("Поверх всех окон: {0}. Рамка — в цвете темы острова; клики по другим окнам его не прячут.",
                title.Length > 0 ? "«" + Shorten(title, 60) + "»" : L.T("окно без названия"));
            PinToggleButton.Content = L.T("Открепить");
        }
        else
        {
            PinStatus.Text = HotkeyOn("pin")
                ? L.F("Откройте нужное окно и нажмите {0} — оно останется поверх всех, с рамкой в цвете темы острова. То же сочетание открепляет.", DisplayHotkey("pin"))
                : L.T("Откройте нужное окно и нажмите кнопку — оно останется поверх всех, с рамкой в цвете темы острова.");
            PinToggleButton.Content = L.T("Закрепить активное окно");
        }
        Remeasure();
    }
}
