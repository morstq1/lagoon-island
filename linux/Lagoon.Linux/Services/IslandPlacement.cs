namespace Lagoon.Services;

/// <summary>Where the island lives: the classic top centre, a side edge, or on the taskbar.</summary>
public enum IslandPlace { Top, Left, Right, Taskbar }

/// <summary>Which screen edge a strip (the taskbar) sits on.</summary>
public enum ScreenEdge { Top, Bottom, Left, Right }

/// <summary>
/// The geometry of the island's place, in device-independent pixels, kept apart from the window
/// so it can be tested without one. The island is anchored to an edge of the monitor it is on:
/// folded, it hugs that edge; opened, it grows away from it (inward from a side, up from the
/// taskbar) and is clamped inside the work area, so no size ever leaves the screen. Along the
/// edge it sits at <c>offset</c> (0…1, a share of the edge's length), which a drag along the
/// edge changes and which survives resolution and monitor changes.
/// </summary>
public static class IslandPlacement
{
    /// <summary>The gap between the island and the screen edge it hugs.</summary>
    public const double EdgeMargin = 8;

    /// <summary>A rectangle in DIPs (a monitor's bounds, its work area, the island itself).</summary>
    public readonly record struct RectD(double Left, double Top, double Width, double Height)
    {
        public double Right => Left + Width;
        public double Bottom => Top + Height;
        public double CenterX => Left + Width / 2;
        public double CenterY => Top + Height / 2;
    }

    public static IslandPlace Parse(string? id) => id switch
    {
        "left" => IslandPlace.Left,
        "right" => IslandPlace.Right,
        "taskbar" => IslandPlace.Taskbar,
        _ => IslandPlace.Top,   // "", "top", anything a hand-edited file may hold
    };

    public static string Id(IslandPlace place) => place switch
    {
        IslandPlace.Left => "left",
        IslandPlace.Right => "right",
        IslandPlace.Taskbar => "taskbar",
        _ => "top",
    };

    /// <summary>
    /// The taskbar's strip: what the work area leaves of the monitor. With an auto-hiding
    /// taskbar the work area is the whole monitor and there is no strip to measure, so the
    /// usual place is assumed: the bottom, 48 DIP tall — the pill then sits where the taskbar
    /// rises to, and the rising taskbar slides under it.
    /// </summary>
    public static (RectD Strip, ScreenEdge Edge) TaskbarStrip(RectD bounds, RectD work)
    {
        if (work.Bottom < bounds.Bottom - 1)
            return (new RectD(bounds.Left, work.Bottom, bounds.Width, bounds.Bottom - work.Bottom), ScreenEdge.Bottom);
        if (work.Top > bounds.Top + 1)
            return (new RectD(bounds.Left, bounds.Top, bounds.Width, work.Top - bounds.Top), ScreenEdge.Top);
        if (work.Left > bounds.Left + 1)
            return (new RectD(bounds.Left, bounds.Top, work.Left - bounds.Left, bounds.Height), ScreenEdge.Left);
        if (work.Right < bounds.Right - 1)
            return (new RectD(work.Right, bounds.Top, bounds.Right - work.Right, bounds.Height), ScreenEdge.Right);
        return (new RectD(bounds.Left, bounds.Bottom - 48, bounds.Width, 48), ScreenEdge.Bottom);
    }

    /// <summary>
    /// Where an island of this visual size (DIPs, the size setting already applied) sits.
    /// <paramref name="pillHeight"/> is the folded pill's visual height: on the taskbar the
    /// pill is centred in the strip, and that bottom (or top) edge stays put while the island
    /// grows away from the taskbar, so the anchor must not depend on the current height.
    /// </summary>
    public static RectD IslandRect(IslandPlace place, RectD bounds, RectD work, double offset,
        double width, double height, double pillHeight, double margin = EdgeMargin)
    {
        offset = Math.Clamp(offset, 0, 1);
        switch (place)
        {
            case IslandPlace.Left:
                return new RectD(work.Left + margin, AlongY(work, offset, height, margin), width, height);
            case IslandPlace.Right:
                return new RectD(Math.Max(work.Left + margin, work.Right - margin - width),
                    AlongY(work, offset, height, margin), width, height);
            case IslandPlace.Taskbar:
            {
                var (strip, edge) = TaskbarStrip(bounds, work);
                switch (edge)
                {
                    case ScreenEdge.Bottom:
                    {
                        // the pill centred in the strip (flush with its bottom when taller than it),
                        // the island growing up from that fixed bottom edge
                        double bottom = Math.Min(strip.Bottom, strip.Top + (strip.Height + pillHeight) / 2);
                        double y = Math.Max(bounds.Top + margin, bottom - height);
                        return new RectD(AlongX(bounds, offset, width, margin), y, width, height);
                    }
                    case ScreenEdge.Top:
                    {
                        double top = strip.Top + Math.Max(0, (strip.Height - pillHeight) / 2);
                        return new RectD(AlongX(bounds, offset, width, margin), top, width, height);
                    }
                    // a vertical taskbar is narrower than the pill is wide: the island hugs the
                    // work area beside it, exactly like the side places
                    case ScreenEdge.Left:
                        return IslandRect(IslandPlace.Left, bounds, work, offset, width, height, pillHeight, margin);
                    default:
                        return IslandRect(IslandPlace.Right, bounds, work, offset, width, height, pillHeight, margin);
                }
            }
            default:   // Top: the free place, only the anchor maths above is used for the others
                return new RectD(bounds.CenterX - width / 2, bounds.Top + margin, width, height);
        }
    }

    /// <summary>The offset along the edge for an island centre (a drag's landing spot), 0…1.</summary>
    public static double OffsetOf(IslandPlace place, RectD bounds, RectD work, double centerX, double centerY)
    {
        bool vertical = place is IslandPlace.Left or IslandPlace.Right
            || place == IslandPlace.Taskbar && TaskbarStrip(bounds, work).Edge is ScreenEdge.Left or ScreenEdge.Right;
        return vertical
            ? Math.Clamp((centerY - work.Top) / Math.Max(1, work.Height), 0, 1)
            : Math.Clamp((centerX - bounds.Left) / Math.Max(1, bounds.Width), 0, 1);
    }

    /// <summary>The way the island leaves when hidden (and comes back from): out through its edge.</summary>
    public static (double X, double Y) HideDirection(IslandPlace place, RectD bounds, RectD work) => place switch
    {
        IslandPlace.Left => (-1, 0),
        IslandPlace.Right => (1, 0),
        IslandPlace.Taskbar => TaskbarStrip(bounds, work).Edge switch
        {
            ScreenEdge.Top => (0, -1),
            ScreenEdge.Left => (-1, 0),
            ScreenEdge.Right => (1, 0),
            _ => (0, 1),
        },
        _ => (0, -1),
    };

    /// <summary>Top of an island whose centre is at <paramref name="offset"/> of the work height, kept inside it.</summary>
    private static double AlongY(RectD work, double offset, double height, double margin)
    {
        double center = work.Top + offset * work.Height;
        double top = center - height / 2;
        double max = Math.Max(work.Top + margin, work.Bottom - margin - height);
        return Math.Clamp(top, work.Top + margin, max);
    }

    /// <summary>Left of an island whose centre is at <paramref name="offset"/> of the monitor width, kept inside it.</summary>
    private static double AlongX(RectD bounds, double offset, double width, double margin)
    {
        double center = bounds.Left + offset * bounds.Width;
        double left = center - width / 2;
        double max = Math.Max(bounds.Left + margin, bounds.Right - margin - width);
        return Math.Clamp(left, bounds.Left + margin, max);
    }
}
