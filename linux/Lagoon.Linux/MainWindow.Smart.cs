using System.Runtime.InteropServices;
using System.Windows.Controls;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The smart island (Settings › Behavior): it watches what you do and fits in.
///  • opens on Home (the main page), unless something live needs attention right now — a running
///    timer, a Discord call, something you just copied — or you folded it only seconds ago;
///  • while you type it doesn't pop open under a passing cursor, and messenger notices wait for a pause;
///  • on a laptop running low on battery it switches to light graphics by itself.
/// Nothing leaves the PC: the habits are counts per tab and hour in the settings file.
/// </summary>
public partial class MainWindow
{
    private bool Smart => _settings.SmartIsland;

    // ------------------------------------------------------------------ open on the right tab

    private DateTime _closedAt = DateTime.MinValue, _copiedAt = DateTime.MinValue;

    /// <summary>The user opens the folded island (hover or click): pick the tab, then open.
    /// Home is the main page: the island opens on Home, unless the user just folded it a few
    /// seconds ago (they want what they left) or something live needs attention right now
    /// (a running timer, a Discord call, something just copied — smart island only).
    /// Learned habits no longer pick the tab: opening on Chats because chats are used most
    /// read as a bug, not as help.</summary>
    /// <summary>The tab chosen in Settings › Behavior as the island's main page
    /// (Home by default; a hidden or unknown tab falls back to Home).</summary>
    private RadioButton StartTabButton() =>
        AllPageTabs.FirstOrDefault(t => t.Name == _settings.StartTab
                                        && !_settings.HiddenTabs.Contains(t.Name)) ?? TabHome;

    private void OpenSmart()
    {
        if ((DateTime.Now - _closedAt).TotalSeconds >= 20)
        {
            var start = StartTabButton();
            // a chosen main page wins; with the default (Home) the smart island
            // may still open on what needs attention right now
            var tab = start != TabHome ? start
                    : Smart ? SmartTab() ?? TabHome : TabHome;
            if (tab.IsChecked != true) tab.IsChecked = true;
        }
        Expand();
    }

    /// <summary>Which live tab needs attention right now, or null for Home.</summary>
    private RadioButton? SmartTab()
    {
        var score = new Dictionary<RadioButton, double>();
        void Add(RadioButton t, double s) => score[t] = score.GetValueOrDefault(t) + s;

        // what's going on right now (habits and playing music do not count: Home stays home)
        if (_timer.Active) Add(TabTimer, _timer.Running ? 3.2 : 2.2);
        if (_discordInCall) Add(TabSystem, 2.4);
        if ((DateTime.Now - _copiedAt).TotalSeconds < 25) Add(TabClip, 2.6);

        if (score.Count == 0) return null;
        var best = score.MaxBy(kv => kv.Value);
        return best.Value >= 0.6 ? best.Key : null;
    }

    // ------------------------------------------------------------------ learning the habits

    private readonly Dictionary<string, double> _openSecs = [];

    /// <summary>Every second (from SlowTick): time spent on each tab while open; when it folds, remember the main one.</summary>
    private void TrackHabits()
    {
        if (_mode == Mode.Expanded && !_liveDemo && _demoMedia == null)
        {
            var tab = PageTabs.FirstOrDefault(t => t.IsChecked == true);
            if (tab != null) _openSecs[tab.Name] = _openSecs.GetValueOrDefault(tab.Name) + 1;
            return;
        }
        if (_openSecs.Count == 0) return;
        _closedAt = DateTime.Now;
        var main = _openSecs.MaxBy(kv => kv.Value);
        _openSecs.Clear();
        if (main.Value < 3 || !Smart) return;   // a glance, not a use
        if (!_settings.TabHabits.TryGetValue(main.Key, out var hours) || hours.Length != 24)
            _settings.TabHabits[main.Key] = hours = new int[24];
        hours[DateTime.Now.Hour] = Math.Min(hours[DateTime.Now.Hour] + 1, 500);
        _settings.Save();
    }

    private void ResetHabits_Click(object sender, RoutedEventArgs e)
    {
        _settings.TabHabits.Clear();
        _settings.Save();
        ShowToast("", L.T("Привычки забыты"), L.T("Остров начнёт учиться заново"));
    }

    // ------------------------------------------------------------------ typing

    [StructLayout(LayoutKind.Sequential)] private struct LastInput { public uint Size, Time; }
    // Linux: время последнего ввода из XScreenSaver idle (Wayland — неизвестно, честно false)
    private static bool GetLastInputInfo(ref LastInput li)
    {
        long idle = Services.X11Native.IdleMs();
        if (idle < 0) return false;
        li.Time = (uint)Math.Max(0, Environment.TickCount64 - idle);
        return true;
    }

    private uint _lastInputSeen;
    private Native.POINT _lastCursorSeen;
    private DateTime _typedAt = DateTime.MinValue;
    private readonly List<Action> _deferred = [];
    private DateTime _deferredNextAt;

    /// <summary>Typing right now: input came in while the mouse stood still (the keyboard, not the mouse).</summary>
    private bool Typing => Smart && (DateTime.Now - _typedAt).TotalSeconds < 2.0;

    /// <summary>Every 250 ms: notice typing; when it pauses, show what waited.</summary>
    private void WatchTyping()
    {
        var li = new LastInput { Size = 8 };
        Native.GetCursorPos(out var c);
        if (GetLastInputInfo(ref li) && li.Time != _lastInputSeen)
        {
            bool mouseStill = c.X == _lastCursorSeen.X && c.Y == _lastCursorSeen.Y;
            if (mouseStill && _lastInputSeen != 0) _typedAt = DateTime.Now;
            _lastInputSeen = li.Time;
        }
        _lastCursorSeen = c;
        // 2.21.0: deferred notices show one at a time, 5 s apart — a burst of Telegram
        // messages no longer overwrites itself in a single tick
        if (_deferred.Count > 0 && !Typing && _mode != Mode.Toast && DateTime.UtcNow >= _deferredNextAt)
        {
            var next = _deferred[0];
            _deferred.RemoveAt(0);
            _deferredNextAt = DateTime.UtcNow.AddSeconds(5);
            next();
        }
    }

    /// <summary>A notice that can wait until you stop typing (messages); urgent ones show at once.</summary>
    private void WhenNotTyping(Action show)
    {
        if (Typing || _mode == Mode.Toast || _deferred.Count > 0 || DateTime.UtcNow < _deferredNextAt)
        {
            if (_deferred.Count < 100) _deferred.Add(show);
        }
        else
        {
            _deferredNextAt = DateTime.UtcNow.AddSeconds(5);
            show();
        }
    }

    // ------------------------------------------------------------------ battery

    private bool _batterySaver;

    /// <summary>Every 30 s: on battery with 20 % or less, light graphics turn on by themselves (and off when charging).</summary>
    private void WatchBattery()
    {
        bool saver = false;
        if (Smart && ControlCenter.Battery() is { } b) saver = !b.Charging && b.Percent <= 20;
        if (saver == _batterySaver) return;
        _batterySaver = saver;
        Log.Write("battery saver " + (saver ? "on: light graphics" : "off"));
        ApplyGlass(); UpdateAuraVisibility(); ApplyScene();
        if (saver) ShowToast("", L.T("Мало заряда — облегчённая графика"), L.T("Эффекты вернутся, когда подключите зарядку"));
    }
}
