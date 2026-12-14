using System.IO;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

/// <summary>
/// The island's place: anchored to a side it opens inward, on the taskbar it opens up,
/// and no size or offset ever leaves the work area.
/// </summary>
[Collection("settings file")]   // the round-trip test points Settings.FilePath at a temp file
public class IslandPlacementTests
{
    // a 1920×1080 monitor, taskbar 48 tall at the bottom
    private static readonly IslandPlacement.RectD Bounds = new(0, 0, 1920, 1080);
    private static readonly IslandPlacement.RectD Work = new(0, 0, 1920, 1032);
    private const double PillH = 36;

    private static IslandPlacement.RectD Rect(IslandPlace place, double offset, double w, double h) =>
        IslandPlacement.IslandRect(place, Bounds, Work, offset, w, h, PillH);

    [Fact]
    public void ParseKnowsTheFourPlacesAndForgivesTheRest()
    {
        Assert.Equal(IslandPlace.Top, IslandPlacement.Parse("top"));
        Assert.Equal(IslandPlace.Left, IslandPlacement.Parse("left"));
        Assert.Equal(IslandPlace.Right, IslandPlacement.Parse("right"));
        Assert.Equal(IslandPlace.Taskbar, IslandPlacement.Parse("taskbar"));
        Assert.Equal(IslandPlace.Top, IslandPlacement.Parse(""));
        Assert.Equal(IslandPlace.Top, IslandPlacement.Parse(null));
        Assert.Equal(IslandPlace.Top, IslandPlacement.Parse("ceiling"));
        foreach (var place in Enum.GetValues<IslandPlace>())
            Assert.Equal(place, IslandPlacement.Parse(IslandPlacement.Id(place)));
    }

    [Fact]
    public void LeftPillHugsTheEdgeAndOpensInward()
    {
        var pill = Rect(IslandPlace.Left, 0.5, 240, PillH);
        Assert.Equal(8, pill.Left);
        Assert.Equal(Work.CenterY, pill.CenterY);

        var open = Rect(IslandPlace.Left, 0.5, 684, 600);
        Assert.Equal(pill.Left, open.Left);          // the anchored edge does not move
        Assert.Equal(pill.CenterY, open.CenterY);    // it grows both ways from the pill's middle
        Assert.True(open.Right <= Work.Right);
    }

    [Fact]
    public void RightPillHugsTheEdgeAndOpensInward()
    {
        var pill = Rect(IslandPlace.Right, 0.5, 240, PillH);
        Assert.Equal(Work.Right - 8, pill.Right);

        var open = Rect(IslandPlace.Right, 0.5, 684, 600);
        Assert.Equal(pill.Right, open.Right);
        Assert.Equal(pill.CenterY, open.CenterY);
        Assert.True(open.Left >= Work.Left);
    }

    [Fact]
    public void SideIslandAtTheEndsOfTheEdgeStaysOnScreenWhenItOpens()
    {
        foreach (var place in new[] { IslandPlace.Left, IslandPlace.Right })
        foreach (var offset in new[] { 0.0, 0.02, 0.98, 1.0 })
        {
            var open = Rect(place, offset, 684, 800);
            Assert.True(open.Top >= Work.Top + 8, $"{place} at {offset}: top {open.Top}");
            Assert.True(open.Bottom <= Work.Bottom - 8, $"{place} at {offset}: bottom {open.Bottom}");
        }
    }

    [Fact]
    public void TaskbarPillSitsCentredInTheStripAndOpensUp()
    {
        var pill = Rect(IslandPlace.Taskbar, 0.5, 240, PillH);
        Assert.Equal(Bounds.CenterX, pill.CenterX);
        Assert.Equal(1032 + 24, pill.CenterY);   // the middle of the 48-tall strip

        var open = Rect(IslandPlace.Taskbar, 0.5, 684, 600);
        Assert.Equal(pill.Bottom, open.Bottom);  // grows up from the pill's bottom edge
        Assert.Equal(pill.CenterX, open.CenterX);
        Assert.True(open.Top >= Work.Top);
    }

    [Fact]
    public void TaskbarIslandSlidesAlongAndStaysInside()
    {
        var left = Rect(IslandPlace.Taskbar, 0, 684, 600);
        Assert.Equal(8, left.Left);
        var right = Rect(IslandPlace.Taskbar, 1, 684, 600);
        Assert.Equal(Bounds.Right - 8, right.Right);
    }

    [Fact]
    public void AutoHideTaskbarStillGetsTheBottomStrip()
    {
        var (strip, edge) = IslandPlacement.TaskbarStrip(Bounds, Bounds);   // work area = whole monitor
        Assert.Equal(ScreenEdge.Bottom, edge);
        Assert.Equal(Bounds.Bottom - 48, strip.Top);

        var pill = IslandPlacement.IslandRect(IslandPlace.Taskbar, Bounds, Bounds, 0.5, 240, PillH, PillH);
        Assert.Equal(Bounds.Bottom - 24, pill.CenterY);
    }

    [Fact]
    public void TopTaskbarOpensDownward()
    {
        var work = new IslandPlacement.RectD(0, 48, 1920, 1032);
        var pill = IslandPlacement.IslandRect(IslandPlace.Taskbar, Bounds, work, 0.5, 240, PillH, PillH);
        Assert.Equal(24, pill.CenterY);
        var open = IslandPlacement.IslandRect(IslandPlace.Taskbar, Bounds, work, 0.5, 684, 600, PillH);
        Assert.Equal(pill.Top, open.Top);
    }

    [Fact]
    public void SideTaskbarAnchorsBesideItLikeASidePlace()
    {
        var work = new IslandPlacement.RectD(56, 0, 1864, 1080);   // taskbar on the left
        var pill = IslandPlacement.IslandRect(IslandPlace.Taskbar, Bounds, work, 0.5, 240, PillH, PillH);
        Assert.Equal(56 + 8, pill.Left);
        Assert.Equal(work.CenterY, pill.CenterY);
    }

    [Fact]
    public void OffsetRoundTripsThroughTheCentre()
    {
        foreach (var place in new[] { IslandPlace.Left, IslandPlace.Right, IslandPlace.Taskbar })
        {
            var rect = Rect(place, 0.3, 240, PillH);
            double back = IslandPlacement.OffsetOf(place, Bounds, Work, rect.CenterX, rect.CenterY);
            Assert.Equal(0.3, back, precision: 6);
        }
        // a landing spot off the edge clamps instead of wrapping
        Assert.Equal(0, IslandPlacement.OffsetOf(IslandPlace.Left, Bounds, Work, 0, -500));
        Assert.Equal(1, IslandPlacement.OffsetOf(IslandPlace.Taskbar, Bounds, Work, 99999, 0));
    }

    [Fact]
    public void HideDirectionIsOutThroughItsEdge()
    {
        Assert.Equal((0.0, -1.0), IslandPlacement.HideDirection(IslandPlace.Top, Bounds, Work));
        Assert.Equal((-1.0, 0.0), IslandPlacement.HideDirection(IslandPlace.Left, Bounds, Work));
        Assert.Equal((1.0, 0.0), IslandPlacement.HideDirection(IslandPlace.Right, Bounds, Work));
        Assert.Equal((0.0, 1.0), IslandPlacement.HideDirection(IslandPlace.Taskbar, Bounds, Work));
    }

    [Fact]
    public void SecondMonitorToTheLeftAnchorsInItsOwnCoordinates()
    {
        var bounds = new IslandPlacement.RectD(-1920, 0, 1920, 1080);
        var work = new IslandPlacement.RectD(-1920, 0, 1920, 1032);
        var pill = IslandPlacement.IslandRect(IslandPlace.Right, bounds, work, 0.5, 240, PillH, PillH);
        Assert.Equal(-8, pill.Right);
        var onTaskbar = IslandPlacement.IslandRect(IslandPlace.Taskbar, bounds, work, 0.5, 240, PillH, PillH);
        Assert.Equal(-960, onTaskbar.CenterX);
    }

    [Fact]
    public void ThePlaceSurvivesASettingsRoundTrip()
    {
        var dir = Path.Combine(Path.GetTempPath(), "lagoon-place-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var was = Settings.FilePath;
        try
        {
            Settings.FilePath = Path.Combine(dir, "settings.json");
            new Settings { IslandPosition = "left", IslandEdgeOffset = 0.25, IslandMonitor = @"\\.\DISPLAY2" }.Save();
            var loaded = Settings.Load();
            Assert.Equal("left", loaded.IslandPosition);
            Assert.Equal(0.25, loaded.IslandEdgeOffset);
            Assert.Equal(@"\\.\DISPLAY2", loaded.IslandMonitor);

            // a hand-edited offset out of range is clamped, not trusted
            File.WriteAllText(Settings.FilePath, """{"IslandPosition":"taskbar","IslandEdgeOffset":7}""");
            Assert.Equal(1, Settings.Load().IslandEdgeOffset);
        }
        finally
        {
            Settings.FilePath = was;
            Directory.Delete(dir, true);
        }
    }
}
