using System.Windows.Controls;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

// Tab stops only where a key does something: the frame around a page, the chapter marks and lists of buttons are passed over.
public class TabStopTests
{
    [Fact]
    public void TheChapterMarksAreNoTabStop() => RescanTests.OnUiThread(() =>
    {
        Assert.False(new DecorativeItems().Focusable);
        return Task.CompletedTask;
    });

    [Fact]
    public void TheFrameAroundEachPageIsNoTabStop() => AppThread.Run(() =>
    {
        var frame = (ContentControl)new MainWindow().FindName("Content");

        Assert.False(frame.Focusable);
        return Task.CompletedTask;
    });

    // Their Remove and shortcut buttons are the stops.
    [Fact]
    public void TheListsInSettingsAreNoTabStops() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var view = new SettingsView { DataContext = new SettingsViewModel(app.Main) };
        AppThread.Layout(view, 1000, 2700);

        var lists = AppThread.Descendants(view).Where(d => d.GetType() == typeof(ItemsControl)).Cast<ItemsControl>().ToList();
        Assert.Equal(4, lists.Count);
        Assert.All(lists, l => Assert.False(l.Focusable));
        return Task.CompletedTask;
    });
}
