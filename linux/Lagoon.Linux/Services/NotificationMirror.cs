using System.Collections.Concurrent;
using System.Diagnostics;
using Avalonia.Media.Imaging;

namespace Lagoon.Services;

/// <summary>
/// Reads desktop notifications so messages from Telegram, Discord, Viber…
/// can be shown on the island. Linux notifications go through
/// org.freedesktop.Notifications on the session bus; dbus-monitor watches
/// the Notify calls (no permission dance, but also no history from before
/// we started — HistoryAsync is our own buffer of what we saw). Apps that
/// bypass the notification daemon (some Electron builds) are not seen;
/// that is stated, not hidden.
/// </summary>
public sealed class NotificationMirror
{
    public sealed record Message(string App, string Title, string Body, Bitmap? Logo);

    private static readonly string[] Messengers =
        ["telegram", "ayugram", "kotatogram", "64gram", "discord", "viber", "whatsapp", "signal", "slack", "teams", "skype", "vk", "messenger", "element", "zoom", "max"];

    private readonly ConcurrentQueue<Message> _queue = new();
    private readonly List<Entry> _history = [];
    private readonly object _historyLock = new();
    private Process? _monitor;
    private int _busy;
    private string _lastProblem = "";

    public bool Available { get; private set; }

    public string? Hint => LinuxEnv.Has("dbus-monitor") ? null : LinuxEnv.Hint("dbus-monitor", "dbus-bin");

    /// <summary>Banners are switched off desktop-wide: notifications still arrive, just not shown by the desktop.</summary>
    private static volatile bool _centerDisabled;
    private static long _centerAt;
    private static int _centerBusy;

    /// <summary>
    /// Cached and non-blocking (called from UI paths): a synchronous gsettings with a 3 s
    /// timeout froze the island when DConf was slow. Background probe at most every 30 s.
    /// </summary>
    public static bool CenterDisabled()
    {
        long now = Environment.TickCount64;
        if (now - Interlocked.Read(ref _centerAt) >= 30_000
            && Interlocked.Exchange(ref _centerBusy, 1) == 0)
        {
            Interlocked.Exchange(ref _centerAt, now);
            _ = Task.Run(() =>
            {
                try
                {
                    if (!LinuxEnv.Has("gsettings")) { _centerDisabled = false; return; }
                    var r = LinuxEnv.Run("gsettings", ["get", "org.gnome.desktop.notifications", "show-banners"], 3000);
                    if (r.Ok) _centerDisabled = r.Out.Trim().Equals("false", StringComparison.OrdinalIgnoreCase);
                }
                catch { /* keep the last known value */ }
                finally { Interlocked.Exchange(ref _centerBusy, 0); }
            });
        }
        return _centerDisabled;
    }

    public Task<bool> InitAsync()
    {
        if (_monitor != null) return Task.FromResult(Available);
        if (!LinuxEnv.Has("dbus-monitor"))
        {
            Available = false;
            Log.Write("notification listener: dbus-monitor not installed");
            return Task.FromResult(false);
        }
        try
        {
            var psi = new ProcessStartInfo(LinuxEnv.Which("dbus-monitor")!)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
            };
            psi.ArgumentList.Add("--session");
            psi.ArgumentList.Add("interface='org.freedesktop.Notifications',member='Notify'");
            _monitor = Process.Start(psi);
            Available = _monitor != null;
            if (_monitor != null) _ = Task.Run(() => ReadLoop(_monitor));
        }
        catch (Exception e)
        {
            Available = false;
            Log.Write("notification listener: " + e.GetType().Name + ": " + e.Message);
        }
        return Task.FromResult(Available);
    }

    private void ReadLoop(Process monitor)
    {
        try
        {
            var parser = new NotifyParser();
            string? line;
            while ((line = monitor.StandardOutput.ReadLine()) != null)
            {
                var msg = parser.Feed(line);
                if (msg == null) continue;
                if (msg.App.Contains("Lagoon", StringComparison.OrdinalIgnoreCase)) continue;
                _queue.Enqueue(msg);
                lock (_historyLock)
                {
                    _history.Add(new Entry(msg.App, msg.Title, msg.Body, DateTime.Now));
                    if (_history.Count > 100) _history.RemoveRange(0, _history.Count - 100);
                }
            }
        }
        catch (Exception e) { Problem("dbus-monitor stopped: " + e.Message); }
        Available = false;
        _monitor = null;
    }

    /// <summary>Parses dbus-monitor's text form of Notify(app, replaces, icon, summary, body, …).</summary>
    internal sealed class NotifyParser
    {
        private List<string>? _strings;
        private int _stage;   // strings seen in this call: app, icon, summary, body

        public Message? Feed(string line)
        {
            var t = line.Trim();
            if (t.StartsWith("method call", StringComparison.Ordinal)
                && t.Contains("member=Notify", StringComparison.Ordinal))
            {
                _strings = [];
                _stage = 0;
                return null;
            }
            if (_strings == null) return null;
            if (t.StartsWith("string \"", StringComparison.Ordinal) && _stage < 4)
            {
                _strings.Add(Unescape(t[8..].TrimEnd('"')));
                _stage++;
                if (_stage == 4)
                {
                    var msg = new Message(_strings[0], _strings[2].Length > 0 ? _strings[2] : _strings[0],
                        _strings[3], ShellIcons.ByName(_strings[1], 64) as Bitmap);
                    _strings = null;
                    return msg;
                }
                return null;
            }
            if (t.StartsWith("method call", StringComparison.Ordinal) || t.StartsWith("signal", StringComparison.Ordinal))
                _strings = null;
            return null;
        }

        internal static string Unescape(string s) => s
            .Replace("\\n", "\n").Replace("\\t", "\t").Replace("\\\"", "\"").Replace("\\\\", "\\");
    }

    /// <summary>Test: logs what the listener sees.</summary>
    public async Task DebugPollAsync()
    {
        foreach (var m in await PollAsync(allApps: true))
            Log.Write($"notiftest: app='{m.App}' title='{m.Title}'");
    }

    public sealed record Entry(string App, string Title, string Body, DateTime At);

    /// <summary>What we have seen since start, newest first (the daemon keeps no readable history for us).</summary>
    public Task<List<Entry>> HistoryAsync(int max = 30)
    {
        lock (_historyLock)
            return Task.FromResult(_history.OrderByDescending(e => e.At).Take(max).ToList());
    }

    /// <summary>New notifications since the last call. Any thread.</summary>
    public Task<List<Message>> PollAsync(bool allApps)
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return Task.FromResult(new List<Message>());
        try
        {
            var result = new List<Message>();
            while (_queue.TryDequeue(out var m))
            {
                if (!allApps && !Messengers.Any(x => m.App.Contains(x, StringComparison.OrdinalIgnoreCase))) continue;
                result.Add(m);
            }
            return Task.FromResult(result);
        }
        finally { Volatile.Write(ref _busy, 0); }
    }

    private void Problem(string what)
    {
        if (what != _lastProblem) Log.Write("notification listener: " + what);
        _lastProblem = what;
    }
}
