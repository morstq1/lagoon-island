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
        ["telegram", "discord", "viber", "whatsapp", "signal", "slack", "teams", "skype", "vk", "messenger", "element", "zoom"];

    internal static bool IsTelegram(string? displayName, string? appUserModelId) =>
        (displayName ?? "").Contains("telegram", StringComparison.OrdinalIgnoreCase) ||
        (displayName ?? "").Contains("телеграм", StringComparison.OrdinalIgnoreCase) ||
        (appUserModelId ?? "").Contains("telegram", StringComparison.OrdinalIgnoreCase);

    internal static bool IsMessenger(string? displayName, string? appUserModelId) =>
        IsTelegram(displayName, appUserModelId) || Messengers.Any(m =>
            (displayName ?? "").Contains(m, StringComparison.OrdinalIgnoreCase));

    private readonly HashSet<uint> _seen = [];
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
                if (!_seen.Add(n.Id)) continue;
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
            if (!_seen.Add(n.Id) || !_primed) continue;
            try
            {
                string app = "", id = "";
                try { app = n.AppInfo?.DisplayInfo?.DisplayName ?? ""; } catch { /* use AUMID */ }
                try { id = n.AppInfo?.AppUserModelId ?? ""; } catch { /* desktop identity can be unavailable */ }
                if (app.Contains("Lagoon", StringComparison.OrdinalIgnoreCase) || id.Contains("Lagoon", StringComparison.OrdinalIgnoreCase)) continue;
                if (!allApps && !IsMessenger(app, id)) continue;
                if (IsTelegram(app, id) && !IsTelegram(app, null)) app = "Telegram";

                var binding = n.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
                var texts = binding?.GetTextElements().Select(t => t.Text).Where(t => !string.IsNullOrWhiteSpace(t)).ToList() ?? [];
                var title = texts.FirstOrDefault() ?? app;
                var body = string.Join(" · ", texts.Skip(1));

                BitmapImage? logo = null;
                try
                {
                    var stream = n.AppInfo!.DisplayInfo.GetLogo(new global::Windows.Foundation.Size(64, 64));
                    using var ras = await stream.OpenReadAsync();
                    using var s = ras.AsStreamForRead();
                    using var ms = new MemoryStream();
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
        if (_seen.Count > 500) _seen.IntersectWith(list.Select(n => n.Id));
        return result;
    }
}
