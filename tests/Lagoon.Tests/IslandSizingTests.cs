using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public class IslandSizingTests
{
    [Fact]
    public void ShortPageKeepsItsHeight()
    {
        Assert.Equal(500, IslandSizing.ExpandedHeight(500, workAreaHeight: 1040, uiScale: 1, topMargin: 8));
    }

    [Fact]
    public void LongPageStopsAtTheWorkAreaShare()
    {
        // the System page that used to cover the whole screen
        double h = IslandSizing.ExpandedHeight(1900, workAreaHeight: 1040, uiScale: 1, topMargin: 8);
        Assert.Equal(1040 * 0.82 - 8, h, precision: 6);
        Assert.True(h < 1040);
    }

    [Fact]
    public void IslandScaleShrinksTheBudgetInIslandUnits()
    {
        double h = IslandSizing.ExpandedHeight(1900, workAreaHeight: 1040, uiScale: 1.3, topMargin: 8);
        Assert.Equal((1040 * 0.82 - 8) / 1.3, h, precision: 6);
    }

    [Fact]
    public void TinyWorkAreaStillGetsAUsableIsland()
    {
        Assert.Equal(360 * 0.82 - 8, IslandSizing.ExpandedHeight(900, workAreaHeight: 360, uiScale: 1, topMargin: 8), precision: 6);
        Assert.Equal(200, IslandSizing.ExpandedHeight(200, workAreaHeight: 360, uiScale: 1, topMargin: 8));
    }
}
