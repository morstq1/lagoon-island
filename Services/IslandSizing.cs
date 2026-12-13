namespace Lagoon.Services;

/// <summary>
/// How tall the open island may grow. A long page (System, Files…) used to stretch the island over the
/// whole screen: the page was measured with no ceiling and there was no scrolling. Now the island stops
/// at a share of the work area and the page scrolls inside it.
/// </summary>
public static class IslandSizing
{
    /// <summary>The open island never takes more than this share of the work area's height.</summary>
    public const double MaxWorkAreaShare = 0.82;

    /// <summary>
    /// The island height for a page that wants <paramref name="contentHeight"/> island units, on a screen
    /// whose work area is <paramref name="workAreaHeight"/> device-independent pixels tall. The island is
    /// drawn at <paramref name="uiScale"/> and hangs <paramref name="topMargin"/> below the screen edge,
    /// so both are taken off the budget before it is turned back into island units.
    /// </summary>
    public static double ExpandedHeight(double contentHeight, double workAreaHeight, double uiScale, double topMargin)
    {
        if (contentHeight <= 0) return contentHeight;
        double scale = uiScale > 0 ? uiScale : 1;
        double cap = (workAreaHeight * MaxWorkAreaShare - topMargin) / scale;
        // a tiny work area still gets a usable island, never taller than the page itself
        cap = Math.Max(cap, Math.Min(contentHeight, 320));
        return Math.Min(contentHeight, cap);
    }
}
