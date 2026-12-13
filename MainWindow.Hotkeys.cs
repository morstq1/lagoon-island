using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Lagoon.Services;
using Forms = System.Windows.Forms;

namespace Lagoon;

/// <summary>
/// The global shortcuts (Settings &gt; Behavior &gt; Hotkeys): show/hide, open/fold, region screenshot,
/// screen recording, theme, command bar. Each row shows the current combination; a click captures the
/// next press (Esc cancels, Delete turns it off), the new combination is registered at once, and a
/// combination another action — or another program — already owns is refused with a note in the settings.
/// </summary>
public partial class MainWindow
{
    private sealed record HotkeyAction(string Id, int WinId, string Label, string Default,
        Func<Settings, string> Get, Action<Settings, string> Set);

    private static readonly HotkeyAction[] HotkeyActions =
    [
        new("hide", 1, "Показать / спрятать остров", "Ctrl+Alt+I", s => s.HideHotkey, (s, v) => s.HideHotkey = v),
        new("open", 7, "Открывать остров клавишами", "Ctrl+Alt+O", s => s.OpenHotkey, (s, v) => s.OpenHotkey = v),
        new("screenshot", 3, "Скриншот области", "Ctrl+Alt+S", s => s.ScreenshotHotkey, (s, v) => s.ScreenshotHotkey = v),
        new("record", 4, "Запись экрана", "Ctrl+Alt+R", s => s.RecordHotkey, (s, v) => s.RecordHotkey = v),
        new("theme", 2, "Сменить тему", "Ctrl+Alt+T", s => s.ThemeHotkey, (s, v) => s.ThemeHotkey = v),
        new("command", 5, "Командная строка клавишами", "Alt+Space", s => s.CommandHotkey, (s, v) => s.CommandHotkey = v),
        new("translate", 8, "Перевести выделенный текст", "Ctrl+Alt+L", s => s.TranslateHotkey, (s, v) => s.TranslateHotkey = v),
        new("pin", 9, "Закрепить окно поверх других", "Ctrl+Alt+P", s => s.PinHotkey, (s, v) => s.PinHotkey = v),
        new("lock", 11, "Экран блокировки острова", "Ctrl+Alt+K", s => s.LockHotkey, (s, v) => s.LockHotkey = v),
        new("reading", 12, "Режим чтения", "Ctrl+Alt+J", s => s.ReadingHotkey, (s, v) => s.ReadingHotkey = v),
        new("livetranslate", 10, "Переводчик в реальном времени", "Ctrl+Alt+Y", s => s.LiveTranslateHotkey, (s, v) => s.LiveTranslateHotkey = v),
    ];

    private HotkeyAction ActionOf(string id) => HotkeyActions.First(a => a.Id == id);

    /// <summary>The combination as shown in the settings, tray and hints ("Выключено" when off).</summary>
    private string DisplayHotkey(string id)
    {
        var value = ActionOf(id).Get(_settings);
        return Hotkey.TryParse(value, out var hk) ? hk.Format()
             : string.IsNullOrWhiteSpace(value) ? L.T("Выключено") : value;
    }

    private bool HotkeyOn(string id) => Hotkey.TryParse(ActionOf(id).Get(_settings), out _);

    // ------------------------------------------------------------------ registration

    /// <summary>Registers every shortcut; returns the labels of the ones another program already owns.</summary>
    private List<string> RegisterAllHotkeys()
    {
        // hidden debug panel, fixed combination (Atoll 2.5 style), not in the settings list
        if (_hwnd != IntPtr.Zero)
            Native.RegisterHotKey(_hwnd, 13, Hotkey.Control | Hotkey.Alt | Hotkey.Shift | Native.MOD_NOREPEAT, 0x44);   // Ctrl+Alt+Shift+D
        var failed = new List<string>();
        foreach (var action in HotkeyActions)
            if (!RegisterHotkeyAction(action)) failed.Add(L.T(action.Label));
        return failed;
    }

    /// <summary>
    /// (Re)registers one shortcut — <paramref name="value"/> instead of the saved one while a capture is
    /// being tried out. False when another program already owns the combination (off counts as fine).
    /// The command bar on Alt+Space also takes Ctrl+Alt+Space as a spare, in case another launcher
    /// already owns Alt+Space; then the spare alone is enough.
    /// </summary>
    private bool RegisterHotkeyAction(HotkeyAction action, string? value = null)
    {
        if (_hwnd == IntPtr.Zero) return true;
        Native.UnregisterHotKey(_hwnd, action.WinId);
        if (action.Id == "command") Native.UnregisterHotKey(_hwnd, 6);
        value ??= action.Get(_settings);
        if (!Hotkey.TryParse(value, out var hk))
        {
            if (!string.IsNullOrWhiteSpace(value)) Log.Write($"hotkey '{value}' can't be read, left off");
            if (action.Id == "command") _commandKeyBackupOnly = false;
            return true;   // off
        }
        bool ok = Native.RegisterHotKey(_hwnd, action.WinId, hk.Mods | Native.MOD_NOREPEAT, hk.Vk);
        if (!ok) Log.Write($"{hk.Format()} is taken by another program");
        if (action.Id != "command") return ok;
        bool backup = hk == new Hotkey(Hotkey.Alt, 0x20) &&
                      Native.RegisterHotKey(_hwnd, 6, Hotkeys.CommandBackup.Mods | Native.MOD_NOREPEAT, Hotkeys.CommandBackup.Vk);
        _commandKeyBackupOnly = !ok && backup;   // the settings say so instead of a general hint
        return ok || backup;
    }

    private bool _commandKeyBackupOnly;

    private bool RegisterCommandHotkey() => RegisterHotkeyAction(ActionOf("command"));

    private string CommandHotkeyHint() => _settings.CommandHotkey != "Alt+Space" ? ""
        : _commandKeyBackupOnly ? L.T("Alt+Space занят другой программой — работает Ctrl+Alt+Space.")
        : L.T("Если Alt+Space занят другой программой, работает Ctrl+Alt+Space.");

    // ------------------------------------------------------------------ the settings rows

    private readonly Dictionary<string, Button> _hotkeyButtons = [];
    private readonly Dictionary<string, TextBlock> _hotkeySubs = [];
    private string? _capturingHotkey;

    /// <summary>Builds (once) and refreshes the shortcut rows. A capture in progress is left alone.</summary>
    private void RefreshHotkeyRows()
    {
        if (HotkeyRows == null || _capturingHotkey != null) return;
        if (_hotkeyButtons.Count == 0)
            foreach (var action in HotkeyActions) HotkeyRows.Children.Add(BuildHotkeyRow(action));
        foreach (var action in HotkeyActions)
        {
            _hotkeyButtons[action.Id].Content = DisplayHotkey(action.Id);
            _hotkeySubs[action.Id].Text = action.Id switch
            {
                "open" => L.T("Ещё раз — свернуть. Esc или клик мимо — тоже."),
                "command" => CommandHotkeyHint(),
                _ => "",
            };
            _hotkeySubs[action.Id].Visibility = _hotkeySubs[action.Id].Text.Length > 0
                ? Visibility.Visible : Visibility.Collapsed;
        }
        UpdateHotkeyHints();
    }

    private DockPanel BuildHotkeyRow(HotkeyAction action)
    {
        var button = new Button
        {
            Style = (Style)FindResource("GhostPill"), Width = 200, Padding = new Thickness(12, 6, 12, 6),
            VerticalAlignment = VerticalAlignment.Center,
        };
        button.Click += (_, _) => StartHotkeyCapture(action, button);
        button.PreviewKeyDown += (_, e) => HotkeyCaptureKey(action, button, e);
        button.LostKeyboardFocus += (_, _) => { if (_capturingHotkey == action.Id) EndHotkeyCapture(action, button); };
        _hotkeyButtons[action.Id] = button;
        DockPanel.SetDock(button, Dock.Right);

        var sub = new TextBlock { Style = (Style)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 10, 0) };
        _hotkeySubs[action.Id] = sub;
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock { Text = L.T(action.Label), FontSize = 13 });
        texts.Children.Add(sub);

        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        row.Children.Add(button);
        row.Children.Add(texts);
        return row;
    }

    private void StartHotkeyCapture(HotkeyAction action, Button button)
    {
        // while capturing, no shortcut is registered: pressing the current combination (or another
        // action's) must reach this button, not fire the action over the settings
        if (_hwnd != IntPtr.Zero)
            for (int id = 1; id <= 9; id++) Native.UnregisterHotKey(_hwnd, id);
        _capturingHotkey = action.Id;
        button.Content = L.T("Нажмите сочетание…");
        HotkeyStatus.Text = "";
        button.Focus();
        Keyboard.Focus(button);
    }

    private void EndHotkeyCapture(HotkeyAction action, Button button)
    {
        _capturingHotkey = null;
        button.Content = DisplayHotkey(action.Id);
        RegisterAllHotkeys();   // back on, with whatever the capture saved (or the old ones)
    }

    private void HotkeyCaptureKey(HotkeyAction action, Button button, KeyEventArgs e)
    {
        if (_capturingHotkey != action.Id) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
                   Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            // still gathering modifiers: show what is held so far
            var held = HeldModifiers();
            button.Content = held.Length > 0 ? held + "+…" : L.T("Нажмите сочетание…");
            return;
        }
        if (key == Key.Escape) { EndHotkeyCapture(action, button); return; }

        var mods = Keyboard.Modifiers;
        if (mods == ModifierKeys.None && key is Key.Delete or Key.Back)
        {
            ApplyHotkey(action, button, "");   // Delete / Backspace on its own: off
            return;
        }
        uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        uint modBits = (mods.HasFlag(ModifierKeys.Control) ? Hotkey.Control : 0) |
                       (mods.HasFlag(ModifierKeys.Alt) ? Hotkey.Alt : 0) |
                       (mods.HasFlag(ModifierKeys.Shift) ? Hotkey.Shift : 0) |
                       (mods.HasFlag(ModifierKeys.Windows) ? Hotkey.Win : 0);
        if (modBits == 0)
        {
            HotkeyStatus.Text = L.T("Нужно сочетание с Ctrl, Alt, Shift или Win — одна клавиша не подойдёт.");
            return;   // keep waiting: the next press may have a modifier
        }
        if (!Hotkeys.IsBindableKey(vk))
        {
            HotkeyStatus.Text = L.T("Эта клавиша не подойдёт — выберите другую.");
            return;
        }
        ApplyHotkey(action, button, new Hotkey(modBits, vk).Format());
    }

    private static string HeldModifiers()
    {
        var mods = Keyboard.Modifiers;
        var parts = new List<string>(4);
        if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        return string.Join("+", parts);
    }

    /// <summary>
    /// Saves a captured combination and registers it at once. A combination another action uses, or one
    /// another program owns, is not saved: the old shortcut stays and the settings say why.
    /// </summary>
    private void ApplyHotkey(HotkeyAction action, Button button, string candidate)
    {
        var conflict = Hotkeys.FindConflict(action.Id, candidate,
            HotkeyActions.Select(a => (a.Id, (string?)a.Get(_settings))));
        if (conflict != null)
        {
            HotkeyStatus.Text = L.F("Это сочетание уже занято: {0} — выберите другое.", L.T(ActionOf(conflict).Label));
            EndHotkeyCapture(action, button);
            return;
        }
        if (candidate == Hotkeys.Normalize(action.Get(_settings)) ||
            (candidate.Length == 0 && string.IsNullOrWhiteSpace(action.Get(_settings))))
        {
            HotkeyStatus.Text = "";
            EndHotkeyCapture(action, button);
            return;
        }
        // try it before saving: if another program owns it, the old shortcut goes back on
        if (!RegisterHotkeyAction(action, candidate))
        {
            RegisterHotkeyAction(action);
            HotkeyStatus.Text = L.T("Это сочетание уже занято другой программой — выберите другое.");
            EndHotkeyCapture(action, button);
            return;
        }
        action.Set(_settings, candidate);
        _settings.Save();
        HotkeyStatus.Text = "";
        EndHotkeyCapture(action, button);
        RefreshHotkeyRows();
        Remeasure();
    }

    private void ResetHotkeys_Click(object sender, RoutedEventArgs e)
    {
        foreach (var action in HotkeyActions) action.Set(_settings, action.Default);
        _settings.Save();
        var failed = RegisterAllHotkeys();
        HotkeyStatus.Text = failed.Count == 0
            ? L.T("Стандартные сочетания восстановлены.")
            : L.F("Не удалось зарегистрировать: {0} — сочетание занято другой программой.", string.Join(", ", failed));
        RefreshHotkeyRows();
        Remeasure();
    }

    // ------------------------------------------------------------------ hints that name a shortcut

    private Forms.ToolStripMenuItem? _trayHideItem, _trayShotItem, _trayThemeItem;

    /// <summary>Every place that spells a shortcut out (tray, island menu, hints) follows the settings.</summary>
    private void UpdateHotkeyHints()
    {
        if (_trayHideItem != null)
            _trayHideItem.Text = HotkeyOn("hide") ? L.F("Показать / спрятать  ({0})", DisplayHotkey("hide")) : L.T("Показать / спрятать");
        if (_trayShotItem != null)
            _trayShotItem.Text = HotkeyOn("screenshot") ? L.F("Скриншот области  ({0})", DisplayHotkey("screenshot")) : L.T("Скриншот области");
        if (_trayThemeItem != null)
            _trayThemeItem.Text = HotkeyOn("theme") ? L.F("Сменить тему  ({0})", DisplayHotkey("theme")) : L.T("Сменить тему");
        if (ThemeMenuItem != null) ThemeMenuItem.InputGestureText = HotkeyOn("theme") ? DisplayHotkey("theme") : "";
        if (HideMenuItem != null) HideMenuItem.InputGestureText = HotkeyOn("hide") ? DisplayHotkey("hide") : "";
        if (HideIslandHint != null)
            HideIslandHint.Text = HotkeyOn("hide")
                ? L.F("Остров спрячется, сверху останется тонкая полоска. Вернуть его можно клавишами {0}, кликом по полоске или из значка в трее.", DisplayHotkey("hide"))
                : L.T("Остров спрячется, сверху останется тонкая полоска. Вернуть его можно кликом по полоске или из значка в трее.");
        if (HideIslandButton != null)
            HideIslandButton.ToolTip = HotkeyOn("hide")
                ? L.F("Скрыть остров с экрана. Вернуть — {0}, клик по полоске сверху или из трея", DisplayHotkey("hide"))
                : L.T("Скрыть остров с экрана. Вернуть — клик по полоске сверху или из трея");
        if (ActionsHotkeyHint != null)
            ActionsHotkeyHint.Text = L.F("{0} — скриншот области · {1} — запись · {2} — показать/спрятать · {3} — командная строка",
                DisplayHotkey("screenshot"), DisplayHotkey("record"), DisplayHotkey("hide"), DisplayHotkey("command"));
    }
}
