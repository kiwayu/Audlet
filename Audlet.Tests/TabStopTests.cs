using System.Xml.Linq;
using Audlet.Views;

namespace Audlet.Tests;

// Tab stops only where a key does something: the frame around a page, the chapter marks and lists of buttons are passed over.
public class TabStopTests
{
    private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation", X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static XDocument View(string name) => XDocument.Load(Path.Combine(ScreenReaderNameTests.AppFolder(), "Views", name));

    [Fact]
    public void TheChapterMarksAreNoTabStop() => RescanTests.OnUiThread(() =>
    {
        Assert.False(new DecorativeItems().Focusable);
        return Task.CompletedTask;
    });

    [Fact]
    public void TheFrameAroundEachPageIsNoTabStop()
    {
        var frame = View("MainWindow.xaml").Descendants(Wpf + "ContentControl").Single(e => (string?)e.Attribute(X + "Name") == "Content");

        Assert.Equal("False", (string?)frame.Attribute("Focusable"));
    }

    // Their Remove and shortcut buttons are the stops.
    [Fact]
    public void TheListsInSettingsAreNoTabStops()
    {
        var lists = View("SettingsView.xaml").Descendants(Wpf + "ItemsControl").ToList();

        Assert.Equal(4, lists.Count);
        Assert.All(lists, l => Assert.Equal("False", (string?)l.Attribute("Focusable")));
    }
}
