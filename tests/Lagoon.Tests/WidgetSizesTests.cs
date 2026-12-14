using System.Windows;
using Lagoon.Services;
using Xunit;

namespace Lagoon.Tests;

public class WidgetSizesTests
{
    [Fact]
    public void Six_sizes_in_cells()
    {
        Assert.Equal(6, WidgetSizes.All.Length);
        Assert.Equal((2, 2), WidgetSizes.Cells('S'));
        Assert.Equal((4, 2), WidgetSizes.Cells('M'));
        Assert.Equal((2, 4), WidgetSizes.Cells('T'));
        Assert.Equal((4, 4), WidgetSizes.Cells('L'));
        Assert.Equal((6, 2), WidgetSizes.Cells('W'));
        Assert.Equal((6, 4), WidgetSizes.Cells('X'));
        // every letter is its own span, and the span names its letter back
        Assert.Equal(6, WidgetSizes.All.Select(WidgetSizes.Cells).Distinct().Count());
        foreach (char letter in WidgetSizes.All)
        {
            var (cols, rows) = WidgetSizes.Cells(letter);
            Assert.Equal(letter, WidgetSizes.Letter(cols, rows));
            Assert.True(WidgetSizes.IsKnown(letter));
        }
    }

    [Fact]
    public void Old_sizes_keep_their_pixels_on_both_grids()
    {
        // S, M and L meant these cards before the six sizes existed; settings with them must not move
        Assert.Equal(160, GridLayout.A.Span(WidgetSizes.Cells('S').Cols));
        Assert.Equal(336, GridLayout.A.Span(WidgetSizes.Cells('M').Cols));
        Assert.Equal(336, GridLayout.A.Span(WidgetSizes.Cells('L').Rows));
        Assert.Equal(164, GridLayout.B.Span(2));
        Assert.Equal(340, GridLayout.B.Span(4));
        // the new spans on both grids
        Assert.Equal(512, GridLayout.A.Span(6));
        Assert.Equal(516, GridLayout.B.Span(6));
    }

    [Fact]
    public void Tier_is_the_layout_that_fits_the_width()
    {
        Assert.Equal('S', WidgetSizes.TierLetter('S'));
        Assert.Equal('S', WidgetSizes.TierLetter('T'));   // narrow: the small layout, stretched tall
        Assert.Equal('M', WidgetSizes.TierLetter('M'));
        Assert.Equal('M', WidgetSizes.TierLetter('W'));   // wide and short: the medium layout
        Assert.Equal('L', WidgetSizes.TierLetter('L'));
        Assert.Equal('L', WidgetSizes.TierLetter('X'));
    }

    [Fact]
    public void Unknown_letters_fall_back_to_medium()
    {
        Assert.False(WidgetSizes.IsKnown('Q'));
        Assert.Equal((4, 2), WidgetSizes.Cells('Q'));
        Assert.Equal('M', WidgetSizes.Letter(3, 3));
        Assert.Equal('M', WidgetSizes.TierLetter('Q'));
    }

    [Fact]
    public void The_widest_card_lands_on_the_grid_and_neighbours_move_aside()
    {
        var grid = GridLayout.For(new Rect(0, 0, 1920, 1032), GridLayout.A);
        double w = GridLayout.A.Span(6), h = GridLayout.A.Span(4);   // X, 512×336
        var spot = GridLayout.First(w, h, grid, []);
        Assert.NotNull(spot);
        Assert.Equal((grid.X0, grid.Y0), (spot!.Value.X, spot.Value.Y));
        // snapped inside the grid even when dropped past the right edge
        var snapped = GridLayout.Snap(new Rect(5000, grid.Y0, w, h), grid);
        Assert.True(snapped.Right <= grid.Bounds.Right + 0.01);
        // landing the wide card over two small ones moves both aside, none overlapping after
        var others = new Dictionary<string, Rect>
        {
            ["a"] = grid.Cell(0, 0, 160, 160),
            ["b"] = grid.Cell(2, 0, 160, 160),
            ["far"] = grid.Cell(10, 0, 160, 160),
        };
        var moves = GridLayout.MakeRoom(grid.Cell(0, 0, w, h), others, grid);
        Assert.NotNull(moves);
        Assert.Equal(2, moves!.Count);
        var final = others.ToDictionary(p => p.Key, p => moves.GetValueOrDefault(p.Key, p.Value));
        final["wide"] = grid.Cell(0, 0, w, h);
        foreach (var (id, r) in final)
            Assert.True(GridLayout.Free(r, final.Where(p => p.Key != id).Select(p => p.Value)), id);
    }
}
