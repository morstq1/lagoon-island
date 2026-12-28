using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Media;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Things the island notices by itself: long jobs of other programs, a messenger blinking in the taskbar
/// (when Windows keeps no notifications to read), and which monitor the mouse is on.
/// </summary>
public partial class MainWindow
{
    private readonly ProgressWatcher _progress = new();

    // ------------------------------------------------------------------ a messenger blinks in the taskbar

    // Linux: shell hook нет — мигание в панели задач ловится опросом заголовков (WatchMessengerTitles)
    private static bool RegisterShellHookWindow(IntPtr h) => false;
    private static uint RegisterWindowMessage(string name) => 0;

    private int _shellHookMsg;
    private readonly Dictionary<string, DateTime> _flashAt = [];

    private static readonly string[] MessengerProcesses =
        ["telegram", "ayugram", "kotatogram", "64gram", "discord", "viber", "whatsapp", "signal", "slack", "teams", "skype", "vkmessenger", "element", "zoom", "max"];

    /// <summary>Windows tells every "shell hook" window when a taskbar button starts to blink.</summary>
    private void InitShellHook()
    {
        if (IsToolRun || _hwnd == IntPtr.Zero) return;
        try
        {
            if (RegisterShellHookWindow(_hwnd)) _shellHookMsg = (int)RegisterWindowMessage("SHELLHOOK");
        }
        catch { _shellHookMsg = 0; }
    }

    /// <summary>
    /// The usual way (reading Windows notifications) gives the text of a message. Where it can't work — the
    /// notification center is switched off, or access was refused — a messenger that blinks in the taskbar
    /// still means "a new message": the island says so, without the text.
    /// </summary>
    private bool FlashFallback => !Settings.Safe && _settings.MirrorNotifications && (!_notifications.Available || NotificationMirror.CenterDisabled());

    // Telegram Desktop can show its OWN popups instead of desktop notifications: dbus-monitor
    // never sees them, and with the listener up this fallback used to be off entirely — Telegram
    // messages simply never reached the pill. So the title watch always runs for the Telegram
    // family, and for every messenger when there are no desktop notifications to read at all.
    // A notice already shown from a real notification suppresses the title twin (see _noticeAt).
    private static readonly string[] OwnPopupMessengers = ["telegram", "ayugram", "kotatogram", "64gram"];

    private bool TitleWatchWanted(string process) =>
        !Settings.Safe && _settings.MirrorNotifications &&
        (FlashFallback || OwnPopupMessengers.Any(m => process.Contains(m, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Canonical messenger key for dedup between the notification path and the title path.</summary>
    internal static string NoticeKey(string app)
    {
        string a = app.ToLowerInvariant();
        foreach (var m in MessengerProcesses)
            if (a.Contains(m)) return m is "ayugram" or "kotatogram" or "64gram" ? "telegram" : m;
        return a;
    }

    private readonly Dictionary<string, DateTime> _noticeAt = [];

    /// <summary>True (and remembered) when this app's message was not just shown by the other path.</summary>
    private bool ClaimNotice(string app, double windowSeconds = 6)
    {
        string key = NoticeKey(app);
        var now = DateTime.Now;
        if (_noticeAt.TryGetValue(key, out var at) && now - at < TimeSpan.FromSeconds(windowSeconds)) return false;
        _noticeAt[key] = now;
        return true;
    }

    private void OnWindowFlash(IntPtr window)
    {
        if (Settings.Safe || !_settings.MirrorNotifications || _demoMedia != null || window == IntPtr.Zero || window == _hwnd) return;
        if (window == Native.GetForegroundWindow()) return;   // you are looking at it
        string name;
        try
        {
            Native.GetWindowThreadProcessId(window, out uint pid);
            using var p = Process.GetProcessById((int)pid);
            name = p.ProcessName;
        }
        catch { return; }
        bool messenger = MessengerProcesses.Any(m => name.Contains(m, StringComparison.OrdinalIgnoreCase));
        if (!messenger && !_settings.MirrorAllApps) return;
        if (!TitleWatchWanted(name) && !_settings.MirrorAllApps) return;   // notifications cover the rest
        NewMessageNotice(name, window);
    }

    // ------------------------------------------------------------------ the unread counter in a messenger's title

    private delegate bool EnumProc(IntPtr h, IntPtr l);
    private static bool EnumWindows(EnumProc cb, IntPtr l)
    {
        foreach (var h in Services.X11Native.ClientList()) if (!cb(h, l)) break;
        return true;
    }

    private readonly Dictionary<IntPtr, int> _titleUnread = [];
    private readonly Dictionary<string, DateTime> _titleGrowthAt = [];
    private readonly Dictionary<uint, string> _titleNames = [];
    private readonly System.Text.StringBuilder _titleBuf = new(300);
    private string? _titleTestProcess;   // tests: a process to treat as a messenger
    private int _titlePolls;

    /// <summary>"Chat – (3)" of Telegram, "(3) Discord | …", "(2) WhatsApp": the number in brackets at either end.</summary>
    internal static int UnreadInTitle(string title)
    {
        var m = System.Text.RegularExpressions.Regex.Match(title, @"^\s*\((\d{1,7})\)|\((\d{1,7})\)\s*$");
        if (!m.Success) return 0;
        return int.Parse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
    }

    /// <summary>
    /// Every two seconds: messengers write the number of unread messages into their window title.
    /// When it grows, a message came. Only that number is used. Runs for the Telegram family
    /// always (its own popups bypass the notification daemon), for the rest only while there
    /// are no desktop notifications to read.
    /// </summary>
    private void WatchMessengerTitles()
    {
        if (Settings.Safe || !_settings.MirrorNotifications || _demoMedia != null) return;
        if (++_titlePolls % 150 == 0) _titleNames.Clear();   // process ids get reused
        var fg = Native.GetForegroundWindow();
        var seen = new List<(IntPtr Window, string App, int Count)>();
        EnumWindows((h, _) =>
        {
            Native.GetWindowThreadProcessId(h, out uint pid);
            if (!_titleNames.TryGetValue(pid, out var name))
            {
                try { using var p = Process.GetProcessById((int)pid); name = p.ProcessName; } catch { name = ""; }
                bool messenger = (MessengerProcesses.Any(m => name.Contains(m, StringComparison.OrdinalIgnoreCase)) && TitleWatchWanted(name))
                                 || name.Equals(_titleTestProcess, StringComparison.OrdinalIgnoreCase);
                _titleNames[pid] = name = messenger ? name : "";
            }
            if (name.Length == 0) return true;
            _titleBuf.Clear();
            Native.GetWindowText(h, _titleBuf, _titleBuf.Capacity);
            if (_titleBuf.Length == 0) return true;
            seen.Add((h, name, UnreadInTitle(_titleBuf.ToString())));
            return true;
        }, IntPtr.Zero);

        foreach (var (window, app, count) in seen)
        {
            bool known = _titleUnread.TryGetValue(window, out int was);
            _titleUnread[window] = count;
            // "nothing unread, now there is" always; growth above zero too (a counter that is
            // never empty — muted channels — used to swallow every real message), but at most
            // one such notice a minute per messenger, so a ticking counter cannot spam the pill
            if (known && count > was && window != fg)
            {
                if (was == 0) NewMessageNotice(app, window);
                else if (!_titleGrowthAt.TryGetValue(NoticeKey(app), out var last) || DateTime.Now - last > TimeSpan.FromSeconds(60))
                {
                    _titleGrowthAt[NoticeKey(app)] = DateTime.Now;
                    NewMessageNotice(app, window);
                }
            }
        }
        if (_titleUnread.Count > 64)
            foreach (var gone in _titleUnread.Keys.Where(k => seen.All(s => s.Window != k)).ToList()) _titleUnread.Remove(gone);
    }

    private void NewMessageNotice(string name, IntPtr window)
    {
        var now = DateTime.Now;
        if (_flashAt.TryGetValue(name, out var at) && now - at < TimeSpan.FromSeconds(8)) return;   // one blink series = one notice
        _flashAt[name] = now;

        var app = ProgressWatcher.Friendly(name);
        RememberSeenApp(app);
        var verdict = NotifyVerdictFor(app);
        if (verdict == NotifyVerdict.Muted) return;   // a muted app: ignored altogether
        if (!ClaimNotice(app)) return;   // the real notification of this message already showed
        _unread++;
        Log.Write("taskbar blink: " + name);
        if (_settings.NotifyDisplay == "system") return;   // the desktop shows it; island only counts
        if (FocusMode.IsOn || verdict == NotifyVerdict.Quiet) return;   // quiet: only the counter grows
        FlashEdge(app);
        FireEventFx(IslandEvent.Notification);
        WhenNotTyping(() =>
        {
            if (_settings.NotifyDisplay == "system") return;   // switched while it waited
            ShowToast("", app, L.T("Новое сообщение"), () => Native.SetForegroundWindow(window),
            new SolidColorBrush(Services.Theme.Parse(NotificationRules.AppColorHex(app)) ?? Color.FromRgb(0x2A, 0xAB, 0xEE)), ms: 4500, keep: true);
        });
    }

    // ------------------------------------------------------------------ the monitor the mouse is on

    private string _otherMonitor = "";
    private DateTime _otherMonitorSince;

    /// <summary>Once a second: with "follow the mouse" on, the folded island hops to the monitor you work on.</summary>
    private void WatchMonitor()
    {
        if (!_settings.FollowMonitor || _settings.LockPosition || _dragging || _hidden || _fullscreenHidden || _mode != Mode.Compact || _liveDemo) return;   // pinned: it stays
        var screens = Screens.All;
        if (screens.Count < 2) return;
        // позиция курсора на Linux доступна только на X11 (Wayland запрещает) — без неё не прыгаем
        if (!Native.GetCursorPos(out var cursor)) return;
        double dpi = Dpi;
        var cur = screens.FirstOrDefault(sc => sc.Bounds.Contains(new PixelPoint(cursor.X, cursor.Y)));
        var mine = screens.FirstOrDefault(sc => sc.Bounds.Contains(new PixelPoint((int)((Left + Width / 2) * dpi), (int)((Top + 20) * dpi))));
        if (cur == null || mine == null) return;
        string curName = cur.DisplayName ?? cur.Bounds.ToString();
        string mineName = mine.DisplayName ?? mine.Bounds.ToString();
        if (curName == mineName) { _otherMonitor = ""; return; }
        var now = DateTime.Now;
        if (_otherMonitor != curName) { _otherMonitor = curName; _otherMonitorSince = now; return; }
        if (now - _otherMonitorSince < TimeSpan.FromSeconds(1.2)) return;   // just passing through
        _otherMonitor = "";

        if (EdgeAnchored)
        {
            // the same edge of the other screen, at the same spot along it: it floats over
            _settings.IslandMonitor = curName;
            _settings.Save();
            GlideToAnchor(fromCurrent: true);
            Kick(3);
            return;
        }

        // the same spot on the other screen: as far from its left edge (as a share of its width), as far from its top
        double share = ((Left + Width / 2) * dpi - mine.Bounds.X) / Math.Max(1, mine.Bounds.Width);
        double down = Math.Clamp(Top * dpi - mine.Bounds.Y, 0, Math.Max(0, cur.Bounds.Height - 160));
        MoveWindow((cur.Bounds.X + share * cur.Bounds.Width) / dpi - Width / 2, (cur.Bounds.Y + down) / dpi);
        ClampPosition();
        SavePosition();
        // it drops in from above, like after being hidden
        _y.Snap(-(Island.Bounds.Height + IslandTopMargin + 30));
        _y.Target = 0;
        Kick(3);
        StartRendering();
    }
}
