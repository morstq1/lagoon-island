using System.IO;

namespace Lagoon.Services;

/// <summary>What the folder widget can honestly say about its folder.</summary>
public enum FolderWidgetStatus
{
    /// <summary>No folder chosen yet.</summary>
    NotChosen,
    /// <summary>The folder is there and was read (it may still be empty).</summary>
    Ok,
    /// <summary>Deleted, on a drive that is gone, or not readable: say so, never crash.</summary>
    Unavailable,
}

/// <summary>One thing in the folder: a file or a subfolder.</summary>
public sealed record FolderWidgetEntry(string Path, string Name, bool IsFolder);

/// <summary>
/// A reading of the folder: its state, the entries (subfolders first, then by name), and how many there
/// are in all. The scan stops at <see cref="FolderWidgetFiles.ScanCap"/> entries, so the total of a huge
/// folder is a lower bound and is flagged as such.
/// </summary>
public sealed record FolderWidgetListing(
    FolderWidgetStatus Status,
    IReadOnlyList<FolderWidgetEntry> Entries,
    int Total,
    bool TotalIsLowerBound);

/// <summary>Reading the folder widget's folder (pure file-system work, unit-tested).</summary>
public static class FolderWidgetFiles
{
    /// <summary>Entries read at most: a folder with more is shown truncated, with the rest counted.</summary>
    public const int ScanCap = 2000;

    /// <summary>
    /// The top level of the folder, the way the file manager shows it: hidden things (dotfiles) are left out,
    /// subfolders come before files, names sort case-insensitively. Any failure — the folder deleted,
    /// the drive unplugged, no permission — is <see cref="FolderWidgetStatus.Unavailable"/>, not a throw.
    /// </summary>
    public static FolderWidgetListing Scan(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return new FolderWidgetListing(FolderWidgetStatus.NotChosen, [], 0, false);
        var entries = new List<FolderWidgetEntry>();
        bool more = false;
        try
        {
            if (!Directory.Exists(path))
                return new FolderWidgetListing(FolderWidgetStatus.Unavailable, [], 0, false);
            foreach (var info in new DirectoryInfo(path).EnumerateFileSystemInfos())
            {
                try
                {
                    if ((info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                }
                catch { continue; }   // one unreadable entry must not hide the rest
                if (entries.Count >= ScanCap) { more = true; break; }
                entries.Add(new FolderWidgetEntry(info.FullName, info.Name,
                    (info.Attributes & FileAttributes.Directory) != 0));
            }
        }
        catch (Exception)
        {
            // unreadable halfway: what was read is still true, nothing read means unavailable
            if (entries.Count == 0)
                return new FolderWidgetListing(FolderWidgetStatus.Unavailable, [], 0, false);
        }
        entries.Sort((a, b) =>
        {
            int byKind = b.IsFolder.CompareTo(a.IsFolder);
            if (byKind != 0) return byKind;
            int byName = string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            return byName != 0 ? byName : string.Compare(a.Name, b.Name, StringComparison.Ordinal);
        });
        return new FolderWidgetListing(FolderWidgetStatus.Ok, entries, entries.Count, more);
    }

    /// <summary>The folder's own name for the widget's title ("/" and the like keep their whole path).</summary>
    public static string DisplayName(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string name = Path.GetFileName(trimmed);
        return name.Length > 0 ? name : path;
    }
}
