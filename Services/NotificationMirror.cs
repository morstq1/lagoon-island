using System.IO;
using System.Windows.Media.Imaging;
using global::Windows.UI.Notifications;
using global::Windows.UI.Notifications.Management;

namespace Lagoon.Services;

/// <summary>
/// Reads Windows notifications (with the user's permission) so messages from Telegram, Discord, Viber…
/// can be shown on the island.
/// </summary>
public sealed class NotificationMirror
{
    public sealed record Message(string App, string Title, string Body, BitmapImage? Logo);

    private static readonly string[] Messengers =
        ["telegram", "ayugram", "kotatogram", "64gram", "discord", "viber", "whatsapp", "signal", "slack", "teams", "skype", "vk", "messenger", "element", "zoom", "max"];

    private readonly Dictionary<uint, string> _seen = [];   // id -> fingerprint: a replaced toast (same id, new text) is a new message
    private bool _primed;
    private UserNotificationListener? _listener;
    private int _busy;
    private string _lastProblem = "";

    public bool Available { get; private set; }

    /// <summary>
    /// The Windows notification center is switched off by a policy (often set by "tweak" tools): Windows then
    /// keeps no notifications at all, so there is nothing to read.
    /// </summary>
    public static bool CenterDisabled()
    {
        foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
        {
            try
            {
                using var k = root.OpenSubKey(@"Software\Policies\Microsoft\Windows\Explorer");
                if (k?.GetValue("DisableNotificationCenter") is int v && v != 0) return true;
            }
            catch { /* no access to the policy: not disabled */ }
        }
        return false;
    }

    public async Task<bool> InitAsync()
    {
        try
        {
            _listener = UserNotificationListener.Current;
            var status = await _listener.RequestAccessAsync();
            Available = status == UserNotificationListenerAccessStatus.Allowed;
        }
        catch (Exception e)
        {
            Available = false;
            Log.Write("notification listener: " + e.GetType().Name + ": " + e.Message);
        }
        return Available;
    }

    /// <summary>Test: logs what the listener sees, step by step.</summary>
    public async Task DebugPollAsync()
    {
        try
        {
            var list = await _listener!.GetNotificationsAsync(NotificationKinds.Toast);
            foreach (var n in list)
            {
                if (_seen.ContainsKey(n.Id)) continue; _seen[n.Id] = "";
                string app = "?", step = "appinfo";
                try
                {
                    app = n.AppInfo?.DisplayInfo?.DisplayName ?? "(null)";
                    step = "binding";
                    var b = n.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
                    var texts = b?.GetTextElements().Select(t => t.Text).ToList() ?? [];
                    Log.Write($"notiftest: #{n.Id} app='{app}' texts={texts.Count}");
                }
                catch (Exception e) { Log.Write($"notiftest: #{n.Id} app='{app}' failed at {step}: {e.GetType().Name} {e.Message}"); }
            }
        }
        catch (Exception e) { Log.Write("notiftest: list failed: " + e.Message); }
    }

    public sealed record Entry(string App, string Title, string Body, DateTime At);

    /// <summary>
    /// Everything Windows still holds in its notification center, newest first. Empty when access is not
    /// allowed — the caller shows the honest "no access" screen then, not a fake list.
    /// </summary>
    public async Task<List<Entry>> HistoryAsync(int max = 30)
    {
        var result = new List<Entry>();
        if (!Available || _listener == null) return result;
        IReadOnlyList<UserNotification> list;
        try { list = await _listener.GetNotificationsAsync(NotificationKinds.Toast); }
        catch (Exception e) { Problem("history: " + e.Message); return result; }
        foreach (var n in list)
        {
            try
            {
                var app = n.AppInfo?.DisplayInfo?.DisplayName ?? "";
                var binding = n.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
                var texts = binding?.GetTextElements().Select(t => t.Text).Where(t => !string.IsNullOrWhiteSpace(t)).ToList() ?? [];
                result.Add(new Entry(app, texts.FirstOrDefault() ?? app, string.Join(" · ", texts.Skip(1)), n.CreationTime.LocalDateTime));
            }
            catch (Exception e) { Problem("a history entry: " + e.GetType().Name); }
        }
        return result.OrderByDescending(e => e.At).Take(max).ToList();
    }

    /// <summary>
    /// New notifications since the last call (the first call only remembers what is already there). Any thread;
    /// a call while another one is still reading returns nothing.
    /// </summary>
    public async Task<List<Message>> PollAsync(bool allApps)
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return [];
        try { return await ReadNewAsync(allApps); }
        finally { Volatile.Write(ref _busy, 0); }
    }

    /// <summary>A failure is logged once, not every two seconds.</summary>
    private void Problem(string what)
    {
        if (what != _lastProblem) Log.Write("notification listener: " + what);
        _lastProblem = what;
    }

    private async Task<List<Message>> ReadNewAsync(bool allApps)
    {
        var result = new List<Message>();
        if (!Available || _listener == null) return result;

        IReadOnlyList<UserNotification> list;
        try { list = await _listener.GetNotificationsAsync(NotificationKinds.Toast); }
        catch (Exception e) { Problem("list: " + e.Message); return result; }

        foreach (var n in list)
        {
            try
            {
                var app = n.AppInfo?.DisplayInfo?.DisplayName ?? "";
                var binding = n.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
                var texts = binding?.GetTextElements().Select(t => t.Text).Where(t => !string.IsNullOrWhiteSpace(t)).ToList() ?? [];
                var title = texts.FirstOrDefault() ?? app;
                var body = string.Join(" · ", texts.Skip(1));
                // Telegram replaces the toast of a chat instead of adding a new one, and Windows
                // may keep the same notification id: dedup by id alone swallowed every message
                // after the first. The fingerprint (creation time + text) makes a replaced
                // toast a new message again, while an unchanged one stays seen.
                string fingerprint = n.CreationTime.UtcTicks + "|" + title + "|" + body;
                if (_seen.TryGetValue(n.Id, out var was) && was == fingerprint) continue;
                _seen[n.Id] = fingerprint;
                if (!_primed) continue;
                if (app.Contains("Lagoon", StringComparison.OrdinalIgnoreCase)) continue;
                if (!allApps && !Messengers.Any(m => app.Contains(m, StringComparison.OrdinalIgnoreCase))) continue;

                BitmapImage? logo = null;
                try
                {
                    var stream = n.AppInfo!.DisplayInfo.GetLogo(new global::Windows.Foundation.Size(64, 64));
                    using var ras = await stream.OpenReadAsync();
                    using var s = ras.AsStreamForRead();
                    var ms = new MemoryStream();
                    await s.CopyToAsync(ms);
                    ms.Position = 0;
                    logo = new BitmapImage();
                    logo.BeginInit();
                    logo.CacheOption = BitmapCacheOption.OnLoad;
                    logo.DecodePixelWidth = 64;   // the badge is tiny; never decode a full-size logo
                    logo.StreamSource = ms;
                    logo.EndInit();
                    logo.Freeze();
                }
                catch { logo = null; }

                result.Add(new Message(app, title, body, logo));
            }
            catch (Exception e) { Problem("a notification: " + e.GetType().Name + ": " + e.Message); }
        }
        _primed = true;
        if (_seen.Count > 500) { var alive = list.Select(n => n.Id).ToHashSet(); foreach (var id in _seen.Keys.Where(id => !alive.Contains(id)).ToList()) _seen.Remove(id); }
        return result;
    }
}
