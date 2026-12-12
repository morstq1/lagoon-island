using System.IO;
using Microsoft.Win32;

namespace Lagoon.Services;

/// <summary>
/// Startup programs control: the Run registry keys and the Startup folders, with the same
/// StartupApproved on/off switch Task Manager uses. Nothing is disabled silently — the UI asks
/// first, and the entry itself is never deleted, only approved/disapproved. Scheduled tasks are
/// honestly not listed (Windows does not mark which of them are "startup" programs).
/// </summary>
public static class AutostartList
{
    public sealed record Entry(string Name, string Command, string Source, bool Enabled, bool CanToggle);

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedRun = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ApprovedFolder = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";

    /// <summary>StartupApproved value: first byte 2 = enabled, 3 = disabled (pure, unit-tested).</summary>
    public static bool IsApproved(byte[]? value) => value == null || value.Length == 0 || value[0] != 3;

    public static byte[] ApprovedValue(bool enabled) =>
        enabled ? [2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0] : [3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    public static List<Entry> List()
    {
        var result = new List<Entry>();
        foreach (var (root, source, canToggle) in new[]
                 {
                     (Registry.CurrentUser, "реестр (ваш пользователь)", true),
                     (Registry.LocalMachine, "реестр (все пользователи)", false),
                 })
        {
            try
            {
                using var run = root.OpenSubKey(RunKey);
                using var approved = Registry.CurrentUser.OpenSubKey(ApprovedRun);
                if (run == null) continue;
                foreach (var name in run.GetValueNames())
                {
                    if (name.Length == 0) continue;
                    var cmd = run.GetValue(name)?.ToString() ?? "";
                    bool enabled = IsApproved(approved?.GetValue(name) as byte[]);
                    result.Add(new Entry(name, cmd, source, enabled, canToggle));
                }
            }
            catch (Exception e) { Log.Write("autostart list: " + e.Message); }
        }
        foreach (var (folder, source) in new[]
                 {
                     (Environment.GetFolderPath(Environment.SpecialFolder.Startup), "папка «Автозагрузка»"),
                     (Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "папка «Автозагрузка» (все)"),
                 })
        {
            try
            {
                if (!Directory.Exists(folder)) continue;
                using var approved = Registry.CurrentUser.OpenSubKey(ApprovedFolder);
                foreach (var file in Directory.GetFiles(folder))
                {
                    var name = Path.GetFileName(file);
                    if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    bool enabled = IsApproved(approved?.GetValue(name) as byte[]);
                    result.Add(new Entry(name, file, source, enabled, true));
                }
            }
            catch (Exception e) { Log.Write("autostart folder: " + e.Message); }
        }
        return result.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Flip the StartupApproved switch for an entry. Returns false when Windows refused.</summary>
    public static bool SetEnabled(Entry entry, bool enabled)
    {
        try
        {
            var keyPath = entry.Source.StartsWith("папка") ? ApprovedFolder : ApprovedRun;
            using var key = Registry.CurrentUser.CreateSubKey(keyPath);
            key.SetValue(entry.Name, ApprovedValue(enabled), RegistryValueKind.Binary);
            return true;
        }
        catch (Exception e) { Log.Write("autostart toggle: " + e.Message); return false; }
    }
}
