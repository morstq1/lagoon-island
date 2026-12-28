namespace Lagoon.Services;

/// <summary>
/// Installed as a package (AppImage / Flatpak / Snap) or as a plain program.
/// A packaged copy is updated and removed by its package route, so the
/// island's own updater and uninstall button step aside — the same role the
/// Microsoft Store package played on Windows.
/// </summary>
public static class AppPackage
{
    public static bool IsPackaged { get; } =
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("APPIMAGE"))
        || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FLATPAK_ID"))
        || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SNAP"));
}
