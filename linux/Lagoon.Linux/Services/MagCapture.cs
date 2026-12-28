using System.IO;
using Avalonia;

namespace Lagoon.Services;

/// <summary>
/// A picture of the screen WITHOUT one window (the island). On Windows the
/// Magnification API did that; Linux has no equivalent a client can rely on:
/// Wayland compositors deliberately hide other windows, and on X11 excluding
/// one window means re-compositing everything under it by hand (XComposite
/// redirect + manual stacking), which breaks with every compositor quirk.
/// So this is an honest stub: Works=false, captures return null, and the
/// glass falls back to the blurred wallpaper (WallpaperService) — the same
/// fallback Windows used when the magnifier gave no picture. The crash-guard
/// API stays so the Check page keeps compiling and behaving.
/// </summary>
public static class MagCapture
{
    private static string GuardDir => LinuxEnv.ConfigDir;
    private static string PendingFile => Path.Combine(GuardDir, "magnifier.pending");
    private static string DisabledFile => Path.Combine(GuardDir, "magnifier.disabled");

    /// <summary>Test and picture runs (killed at will) leave no marker behind.</summary>
    public static bool UseGuard { get; set; } = true;

    /// <summary>Switched off because an earlier run died inside the magnifier (never on Linux).</summary>
    public static bool CrashedBefore { get; private set; }

    /// <summary>A normal exit.</summary>
    public static void MarkClean()
    {
        if (!UseGuard) return;
        try { File.Delete(PendingFile); }
        catch (Exception e) { Log.Write("glass (magnifier): guard: " + e.Message); }
    }

    /// <summary>The Check page's "Try again" — there is nothing to retry on Linux, kept for the API.</summary>
    public static void TryAgain()
    {
        try { File.Delete(DisabledFile); }
        catch (Exception e) { Log.Write("glass (magnifier): guard: " + e.Message); }
        CrashedBefore = false;
    }

    /// <summary>Tests: the size of the picture handed over last (none on Linux).</summary>
    public static (int W, int H) LastSize => (0, 0);

    /// <summary>False: no capture-without-one-window on Linux (see the class summary).</summary>
    public static bool? Works => false;

    /// <summary>Always null on Linux; the glass uses the wallpaper blur instead.</summary>
    public static Task<byte[]?> CaptureAsync(IntPtr exclude, PixelRect r, int w, int h, byte[]? buffer) =>
        Task.FromResult<byte[]?>(null);

    /// <summary>Tests: the same, waiting for the picture.</summary>
    public static byte[]? Capture(IntPtr exclude, PixelRect r, int w, int h, byte[]? buffer) => null;
}
