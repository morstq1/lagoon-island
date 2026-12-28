using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Lagoon.Services;

/// <summary>
/// Long jobs of other programs, read from what they already show everyone: a percentage in the window title
/// ("45% — Копирование" of Dolphin/Nautilus, "45% Extracting" of Ark/file-roller, encoders, backup tools…).
/// Only titles are read (X11); nothing is sent to or changed in those programs.
/// On Wayland titles of other apps are not visible, so nothing is found — honestly.
/// </summary>
public sealed partial class ProgressWatcher
{
    public sealed record Job(IntPtr Window, string App, int Percent, DateTime Since, int First);

    // browsers put page titles there ("50% off…"): never a job
    private static readonly string[] Skip =
        ["chrome", "chromium", "msedge", "firefox", "librewolf", "opera", "brave", "browser", "vivaldi",
         "yandex", "telegram", "discord", "lagoon", "zen", "floorp", "waterfox"];

    [GeneratedRegex(@"^\s*\D{0,24}?(\d{1,3})(?:[.,]\d+)?\s?%|(\d{1,3})(?:[.,]\d+)?\s?%\s*$")]
    private static partial Regex Percent();

    private readonly Dictionary<IntPtr, Job> _jobs = [];
    private readonly Dictionary<uint, string> _names = [];
    private readonly uint _self = (uint)Environment.ProcessId;

    /// <summary>The job to show (the one that started last), or null.</summary>
    public Job? Current { get; private set; }

    /// <summary>A job that reached the end and closed its window: its program name.</summary>
    public event Action<string>? Finished;

    /// <summary>Screenshots and tests: pretend a job is running (null: none).</summary>
    public void Demo(string? app, int percent) => Current = app == null ? null : new Job(IntPtr.Zero, app, percent, DateTime.Now, 0);

    /// <summary>Tests and tools: Scan and Apply in one go, on the calling thread.</summary>
    public void Poll() => Apply(Scan());

    /// <summary>The windows showing a percentage right now. Safe on a background thread.</summary>
    public Dictionary<IntPtr, (string App, int Pct)> Scan()
    {
        var found = new Dictionary<IntPtr, (string App, int Pct)>();
        foreach (var h in X11Native.ClientList())
        {
            if (!X11Native.IsMapped(h)) continue;
            var title = Native.WindowText(h);
            if (title.Length < 2 || title.Length > 200 || title.IndexOf('%') < 0) continue;
            var m = Percent().Match(title);
            if (!m.Success) continue;
            int pct = int.Parse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
            if (pct > 100) continue;
            uint pid = (uint)X11Native.WindowPid(h);
            if (pid == _self || pid == 0) continue;
            var app = AppName(pid);
            if (app.Length == 0 || Skip.Any(s => app.Contains(s, StringComparison.OrdinalIgnoreCase))) continue;
            found[h] = (app, pct);
        }
        if (_names.Count > 200) _names.Clear();
        return found;
    }

    /// <summary>Takes a Scan's result: jobs that ended, the one to show. On the UI thread (Finished fires there).</summary>
    public void Apply(Dictionary<IntPtr, (string App, int Pct)> found)
    {
        var now = DateTime.Now;
        foreach (var gone in _jobs.Keys.Where(k => !found.ContainsKey(k)).ToList())
        {
            var j = _jobs[gone];
            _jobs.Remove(gone);
            if (j.Percent >= 90 && j.Percent != j.First && now - j.Since > TimeSpan.FromSeconds(4)) Finished?.Invoke(j.App);
        }
        foreach (var (h, f) in found)
            _jobs[h] = _jobs.TryGetValue(h, out var old) ? old with { Percent = f.Pct } : new Job(h, f.App, f.Pct, now, f.Pct);

        // a number that never moves is not a job (a document called "100% cotton"): it must change first
        Current = _jobs.Values.Where(j => j.Percent != j.First)
                              .OrderByDescending(j => j.Since).FirstOrDefault();
    }

    private string AppName(uint pid)
    {
        if (_names.TryGetValue(pid, out var n)) return n;
        try
        {
            using var p = Process.GetProcessById((int)pid);
            n = p.ProcessName;
        }
        catch { n = ""; }
        return _names[pid] = n;
    }

    /// <summary>"dolphin" → what a person calls it.</summary>
    public static string Friendly(string process) => process.ToLowerInvariant() switch
    {
        "explorer" or "dolphin" or "nautilus" or "nemo" or "thunar" or "pcmanfm" or "caja" => L.T("Файлы"),
        "7zg" or "7zfm" or "7z" or "7zz" => "7-Zip",
        "winrar" => "WinRAR",
        "ark" => "Ark",
        "file-roller" or "org.gnome.fileroller" => "File Roller",
        "handbrake" or "ghb" => "HandBrake",
        "steam" or "steamwebhelper" => "Steam",
        _ => process.Length > 0 ? char.ToUpper(process[0]) + process[1..] : process,
    };
}
