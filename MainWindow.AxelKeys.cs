using System.Runtime.InteropServices;
using System.Windows.Threading;
using Lagoon.Services;

namespace Lagoon;

/// <summary>
/// The Axel Keys listener (3.1.0): Axel Keys broadcasts "AxelKeys.Event.v1" when it
/// fixes something — wParam says only the kind (typo / layout / spaces / other) and
/// its state (on / paused / closing); the text itself never travels. The island shows
/// a short note crediting Axel Keys, and Lagoon's own fixing rests while Axel Keys is
/// on (the signal, not the process list, decides). A broadcast "AxelKeys.Query.v1"
/// asks for the state at start and every ~30 s; silence for a second means not running.
/// The listener sits on the island's top-level window (broadcasts never reach
/// HWND_MESSAGE windows), with ChangeWindowMessageFilterEx so an elevated Axel Keys
/// can still reach a non-elevated island.
/// </summary>
public partial class MainWindow
{
    // RegisterWindowMessage is declared with the shell hook (MainWindow.Activity.cs)
    [DllImport("user32.dll")]
    private static extern bool ChangeWindowMessageFilterEx(IntPtr hwnd, uint msg, uint action, IntPtr filter);
    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    private const uint MSGFLT_ALLOW = 1;
    private static readonly IntPtr HWND_BROADCAST = new(0xFFFF);

    private int _axelEventMsg, _axelQueryMsg;
    private DispatcherTimer? _axelQueryTimer, _axelSilenceTimer, _axelNoticeTimer;
    private AxelEvent _axelPendingNotice = AxelEvent.Unknown;
    private DateTime _axelNoticeAt = DateTime.MinValue;

    /// <summary>From OnSourceInitialized: the top-level window exists now.</summary>
    private void InitAxelKeys()
    {
        if (_hwnd == IntPtr.Zero || _axelEventMsg != 0) return;
        try
        {
            _axelEventMsg = (int)RegisterWindowMessage(AxelKeys.EventMessageName);
            _axelQueryMsg = (int)RegisterWindowMessage(AxelKeys.QueryMessageName);
            if (_axelEventMsg == 0) return;
            ChangeWindowMessageFilterEx(_hwnd, (uint)_axelEventMsg, MSGFLT_ALLOW, IntPtr.Zero);
            _axelQueryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            _axelQueryTimer.Tick += (_, _) => QueryAxelKeys();
            _axelQueryTimer.Start();
            QueryAxelKeys();
        }
        catch (Exception ex) { Log.Write("axel keys listener: " + ex.GetType().Name); }
    }

    private void QueryAxelKeys()
    {
        if (_axelQueryMsg == 0 || Settings.Safe) return;
        SupportedApps.Axel.OnQuery(DateTime.Now);
        PostMessage(HWND_BROADCAST, (uint)_axelQueryMsg, IntPtr.Zero, IntPtr.Zero);
        _axelSilenceTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
        _axelSilenceTimer.Stop();
        _axelSilenceTimer.Tick -= AxelSilenceTick;
        _axelSilenceTimer.Tick += AxelSilenceTick;
        _axelSilenceTimer.Start();
    }

    private void AxelSilenceTick(object? sender, EventArgs e)
    {
        _axelSilenceTimer?.Stop();
        if (SupportedApps.Axel.OnQuerySilence(DateTime.Now)) RefreshAxelStatus();
    }

    /// <summary>From WndProc: an Axel Keys broadcast arrived. True when it was ours.</summary>
    private bool OnAxelMessage(int msg, IntPtr wParam)
    {
        if (_axelEventMsg == 0 || msg != _axelEventMsg) return false;
        var e = AxelKeys.Map(wParam.ToInt64());
        SupportedApps.Axel.OnEvent(e, DateTime.Now);
        if (AxelKeys.IsCorrection(e)) ShowAxelCorrection(e);
        else RefreshAxelStatus();
        return true;
    }

    /// <summary>
    /// A short note by the island: the kind of fix, credited to Axel Keys, never the
    /// text. Fast typing must not queue notes up: at most one pop per ~0.9 s, and the
    /// latest correction is the one that shows.
    /// </summary>
    private void ShowAxelCorrection(AxelEvent e)
    {
        if (!_settings.AxelShowFixes || Settings.Safe) return;
        _axelPendingNotice = e;
        double since = (DateTime.Now - _axelNoticeAt).TotalMilliseconds;
        if (since >= 900) { PopAxelNotice(); return; }
        _axelNoticeTimer ??= new DispatcherTimer();
        _axelNoticeTimer.Stop();
        _axelNoticeTimer.Interval = TimeSpan.FromMilliseconds(900 - since);
        _axelNoticeTimer.Tick -= AxelNoticeTick;
        _axelNoticeTimer.Tick += AxelNoticeTick;
        _axelNoticeTimer.Start();
    }

    private void AxelNoticeTick(object? sender, EventArgs e)
    {
        _axelNoticeTimer?.Stop();
        PopAxelNotice();
    }

    private void PopAxelNotice()
    {
        if (_axelPendingNotice == AxelEvent.Unknown) return;
        var e = _axelPendingNotice;
        _axelPendingNotice = AxelEvent.Unknown;
        _axelNoticeAt = DateTime.Now;
        ShowKeyPill("\uE70F", AxelKeys.CorrectionLabel(e), null, null, kind: "axel");
    }
}
