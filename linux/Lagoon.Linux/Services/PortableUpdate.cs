using System.Diagnostics;
using System.IO;

namespace Lagoon.Services;

/// <summary>
/// The island updating itself from the release archive, without disappearing.
/// <see cref="SwapInPlace"/> renames every running file aside
/// ("Lagoon.lagoon-old"), copies the new version into the freed names while the old
/// island is still on screen showing the update, and the caller then starts the new version
/// and exits. The renamed leftovers are deleted on the next start
/// (<see cref="CleanupOldFiles"/>).
/// The old helper mode (--apply-update, <see cref="Run"/>) is kept for compatibility.
/// </summary>
public static class PortableUpdate
{
    /// <summary>Suffix of a running file renamed aside during the swap.</summary>
    public const string OldSuffix = ".lagoon-old";

    /// <summary>
    /// Copy every staged file into the island's folder, renaming whatever is in the way
    /// aside first. Files that exist only in the target (the uninstaller of an installed
    /// copy, user files) are left alone, except the ones named in
    /// <paramref name="removeRelative"/> — files the previous version's manifest lists and
    /// the new version no longer carries; those are renamed aside too (the next start
    /// deletes them with the other leftovers). On any failure everything renamed is put
    /// back and the exception rethrown — the old version stays whole and runnable.
    /// Returns the renamed-aside files (for tests; production cleanup is by suffix).
    /// </summary>
    public static IReadOnlyList<string> SwapInPlace(string staging, string target,
                                                    IReadOnlyCollection<string>? removeRelative = null)
    {
        var renamed = new List<(string Original, string Aside)>();
        var placed = new List<string>();
        try
        {
            foreach (var file in Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(staging, file);
                var dest = Path.Combine(target, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                if (File.Exists(dest))
                {
                    var aside = dest + OldSuffix;
                    if (File.Exists(aside)) File.Delete(aside);   // leftover of an earlier update
                    File.Move(dest, aside);                       // renaming a running binary is allowed
                    renamed.Add((dest, aside));
                }
                File.Copy(file, dest);
                placed.Add(dest);
            }
            if (removeRelative != null)
                foreach (var relative in removeRelative)
                {
                    var dest = Path.Combine(target, relative.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(dest) || placed.Contains(dest)) continue;
                    var aside = dest + OldSuffix;
                    if (File.Exists(aside)) File.Delete(aside);
                    File.Move(dest, aside);
                    renamed.Add((dest, aside));
                }
        }
        catch
        {
            // put the old version back exactly as it was
            foreach (var dest in placed)
                try { File.Delete(dest); } catch { /* best effort */ }
            foreach (var (original, aside) in renamed)
                try { if (File.Exists(aside)) File.Move(aside, original, overwrite: true); } catch { /* best effort */ }
            throw;
        }
        return renamed.Select(r => r.Aside).ToList();
    }

    /// <summary>
    /// Delete the renamed-aside files of a finished update. Best effort with a few retries.
    /// Never throws.
    /// </summary>
    public static void CleanupOldFiles(string target, int attempts = 10)
    {
        for (int attempt = 0; attempt < attempts; attempt++)
        {
            bool left = false;
            try
            {
                foreach (var file in Directory.EnumerateFiles(target, "*" + OldSuffix, SearchOption.AllDirectories))
                {
                    try { File.Delete(file); }
                    catch { left = true; }
                }
            }
            catch { return; }   // folder gone or unreadable: nothing to clean
            if (!left) return;
            Thread.Sleep(1000);
        }
    }

    /// <summary>Helper mode: --apply-update &lt;staging folder&gt; &lt;island folder&gt; &lt;old island pid&gt;.</summary>
    public static void Run(string staging, string target, int pid)
    {
        try
        {
            try
            {
                using var old = Process.GetProcessById(pid);
                old.WaitForExit(30_000);
            }
            catch { /* already gone */ }

            // files can stay busy a moment after the process ends
            for (int attempt = 0; ; attempt++)
            {
                try { CopyAll(staging, target); break; }
                catch when (attempt < 40) { Thread.Sleep(500); }
            }
        }
        catch (Exception ex)
        {
            Log.Write("portable update: " + ex.Message);
        }
        // whatever happened, the island comes back: new version if the copy worked, old if not
        try
        {
            var exe = new[] { "Lagoon", "LagoonLinux", "lagoon" }
                .Select(n => Path.Combine(target, n)).FirstOrDefault(File.Exists);
            if (exe != null)
            {
                LinuxEnv.Chmod(exe, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                    | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
                    | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
                LinuxEnv.StartDetached(exe, []);
            }
        }
        catch (Exception ex) { Log.Write("portable update relaunch: " + ex.Message); }
    }

    private static void CopyAll(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from))
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite: true);
        foreach (var dir in Directory.EnumerateDirectories(from))
            CopyAll(dir, Path.Combine(to, Path.GetFileName(dir)));
    }
}
