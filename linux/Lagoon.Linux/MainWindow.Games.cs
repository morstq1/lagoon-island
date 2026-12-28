using System.Runtime.InteropServices;
using System.Windows;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// Game mode extras (FPS) and folding the open island away when you click somewhere else.
/// </summary>
public partial class MainWindow
{
    private readonly FpsMeter _fps = new();
    private uint _gamePid;
    private string _gamePidName = "", _gamePidPath = "";

    /// <summary>Is the full-screen window in front a program that gets the FPS pill (not a browser, Explorer, or — in "only listed" mode — an unlisted program)?</summary>
    private bool IsGameWindow(IntPtr fg) => IsGameWindow(fg, _settings.GameStatsOnlyListed);

    private bool IsGameWindow(IntPtr fg, bool onlyListed)
    {
        if (fg == IntPtr.Zero || Native.GetWindowThreadProcessId(fg, out uint pid) == 0) return !onlyListed;
        if (pid != _gamePid)
        {
            _gamePid = pid;
            try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); _gamePidName = p.ProcessName; }
            catch (Exception e) { _gamePidName = ""; Log.Write($"game: no name for pid {pid}: {e.Message}"); }
            _gamePidPath = Native.ProcessPath(pid);
        }
        return FpsMeter.CountsAsGame(_gamePidName, _gamePidPath, onlyListed, _settings.GameStatsApps);
    }

    /// <summary>
    /// A game fills the screen in front, whatever the settings. Anything the island takes from the screen or redraws
    /// goes through the same composition as the game's frames: no pictures for the glass, no waves, no equaliser.
    /// </summary>
    private bool _gameFront;
    private string? _gameText;

    private void SetGameFront(bool on)
    {
        if (on == _gameFront) return;
        _gameFront = on;
        _gameText = null;
        Log.Write("game in front: " + (on ? "glass and music effects rest" : "back to normal"));
        CaptureFrost();
        SetEqualizer(!on && _lastMedia?.IsPlaying == true);
        if (!on && _lastMedia?.IsPlaying == true) StartRendering();
    }

    private void OnGameModeChanged(bool game)
    {
        if (game && !IsToolRun) _fps.Start();
        else _fps.Stop();
        UpdateAuraVisibility();
    }

    /// <summary>The text of the game pill: FPS of the game in front (when we may read it) and the load.</summary>
    private int? _demoFps;

    private string GameStatsText(SystemStats.Snapshot s)
    {
        if (_liveDemo && _demoFps is int df)
        {
            var r = Random.Shared;
            return $"{df + r.Next(-4, 4)} FPS · CPU {38 + r.Next(-4, 5)}% · GPU {88 + r.Next(-3, 4)}%";
        }
        int? fps = null;
        var fg = Native.GetForegroundWindow();
        if (fg != IntPtr.Zero && Native.GetWindowThreadProcessId(fg, out var pid) != 0)
            fps = _fps.Running ? _fps.FpsOf((int)pid) : FpsMeter.FromHelper((int)pid);
        return fps is int f
            ? $"{f} FPS · CPU {s.Cpu:0}% · GPU {s.Gpu:0}%"
            : $"CPU {s.Cpu:0}% · GPU {s.Gpu:0}% · RAM {s.Ram:0}%";
    }

    // ------------------------------------------------------------------ settings: FPS access

    private void RefreshFpsAccess()
    {
        if (IsToolRun) return;
        bool ok = _fps.Running || FpsMeter.HelperAlive() || ProbeFps();
        FpsStatus.Text = ok
            ? L.T("Счётчик FPS работает: в играх он появится в пилюле")
            : L.T("Чтобы видеть FPS в играх, нужно один раз разрешить доступ");
        FpsGrantButton.IsVisible = !(ok);
    }

    private static bool ProbeFps()
    {
        using var probe = new FpsMeter();
        bool ok = probe.Start();
        probe.Stop();
        return ok;
    }

    private void FpsGrant_Click(object sender, RoutedEventArgs e)
    {
        // one "Yes" in the Windows prompt: FPS works right away (a helper measures it until Lagoon closes),
        // and from the next sign-in Lagoon reads it by itself, without the helper
        if (!FpsMeter.StartHelper())
        {
            ShowToast("\uE7BA", L.T("Доступ не выдан"), L.T("Windows попросит подтверждение — нажмите «Да»"));
            return;
        }
        FpsStatus.Text = L.T("Включаю счётчик FPS…");
        FpsGrantButton.IsVisible = false;
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            for (int i = 0; i < 20 && !FpsMeter.HelperAlive(); i++) await Task.Delay(500);
            if (FpsMeter.HelperAlive()) ShowToast("\uE7FC", L.T("FPS включён"), L.T("Выходить из Windows не нужно"));
            RefreshFpsAccess();
        });
    }

    // ------------------------------------------------------------------ click outside to close

    // Linux: кнопки мыши из XQueryPointer mask (Button1=0x100, Button3=0x400); Wayland — честно 0
    private static short GetAsyncKeyState(int key)
    {
        uint mask = Services.X11Native.PointerMask();
        bool down = key switch { 0x01 => (mask & 0x100) != 0, 0x02 => (mask & 0x400) != 0, _ => false };
        return down ? unchecked((short)0x8000) : (short)0;
    }
    private static IntPtr WindowFromPoint(Native.POINT p) => Native.WindowFromPoint(p);

    private bool _mouseWasDown;
    /// <summary>Test runs that hold the island open while you keep using the mouse (--run glassbench).</summary>
    private static bool NoClickOutside;

    /// <summary>~30 times a second: a click anywhere outside the open island folds it back.</summary>
    private void CheckClickOutside(Native.POINT cursor)
    {
        bool down = (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0;
        bool pressed = down && !_mouseWasDown;
        _mouseWasDown = down;
        if (!pressed || NoClickOutside || _mode != Mode.Expanded || _dragging || _fakeCursor != null || !IsLoaded) return;

        Point tl, br;
        try
        {
            tl = Island.PointToScreenDip(new Point(0, 0));
            br = Island.PointToScreenDip(new Point(Island.Bounds.Width, Island.Bounds.Height));
        }
        catch { return; }
        if (cursor.X >= tl.X && cursor.X <= br.X && cursor.Y >= tl.Y && cursor.Y <= br.Y) return;

        // our own pop-ups (menus, dialogs, the screenshot editor) don't count as "elsewhere"
        var under = WindowFromPoint(cursor);
        if (under != IntPtr.Zero && Native.GetWindowThreadProcessId(under, out var pid) != 0 && pid == Environment.ProcessId) return;

        if (AppSearchPanel.IsVisible) _ = ToggleAppSearch(false);
        _pinnedOpen = false;
        SetMode(Mode.Compact);
    }
}
