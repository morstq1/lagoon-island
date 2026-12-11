using System.Diagnostics;
using System.IO;

namespace Lagoon.Services;

/// <summary>
/// The portable copy updating itself. The island downloads the new zip, unpacks it to a temp
/// folder and starts the unpacked Lagoon.exe with --apply-update; that helper (this code)
/// waits for the old island to exit, copies the new files over the island's folder and
/// starts the island again. Nobody has to close anything by hand.
/// </summary>
public static class PortableUpdate
{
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

            // files can stay locked a moment after the process ends (WebView2 children, antivirus)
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
        try { Process.Start(Path.Combine(target, "Lagoon.exe")); }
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
