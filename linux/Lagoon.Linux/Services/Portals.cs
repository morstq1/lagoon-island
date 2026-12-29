using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace Lagoon.Services;

/// <summary>
/// xdg-desktop-portal through gdbus (no extra dependency): which portal
/// interfaces this desktop actually offers, and the Screenshot portal as the
/// first way to take an explicit screenshot on Wayland (grim / X11 stay as
/// fallbacks in CaptureService). The portal may ask the user for permission —
/// that is the desktop's call, and a refusal is reported, never worked around.
/// </summary>
internal static class Portals
{
    private static readonly Dictionary<string, bool> Cache = new();
    private static readonly object Gate = new();
    private static int _probing;

    /// <summary>Fired (background thread) when the first probe lands and the cache is real.</summary>
    public static event Action? Probed;

    public static bool HasGdbus => LinuxEnv.Has("gdbus");

    /// <summary>
    /// Does org.freedesktop.portal.Desktop offer this interface here? Never blocks the
    /// caller: the gdbus introspect (4 s timeout) used to run under a lock on the UI thread
    /// during hotkey registration and froze the island on GNOME. Until the background probe
    /// lands this answers false and <see cref="Probed"/> fires when the truth is known.
    /// </summary>
    public static bool Available(string iface)
    {
        lock (Gate)
        {
            if (Cache.TryGetValue(iface, out var hit)) return hit;
        }
        Prewarm();
        return false;
    }

    /// <summary>Start the one background probe now (idempotent).</summary>
    public static void Prewarm()
    {
        if (Interlocked.Exchange(ref _probing, 1) == 1) return;
        _ = Task.Run(() =>
        {
            string all = "";
            try
            {
                if (HasGdbus && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS")))
                {
                    var r = LinuxEnv.Run("gdbus",
                        ["introspect", "--session", "--dest", "org.freedesktop.portal.Desktop",
                         "--object-path", "/org/freedesktop/portal/desktop"], 4000);
                    if (r.Ok) all = r.Out;
                }
            }
            catch { /* no portal: every interface stays unavailable */ }
            lock (Gate)
            {
                foreach (var iface in new[]
                         {
                             "org.freedesktop.portal.Screenshot",
                             "org.freedesktop.portal.GlobalShortcuts",
                             "org.freedesktop.portal.ScreenCast",
                         })
                    Cache[iface] = all.Contains(iface, StringComparison.Ordinal);
            }
            try { Probed?.Invoke(); } catch { /* a listener must not kill the probe */ }
        });
    }

    public static bool ScreenshotAvailable => Available("org.freedesktop.portal.Screenshot");
    public static bool GlobalShortcutsAvailable => Available("org.freedesktop.portal.GlobalShortcuts");
    public static bool ScreenCastAvailable => Available("org.freedesktop.portal.ScreenCast");

    /// <summary>Parse a portal Request.Response line from `gdbus monitor` output:
    /// (response code, results text) or null when the line is something else.</summary>
    internal static (uint Code, string Results, string Token)? ParseResponse(string line)
    {
        // /org/freedesktop/portal/desktop/request/1_234/lagoonshot1: org.freedesktop.portal.Request.Response (uint32 0, {'uri': <'file:///tmp/x.png'>})
        var m = Regex.Match(line,
            @"/request/[^/]+/(?<token>[^:]+): org\.freedesktop\.portal\.Request\.Response \(uint32 (?<code>\d+), (?<results>.*)\)\s*$");
        if (!m.Success) return null;
        return (uint.Parse(m.Groups["code"].Value), m.Groups["results"].Value, m.Groups["token"].Value);
    }

    internal static string? ResultString(string results, string key)
    {
        var m = Regex.Match(results, $@"'{Regex.Escape(key)}': <'(?<v>[^']*)'>");
        return m.Success ? m.Groups["v"].Value : null;
    }

    /// <summary>
    /// One portal request: start `gdbus monitor`, make the call, wait for the
    /// matching Response. Returns the results text, or null (refused / no portal /
    /// timeout). The monitor is always stopped.
    /// </summary>
    internal static async Task<string?> RequestAsync(string method, string[] args, string token, int timeoutMs = 30000)
    {
        if (!HasGdbus) return null;
        var monitor = LinuxEnv.StartPiped("gdbus",
            ["monitor", "--session", "--dest", "org.freedesktop.portal.Desktop"]);
        if (monitor == null) return null;
        try
        {
            var response = Task.Run(() =>
            {
                string? line;
                while ((line = monitor.StandardOutput.ReadLine()) != null)
                {
                    var parsed = ParseResponse(line);
                    if (parsed is { } p && p.Token == token)
                        return p.Code == 0 ? p.Results : null;
                }
                return (string?)null;
            });
            await Task.Delay(250);   // let the monitor subscribe before the call
            var callArgs = new List<string>
            {
                "call", "--session", "--dest", "org.freedesktop.portal.Desktop",
                "--object-path", "/org/freedesktop/portal/desktop", "--method", method,
            };
            callArgs.AddRange(args);
            var call = await LinuxEnv.RunAsync("gdbus", callArgs, 10000);
            if (!call.Ok)
            {
                Log.Write($"portal {method}: {call.Err.Trim()}");
                return null;
            }
            var done = await Task.WhenAny(response, Task.Delay(timeoutMs));
            return done == response ? await response : null;
        }
        catch (Exception ex)
        {
            Log.Write($"portal {method}: {ex.Message}");
            return null;
        }
        finally
        {
            try { monitor.Kill(entireProcessTree: true); } catch { /* already gone */ }
            monitor.Dispose();
        }
    }

    /// <summary>
    /// Screenshot through the portal (whole desktop; the compositor decides what
    /// that means). Returns the PNG path the portal saved, or null.
    /// </summary>
    public static async Task<string?> ScreenshotAsync()
    {
        if (!ScreenshotAvailable) return null;
        string token = "lagoonshot" + Guid.NewGuid().ToString("N")[..8];
        var results = await RequestAsync("org.freedesktop.portal.Screenshot.Screenshot",
            ["", $"{{'interactive': <false>, 'handle_token': <'{token}'>}}"], token);
        var uri = results == null ? null : ResultString(results, "uri");
        if (uri == null) return null;
        try
        {
            var path = new Uri(uri).LocalPath;
            return File.Exists(path) ? path : null;
        }
        catch { return null; }
    }
}
