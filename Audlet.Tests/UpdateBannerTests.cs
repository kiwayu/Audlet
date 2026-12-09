using System.Windows;
using System.Windows.Controls;
using System.Windows.Shell;
using Audlet.Data;
using Audlet.Views;

namespace Audlet.Tests;

// The banner that offers a new version sits where the toast does, in the title bar over the content column, so it covers
// no panel, and clear of the caption buttons; its buttons take clicks there, where the rest of the title bar drags the window.
public class UpdateBannerTests
{
    [Theory]
    [InlineData(900)]
    [InlineData(1200)]
    public void TheUpdateBannerSitsInTheTitleBarOverTheContentColumn(double width) => AppThread.Run(() =>
    {
        using var app = new TestApp();
        app.Main.Update = new UpdateInfo(new Version(9, 9, 9), "https://example.invalid", null);
        var window = new MainWindow { DataContext = app.Main };
        var root = (FrameworkElement)window.Content;
        AppThread.Layout(root, width, 760);

        var later = AppThread.Descendants(root).OfType<Button>().Single(b => b.Content as string == "Later");
        var banner = AppThread.Descendants(root).OfType<Border>().First(b => b.IsAncestorOf(later) && b.Style == root.FindResource("GlassPanel"));
        var at = banner.TransformToAncestor(root).TransformBounds(new Rect(banner.RenderSize));
        var content = ((FrameworkElement)window.FindName("Content")).TransformToAncestor(root).TransformBounds(new Rect(0, 0, 1, 1));
        var captions = AppThread.Descendants(root).OfType<Button>().Where(b => b.Style == root.FindResource("CaptionButton")).Min(b => b.TransformToAncestor(root).Transform(default).X);

        Assert.True(at.Top >= 0 && at.Bottom <= 40, $"{at} is not inside the 40 px title bar");
        Assert.True(at.Left >= content.Left - 24 && at.Right <= captions, $"{at} is not between the sidebar at {content.Left - 24} and the caption buttons at {captions}");
        Assert.True(WindowChrome.GetIsHitTestVisibleInChrome(later));
        return Task.CompletedTask;
    });
}
