using System.Windows;
using System.Windows.Controls;
using Audlet.Views;

namespace Audlet.Tests;

// The Now Playing cover and the text under it, built as NowPlayingView.xaml builds them, at the height a window leaves them.
public class CoverColumnTests
{
    private const string Blurb = "On the desert planet Arrakis, the only source of the spice melange, a noble family is handed the planet by an emperor who means to destroy them, and their young heir must survive among the Fremen of the deep desert. A story of politics, religion and ecology that has drawn readers for sixty years.";

    private static (CoverColumn Column, FrameworkElement Cover, FrameworkElement Blurb) Build(string subtitle)
    {
        var cover = new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = new Border { Width = 280, Height = 280 } };
        var blurb = new TextBlock { Text = Blurb, FontSize = 12, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 54, MaxWidth = 520, Margin = new Thickness(0, 10, 0, 0) };
        var column = new CoverColumn
        {
            Children =
            {
                cover,
                new TextBlock { Text = "Dune", FontSize = 22, Margin = new Thickness(0, 20, 0, 4), HorizontalAlignment = HorizontalAlignment.Center },
                new TextBlock { Text = "Frank Herbert", HorizontalAlignment = HorizontalAlignment.Center },
                new TextBlock { Text = subtitle, FontSize = 15, TextWrapping = TextWrapping.Wrap, MaxWidth = 520, MinHeight = 22, Margin = new Thickness(0, 8, 0, 0) },
                blurb,
            },
        };
        return (column, cover, blurb);
    }

    private static void Lay(UIElement e, double height)
    {
        e.Measure(new Size(760, height));
        e.Arrange(new Rect(e.DesiredSize));
    }

    [Fact]
    public void AShortWindowKeepsTheCoverAt120PxAndTheBlurbGivesWay() => RescanTests.OnUiThread(() =>
    {
        var roomy = Build("The spice must flow");
        Lay(roomy.Column, 1000);
        var fullBlurb = roomy.Blurb.RenderSize.Height;

        // 236 px is what a 1200x600 window leaves the column; the subtitle takes two lines.
        var (column, cover, blurb) = Build("A beginning is the time for taking the most delicate care that the balances are correct, as every sister of the Bene Gesserit knows.");
        Lay(column, 236);

        Assert.Equal(120, cover.RenderSize.Height, 2);
        Assert.True(blurb.RenderSize.Height < fullBlurb, $"the blurb kept {blurb.RenderSize.Height} of {fullBlurb} px");
        Assert.True(column.DesiredSize.Height <= 236);
        return Task.CompletedTask;
    });

    [Fact]
    public void AboveTheFloorTheCoverShrinksBeforeTheBlurbLosesALine() => RescanTests.OnUiThread(() =>
    {
        var roomy = Build("The spice must flow");
        Lay(roomy.Column, 1000);
        var fullBlurb = roomy.Blurb.RenderSize.Height;

        var (column, cover, blurb) = Build("The spice must flow");
        Lay(column, 330);

        Assert.InRange(cover.RenderSize.Height, 120.5, 279.5);
        Assert.Equal(fullBlurb, blurb.RenderSize.Height, 2);
        Assert.Equal(330, column.DesiredSize.Height, 2);
        return Task.CompletedTask;
    });
}
