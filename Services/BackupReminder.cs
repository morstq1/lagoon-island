using System.IO;

namespace Lagoon.Services;

/// <summary>
/// Backup reminder + one-button copy. Nothing is copied or deleted silently:
/// the island only reminds, and copies when the user presses the button.
/// </summary>
public static class BackupReminder
{
    public static bool IsDue(DateTime? last, int periodDays, DateTime now) =>
        last == null || now - last.Value >= TimeSpan.FromDays(Math.Max(1, periodDays));

    public static int DaysSince(DateTime? last, DateTime now) =>
        last == null ? -1 : Math.Max(0, (int)(now - last.Value).TotalDays);

    public static DateTime? ParseLast(string iso) =>
        DateTime.TryParse(iso, null, System.Globalization.DateTimeStyles.RoundtripKind, out var d) ? d : null;

    /// <summary>Copies every file of the folders into dest\Lagoon-backup-YYYY-MM-DD-HHmm, reporting progress.</summary>
    public static async Task<(int Files, long Bytes, string Target)> CopyAsync(
        IReadOnlyList<string> folders, string dest, Action<int, int> progress, CancellationToken ct = default)
    {
        string target = Path.Combine(dest, "Lagoon-backup-" + DateTime.Now.ToString("yyyy-MM-dd-HHmm"));
        var all = new List<(string Src, string Dst)>();
        foreach (string folder in folders)
        {
            if (!Directory.Exists(folder)) continue;
            string rootName = new DirectoryInfo(folder).Name;
            foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(folder, file);
                all.Add((file, Path.Combine(target, rootName, rel)));
            }
        }
        int done = 0;
        long bytes = 0;
        foreach (var (src, dst) in all)
        {
            ct.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            await using var input = File.OpenRead(src);
            await using var output = File.Create(dst);
            await input.CopyToAsync(output, ct);
            bytes += input.Length;
            progress(++done, all.Count);
        }
        return (done, bytes, target);
    }
}
