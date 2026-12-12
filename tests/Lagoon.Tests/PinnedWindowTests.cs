using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

/// <summary>The pin frame geometry: strips hug the window and never leave the monitor.</summary>
public class PinnedWindowTests
{
    private static readonly PinFrameGeometry.Rect Monitor = new(0, 0, 1920, 1080);

    [Fact]
    public void StripsHugTheWindowFromOutside()
    {
        var strips = PinFrameGeometry.Strips(new PinFrameGeometry.Rect(100, 100, 900, 700), Monitor);
        Assert.Equal(8, strips.Length);
        // core top sits just above the window, core bottom just below it
        Assert.Equal(new PinFrameGeometry.Rect(97, 97, 903, 100), strips[0]);
        Assert.Equal(new PinFrameGeometry.Rect(97, 700, 903, 703), strips[1]);
        Assert.Equal(new PinFrameGeometry.Rect(97, 100, 100, 700), strips[2]);
        Assert.Equal(new PinFrameGeometry.Rect(900, 100, 903, 700), strips[3]);
        // glow outside the core
        Assert.Equal(91, strips[4].Top);
        Assert.Equal(709, strips[5].Bottom);
        Assert.Equal(91, strips[6].Left);
        Assert.Equal(909, strips[7].Right);
    }

    [Fact]
    public void MaximizedWindowFrameStaysOnScreen()
    {
        // a maximized window fills the monitor: outside strips would be
        // invisible, so every strip must land inside the monitor instead
        var strips = PinFrameGeometry.Strips(Monitor, Monitor);
        foreach (var s in strips)
        {
            Assert.True(s.Left >= Monitor.Left && s.Top >= Monitor.Top, s.ToString());
            Assert.True(s.Right <= Monitor.Right && s.Bottom <= Monitor.Bottom, s.ToString());
            Assert.True(s.Width > 0 && s.Height > 0, s.ToString());
        }
    }

    [Fact]
    public void WindowAtScreenEdgeKeepsFrameVisible()
    {
        var strips = PinFrameGeometry.Strips(new PinFrameGeometry.Rect(0, 200, 800, 900), Monitor);
        foreach (var s in strips)
            Assert.True(s.Left >= 0 && s.Right <= Monitor.Right, s.ToString());
        Assert.Equal(0, strips[2].Left);   // left core inside the edge
    }

    [Fact]
    public void PinResultCarriesTheErrorCode()
    {
        Assert.True(PinResult.Success.Ok);
        var fail = PinResult.Fail(5);
        Assert.False(fail.Ok);
        Assert.Equal(5, fail.Error);
    }
}
