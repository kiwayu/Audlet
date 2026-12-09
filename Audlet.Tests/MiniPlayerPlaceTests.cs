using System.Drawing;
using Audlet.Views;

namespace Audlet.Tests;

// Where the mini player shows, in device pixels, on the screens there are when it opens, for a window of 420 x 104 at 100%.
public class MiniPlayerPlaceTests
{
    private static readonly Size Mini = new(420, 104);

    // A 1920 x 1080 screen at 100% with the taskbar along its bottom, and one at 150% to its right with none.
    private static readonly Display Primary = new(new Rectangle(0, 0, 1920, 1032), 1.0);
    private static readonly Display Right150 = new(new Rectangle(1920, 0, 2560, 1440), 1.5);

    private static Rectangle Fit(Point? saved, params Display[] screens) => MiniPlayerPlace.Fit(saved, new Point(960, 540), Mini, screens);

    [Theory]
    // 1920 x 1080 at 100%, 2560 x 1440 at 150% and 3840 x 2160 at 200%, each with its taskbar 48 px at 100% and scaled with it:
    // 24 px in from the corner at 100%, the size and the margin scaled with the screen.
    [InlineData(1920, 1080, 1.0, 1476, 904, 420, 104)]
    [InlineData(2560, 1440, 1.5, 1894, 1176, 630, 156)]
    [InlineData(3840, 2160, 2.0, 2952, 1808, 840, 208)]
    public void NeverPlacedItTakesTheBottomRightCornerAtTheScaleOfTheScreen(int width, int height, double scale, int x, int y, int w, int h)
    {
        var screen = new Display(new Rectangle(0, 0, width, height - (int)(48 * scale)), scale);
        Assert.Equal(new Rectangle(x, y, w, h), MiniPlayerPlace.Fit(null, new Point(width / 2, height / 2), Mini, [screen]));
    }

    [Fact]
    public void NeverPlacedItShowsOnTheScreenOfTheMainWindow()
    {
        // The main window is on the 150% screen: the corner of that screen, at its scale.
        Assert.Equal(new Rectangle(4480 - 36 - 630, 1440 - 36 - 156, 630, 156), MiniPlayerPlace.Fit(null, new Point(3000, 700), Mini, [Primary, Right150]));
    }

    [Fact]
    public void ASavedPlaceThatShowsInFullIsKept()
    {
        Assert.Equal(new Rectangle(100, 200, 420, 104), Fit(new Point(100, 200), Primary, Right150));
        // On the 150% screen it is the size it is there.
        Assert.Equal(new Rectangle(3000, 500, 630, 156), Fit(new Point(3000, 500), Primary, Right150));
        // A screen left of the main one has negative coordinates.
        var left = new Display(new Rectangle(-1920, 0, 1920, 1080), 1.0);
        Assert.Equal(new Rectangle(-1000, 300, 420, 104), Fit(new Point(-1000, 300), left, Primary));
    }

    [Fact]
    public void APlaceThatWouldHangOverAnEdgeOrTheTaskbarMovesIn()
    {
        Assert.Equal(new Rectangle(1500, 300, 420, 104), Fit(new Point(1700, 300), Primary));
        Assert.Equal(new Rectangle(500, 928, 420, 104), Fit(new Point(500, 1000), Primary));
    }

    [Fact]
    public void AfterTheScaleOfItsScreenGoesUpItStillShowsInFull()
    {
        // Saved in the bottom-right corner of the right screen while it was at 100%; now it is 630 x 156 there.
        Assert.Equal(new Rectangle(4480 - 630, 1440 - 156, 630, 156), Fit(new Point(4480 - 430, 1440 - 110), Primary, Right150));
    }

    [Fact]
    public void WithItsScreenUnpluggedItComesBackOnTheNearestScreen()
    {
        Assert.Equal(new Rectangle(1500, 500, 420, 104), Fit(new Point(3000, 500), Primary));
        Assert.Equal(new Rectangle(0, 300, 420, 104), Fit(new Point(-1000, 300), Primary));
        // Off every screen, below the right one: that screen, at its scale.
        Assert.Equal(new Rectangle(2500, 1440 - 156, 630, 156), Fit(new Point(2500, 2000), Primary, Right150));
    }

    [Fact]
    public void WithTheResolutionLoweredItComesBackOnScreen()
    {
        // Saved near the bottom-right of a 3440 x 1440 screen that now runs at 1920 x 1080.
        Assert.Equal(new Rectangle(1500, 928, 420, 104), Fit(new Point(3000, 1300), Primary));
    }

    [Fact]
    public void OnAScreenSmallerThanItItsTopLeftShows()
    {
        Assert.Equal(new Rectangle(0, 0, 420, 104), Fit(new Point(50, 50), new Display(new Rectangle(0, 0, 400, 100), 1.0)));
    }
}
