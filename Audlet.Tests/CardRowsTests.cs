using Audlet.Views;

namespace Audlet.Tests;

public class CardRowsTests
{
    [Fact]
    public void ColumnsAreTheSlotsThatFitTheWidthAsWrapPanelWraps()
    {
        Assert.Equal(4, CardRows.ColumnsFor(784, 196));
        Assert.Equal(3, CardRows.ColumnsFor(783.9, 196));
        Assert.Equal(1, CardRows.ColumnsFor(100, 196));
    }

    [Fact]
    public void ARowIsAsTallAsItsTallestCard()
    {
        var rows = new CardRows();
        double[] heights = [300, 300, 300, 300, 300, 316, 300, 300, 300, 300];
        rows.Reset(heights, columns: 4);
        Assert.Equal(3, rows.Count);
        Assert.Equal([300, 316, 300], [rows.Height(0), rows.Height(1), rows.Height(2)]);
        Assert.Equal(616, rows.Top(2));
        Assert.Equal(916, rows.Total);
        // The same cards in a narrower window: the tall one now shares a row with others, and the total follows.
        rows.Reset(heights, columns: 2);
        Assert.Equal(1516, rows.Total);
        // A card of any other height sets its row too, as in WrapPanel.
        rows.Reset([300, 300, 331, 300], columns: 2);
        Assert.Equal([300, 331], [rows.Height(0), rows.Height(1)]);
    }

    // A group's heading takes a row of its own, and the cards after it start a new row: two groups of 5 and 2 cards in
    // rows of 4 are a heading, 4 cards, 1 card, a heading, 2 cards.
    [Fact]
    public void AHeadingTakesARowAndItsCardsStartANewOne()
    {
        var rows = new CardRows();
        double[] heights = [20, 300, 300, 300, 300, 300, 20, 300, 300];
        rows.Reset(heights, columns: 4, spans: i => heights[i] == 20);
        Assert.Equal(5, rows.Count);
        Assert.Equal([0, 1, 5, 6, 7, 9], Enumerable.Range(0, 6).Select(rows.FirstItem));
        Assert.Equal([20, 300, 300, 20, 300], Enumerable.Range(0, 5).Select(rows.Height));
        Assert.Equal(620, rows.Top(3));
        Assert.Equal(940, rows.Total);
        Assert.Equal((2, 3), (rows.Row(5), rows.Row(6)));
        Assert.Equal((3, 0, 1), (rows.Column(4), rows.Column(5), rows.Column(8)));
    }

    // Up and Down move a row, to the item in the same column or the last of a shorter row; a heading is one item in column
    // 0. Left and Right move within a row. At an end nothing moves.
    [Fact]
    public void TheArrowsMoveARowOrWithinOne()
    {
        var rows = new CardRows();
        double[] heights = [20, 300, 300, 300, 300, 300, 20, 300, 300, 300, 300];
        rows.Reset(heights, columns: 4, spans: i => heights[i] == 20);
        Assert.Equal(5, rows.Vertical(4, +1));   // from the end of a full row to the one card of the row below
        Assert.Equal(6, rows.Vertical(5, +1));   // the heading of the next group
        Assert.Equal(7, rows.Vertical(6, +1));
        Assert.Equal(6, rows.Vertical(9, -1));
        Assert.Equal(5, rows.Vertical(6, -1));
        Assert.Equal(0, rows.Vertical(3, -1));
        Assert.Null(rows.Vertical(0, -1));
        Assert.Null(rows.Vertical(10, +1));
        Assert.Equal(3, rows.Horizontal(2, +1));
        Assert.Null(rows.Horizontal(4, +1));   // no wrap to the next row
        Assert.Null(rows.Horizontal(1, -1));
        Assert.Null(rows.Horizontal(0, +1));   // a heading is alone on its row
    }

    [Fact]
    public void OverlappingFindsTheRowsInABand()
    {
        var rows = new CardRows();
        rows.Reset(Enumerable.Repeat(100.0, 40).ToArray(), columns: 4);
        Assert.Equal((0, 2), rows.Overlapping(-50, 250));
        Assert.Equal((3, 4), rows.Overlapping(300, 500));
        Assert.Equal((9, 9), rows.Overlapping(950, 2000));
        var (first, last) = rows.Overlapping(1000, 1100);
        Assert.True(last < first);
    }
}
