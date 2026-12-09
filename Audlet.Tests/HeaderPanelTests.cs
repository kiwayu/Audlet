using System.Windows;
using System.Windows.Controls;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

// The library's heading and the controls beside it: one line while they fit, as before; in a narrower window the controls
// wrap right-aligned, the lower lines full, so the heading can keep the top line beside the first of them.
public class HeaderPanelTests
{
    [Fact]
    public void TheControlsWrapUnderTheHeadingOnlyWhenTheyDoNotFitBesideIt() => AppThread.Run(() =>
    {
        var panel = new HeaderPanel();
        var heading = new Border { Width = 80, Height = 35, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var controls = new[] { 220, 150, 100, 60 }.Select((w, i) => new Border { Width = w, Height = 38, Margin = new Thickness(0, 0, i < 3 ? 12 : 0, 0) }).ToArray();
        panel.Children.Add(heading);
        foreach (var c in controls) panel.Children.Add(c);
        Point At(FrameworkElement e) => e.TranslatePoint(default, panel);
        void Lay(double width) { panel.Measure(new Size(width, 500)); panel.Arrange(new Rect(0, 0, width, panel.DesiredSize.Height)); }

        Lay(1000);   // 80 and 12 and 566: one line, the controls flush right, the heading in what is left
        Assert.Equal(38, panel.DesiredSize.Height);
        Assert.Equal([new Point(940, 0), new Point(434, 0), new Point(0, 0)], [At(controls[3]), At(controls[0]), At(heading)]);

        Lay(400);   // the last three fill a line under the first, which shares the top line with the heading
        Assert.Equal(38 + 12 + 38, panel.DesiredSize.Height);
        Assert.Equal([new Point(0, 0), new Point(180, 0), new Point(66, 50), new Point(340, 50)], [At(heading), At(controls[0]), At(controls[1]), At(controls[3])]);

        Lay(250);   // no room beside the heading even for the first: it takes a line of its own, as tall as it is
        Assert.Equal([0.0, 47, 97, 147], [At(heading).Y, At(controls[0]).Y, At(controls[1]).Y, At(controls[2]).Y]);
        Assert.Equal(At(controls[2]).Y, At(controls[3]).Y);
        Assert.Equal(250 - 60, At(controls[3]).X);
        return Task.CompletedTask;
    });

    // In the window as it first opens, 1200 px wide with a 220 px sidebar, the content column is 926 px: every shelf's
    // heading, whole, and its controls share one line there, so no shelf's books start lower than another's.
    [Theory]
    [InlineData(Section.Library)]
    [InlineData(Section.Started)]
    [InlineData(Section.New)]
    [InlineData(Section.Finished)]
    [InlineData(Section.Queue)]
    [InlineData(Section.RecentlyAdded)]
    [InlineData(Section.NearlyDone)]
    [InlineData(Section.Paused)]
    public void EveryShelfKeepsItsHeadingAndControlsOnOneLineInTheFirstWindow(Section section) => AppThread.Run(() =>
    {
        using var app = new TestApp();
        // In the window's 14 px text, as the app's theme sets it, so its buttons are as wide as on screen.
        var view = new LibraryView { DataContext = new LibraryViewModel(app.Main, section), FontSize = 14 };
        AppThread.Layout(view, 926, 700);

        var panel = AppThread.Descendants(view).OfType<HeaderPanel>().Single();
        var heading = (TextBlock)panel.Children[0];
        Assert.Equal(panel.Children.Cast<FrameworkElement>().Max(c => c.ActualHeight), panel.ActualHeight);   // one line, as tall as its tallest
        Assert.True(heading.ActualWidth >= heading.DesiredSize.Width, $"{heading.Text} cut to {heading.ActualWidth} of {heading.DesiredSize.Width}");
        return Task.CompletedTask;
    });
}
