using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

// An empty box shows a grey hint of what goes in it, until something is typed or chosen.
public class HintTests
{
    // The view with the app's own control templates, as App.xaml gives them to every window.
    private static T WithControls<T>(T view) where T : FrameworkElement
    {
        view.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(new Uri("/Audlet;component/Views/Controls.xaml", UriKind.Relative)));
        return view;
    }

    private static bool Shows(FrameworkElement root, string text) =>
        AppThread.Descendants(root).OfType<TextBlock>().Any(t => t.Text == text && Visible(t, root));

    private static bool Visible(DependencyObject e, DependencyObject root)
    {
        for (; e != root && e is not null; e = VisualTreeHelper.GetParent(e))
            if (e is UIElement { Visibility: not Visibility.Visible }) return false;
        return true;
    }

    [Fact]
    public void TheLibrarySearchBoxShowsSearchUntilSomethingIsTyped() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var vm = new LibraryViewModel(app.Main, Section.Library);
        var view = WithControls(new LibraryView { DataContext = vm });
        AppThread.Layout(view, 1100, 700);
        Assert.True(Shows(view, "Search"));

        vm.Search = "dune";
        AppThread.Layout(view, 1100, 700);
        Assert.False(Shows(view, "Search"));
        return Task.CompletedTask;
    });

    // The boxes of the Characters pop-up and the bookmark note say what goes in them, as the search box does.
    [Fact]
    public void TheCharacterBoxesAndTheBookmarkNoteSayWhatGoesInThem() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var vm = new CharactersViewModel(app.Main);
        var characters = WithControls(new CharactersView { DataContext = vm });
        AppThread.Layout(characters, 400, 500);
        Assert.True(Shows(characters, "Name") && Shows(characters, "Description") && Shows(characters, "Book to import from"));
        vm.Name = "Paul";
        AppThread.Layout(characters, 400, 500);
        Assert.False(Shows(characters, "Name"));

        var nowPlaying = WithControls(new NowPlayingView { DataContext = new NowPlayingViewModel(app.Main) });
        AppThread.Layout(nowPlaying, 1100, 720);
        ScreenReaderNameTests.Tab(nowPlaying, "Bookmarks");
        Assert.True(Shows(nowPlaying, "Bookmark note"));
        return Task.CompletedTask;
    });
}
