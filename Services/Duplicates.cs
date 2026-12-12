using System.IO;
using System.Security.Cryptography;

namespace Lagoon.Services;

/// <summary>
/// Duplicate files in the user's own folders: grouped by size first, then confirmed by SHA-256,
/// so same-size different files are never called duplicates. Deletion is the caller's job and
/// only ever to the Recycle Bin after confirmation. System folders are never scanned.
/// </summary>
public static class Duplicates
{
    public sealed record Group(long Size, IReadOnlyList<string> Files)
    {
        /// <summary>Bytes freed by keeping one copy.</summary>
        public long Saving => Size * (Files.Count - 1);
    }

    public static string[] DefaultFolders() =>
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
    ];

    /// <summary>Group paths by identical content hash (pure given the hash function, unit-tested).</summary>
    public static List<Group> GroupByHash(IEnumerable<(string Path, long Size)> files,
        Func<string, string> hashOf)
    {
        var result = new List<Group>();
        foreach (var bySize in files.Where(f => f.Size > 0).GroupBy(f => f.Size))
        {
            if (bySize.Count() < 2) continue;
            foreach (var byHash in bySize.GroupBy(f => hashOf(f.Path)))
                if (byHash.Count() > 1)
                    result.Add(new Group(bySize.Key, byHash.Select(f => f.Path).ToList()));
        }
        return result.OrderByDescending(g => g.Saving).ToList();
    }

    public static async Task<List<Group>> ScanAsync(IProgress<string>? status = null,
        CancellationToken cancel = default)
    {
        var files = new List<(string, long)>();
        foreach (var folder in DefaultFolders())
        {
            if (!Directory.Exists(folder)) continue;
            status?.Report(L.F("Сканирую {0}…", Path.GetFileName(folder)));
            try
            {
                foreach (var f in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                {
                    cancel.ThrowIfCancellationRequested();
                    try { files.Add((f, new FileInfo(f).Length)); } catch { /* vanished mid-scan */ }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception e) { Log.Write("duplicates scan: " + e.Message); }
        }
        status?.Report(L.T("Сравниваю содержимое…"));
        return await Task.Run(() => GroupByHash(files, HashFile), cancel);
    }

    private static string HashFile(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(fs));
        }
        catch { return "unreadable:" + path; }   // never groups with anything
    }
}
