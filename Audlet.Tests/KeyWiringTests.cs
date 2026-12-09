using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Audlet.Models;
using Audlet.Tests.E2E;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

// The keys of the real cards and rows, as the views build them: each takes focus, keeps the keys it acts on from the
// shortcuts, and does what Enter (or Space on a card) should.
public class KeyWiringTests
{
    private static FrameworkElement Entry(FrameworkElement view, object item) =>
        AppThread.Descendants(view).OfType<FrameworkElement>().Single(e => e.Focusable && e is not ButtonBase && Equals(e.DataContext, item));

    private static void AssertKeeps(FrameworkElement entry, params Key[] keys)
    {
        foreach (var key in keys) Assert.Null(MainWindow.ShortcutFor(new Settings(), key, ModifierKeys.None, entry, true));
    }

    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Space)]
    public void EnterOrSpaceOnALibraryCardOpensItsBook(Key key) => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var dune = new Book { Id = app.Folder("Dune"), Title = "Dune" };
        app.Store.Library.Books.Add(dune);
        var view = new LibraryView { DataContext = new LibraryViewModel(app.Main, Section.Library) };
        AppThread.Layout(view, 1100, 700);

        var card = Entry(view, dune);
        AssertKeeps(card, Key.Enter, Key.Space, Key.Left, Key.Right, Key.Up, Key.Down);
        ShortcutKeysTests.Press(card, key);
        Assert.Equal((Section.NowPlaying, dune), (app.Main.Section, app.Main.Controller.CurrentBook));
        return Task.CompletedTask;
    });

    [Fact]
    public void EnterOnAChaptersBookmarksOrHistoryRowJumpsThere() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var file = app.Folder("Now.wav");
        AppSession.WriteTone(file, 8, 440);
        var (mark, back) = (new Bookmark(0, 5, "Rocky", DateTime.UnixEpoch), new HistoryEntry(HistoryKind.Seek, 0, 3, DateTime.UnixEpoch));
        var book = new Book { Id = app.Folder("Now"), Title = "Now", Files = [new AudioFile(file, 8, "01")], Chapters = [new("One", 0, 0, 2), new("Two", 0, 2, 8)], Bookmarks = [mark], History = [back] };
        app.Store.Library.Books.Add(book);
        app.Main.Controller.LoadBook(book, play: false);
        var vm = new NowPlayingViewModel(app.Main);
        var view = new NowPlayingView { DataContext = vm };
        AppThread.Layout(view, 1100, 720);

        var two = Entry(view, vm.Chapters[1]);
        AssertKeeps(two, Key.Enter, Key.Up, Key.Down);
        ShortcutKeysTests.Press(two, Key.Enter);
        Assert.Equal(2, app.Main.Controller.PositionSec, 1);

        ScreenReaderNameTests.Tab(view, "Bookmarks");
        ShortcutKeysTests.Press(Entry(view, vm.Bookmarks.Single(r => r.Bookmark == mark)), Key.Enter);
        Assert.Equal(5, app.Main.Controller.PositionSec, 1);

        ScreenReaderNameTests.Tab(view, "History");
        var entry = Entry(view, back);
        AssertKeeps(entry, Key.Enter, Key.Up, Key.Down);
        ShortcutKeysTests.Press(entry, Key.Enter);
        Assert.Equal(3, app.Main.Controller.PositionSec, 1);
        return Task.CompletedTask;
    });

    [Fact]
    public void EnterOnABookmarksPageRowOpensTheBookmark() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var mark = new Bookmark(0, 5, "Rocky", DateTime.UnixEpoch);
        var book = new Book { Id = app.Folder("Now"), Title = "Now", Files = [new AudioFile(app.Folder("Now.wav"), 8, "01")], Bookmarks = [mark] };
        app.Store.Library.Books.Add(book);
        var vm = new BookmarksViewModel(app.Main);
        var view = new BookmarksView { DataContext = vm };
        AppThread.Layout(view, 1100, 700);

        ShortcutKeysTests.Press(Entry(view, vm.Rows.Single()), Key.Enter);
        Assert.Equal((Section.NowPlaying, book), (app.Main.Section, app.Main.Controller.CurrentBook));
        return Task.CompletedTask;
    });
}
