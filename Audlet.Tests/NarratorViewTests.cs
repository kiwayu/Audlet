using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using Audlet.Models;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

// The narrator shows under the author, on the library card and on Now Playing, for a book whose tags name one.
public class NarratorViewTests
{
    private static Book Make(TestApp app, string title, string? narrator) => new()
    {
        Id = app.Folder(title), Title = title, Author = "Frank Herbert", Narrator = narrator,
        Files = [new AudioFile(app.Folder(title + ".wav"), 100, "01")],
    };

    // The lines of text an element shows.
    private static List<string> Shown(DependencyObject root) =>
        AppThread.Descendants(root).OfType<TextBlock>().Where(t => Visible(t, root)).Select(t => t.Text).ToList();

    private static bool Visible(DependencyObject e, DependencyObject root)
    {
        for (; e != root && e is not null; e = VisualTreeHelper.GetParent(e))
            if (e is UIElement { Visibility: not Visibility.Visible }) return false;
        return true;
    }

    private static FrameworkElement Card(FrameworkElement view, Book book) =>
        AppThread.Descendants(view).OfType<ListEntry>().Single(e => e.DataContext == book);

    [Fact]
    public void ACardShowsTheNarratorUnderTheAuthorOnlyWhenThereIsOne() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var dune = Make(app, "Dune", "Scott Brick");
        var messiah = Make(app, "Dune Messiah", null);
        app.Store.Library.Books.AddRange([dune, messiah]);
        var view = new LibraryView { DataContext = new LibraryViewModel(app.Main, Section.Library) };
        AppThread.Layout(view, 1100, 700);

        var lines = Shown(Card(view, dune));
        Assert.Equal(lines.IndexOf("Frank Herbert") + 1, lines.IndexOf("Narrated by Scott Brick"));
        Assert.DoesNotContain(Shown(Card(view, messiah)), l => l.Contains("Narrated"));
        Assert.Equal("Dune, Frank Herbert, narrated by Scott Brick, New", UIElementAutomationPeer.CreatePeerForElement(Card(view, dune)).GetName());
        Assert.Equal("Dune Messiah, Frank Herbert, New", UIElementAutomationPeer.CreatePeerForElement(Card(view, messiah)).GetName());
        return Task.CompletedTask;
    });

    // Every card has one layout: the title, then the author, narrator and series or folder the book has, packed under it
    // in room for all three, then the footer of progress and times. So every card is as tall, the first line under the
    // title is as far down on every card, and so is the footer, started or not.
    [Fact]
    public void EveryCardIsAsTallWithItsLinesAndFooterAsFarDownWhateverItsBookShows() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var plain = Make(app, "Plain", null);
        var narrated = Make(app, "Narrated", "Scott Brick");
        var started = Make(app, "Started", null);
        var finished = Make(app, "Finished", "Scott Brick");
        var noAuthor = Make(app, "No author", null);
        var foreign = Make(app, "砂の惑星", null);
        (started.PositionSec, started.State, finished.State) = (50, BookState.Started, BookState.Finished);
        (noAuthor.Author, noAuthor.Breadcrumb, narrated.Breadcrumb) = ("", "Frank Herbert", "Dune books");
        Book[] books = [plain, narrated, started, finished, noAuthor, foreign];
        app.Store.Library.Books.AddRange(books);
        var view = new LibraryView { DataContext = new LibraryViewModel(app.Main, Section.Library) };
        AppThread.Layout(view, 1300, 700);

        var cards = books.Select(b => Card(view, b)).ToList();
        double Top(FrameworkElement card, string text) =>   // to a hundredth of a pixel, as layout sums leave rounding noise
            Math.Round(AppThread.Descendants(card).OfType<TextBlock>().First(t => t.Text == text && Visible(t, card)).TranslatePoint(default, card).Y, 2);
        Assert.Single(cards.Select(c => c.DesiredSize.Height).Distinct());
        Assert.Single(cards.Select(c => Top(c, "1:40")).Distinct());   // the length, in the footer
        Assert.Equal(Top(Card(view, plain), "Frank Herbert"), Top(Card(view, noAuthor), "Frank Herbert"));   // the folder takes the author's line
        Assert.Equal(Top(Card(view, plain), "Frank Herbert") + 17, Top(Card(view, narrated), "Narrated by Scott Brick"));
        return Task.CompletedTask;
    });

    // Only the cards near the visible part of the list exist; the rest are as tall as a card of their kind. With cards of
    // books with and without a narrator, which are as tall, the rows scrolled past must still add up to where WrapPanel puts them.
    [Fact]
    public void CardsWithAndWithoutANarratorKeepTheirRowsWhenScrolled() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var books = Enumerable.Range(0, 60).Select(i => Make(app, $"Book {i:00}", i % 7 == 0 ? "Scott Brick" : null)).ToList();
        app.Store.Library.Books.AddRange(books);
        var view = new LibraryView { DataContext = new LibraryViewModel(app.Main, Section.Library) { Sort = SortMode.Title } };
        AppThread.Layout(view, 1100, 700);
        var scroller = AppThread.Descendants(view).OfType<ScrollViewer>().First(s => s.VerticalScrollBarVisibility == ScrollBarVisibility.Auto);   // the cards', before the list view's
        scroller.ScrollToVerticalOffset(scroller.ScrollableHeight);
        AppThread.Layout(view, 1100, 700);

        var panel = AppThread.Descendants(view).OfType<CardPanel>().Single();
        var cards = Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(panel)).Select(i => (FrameworkElement)VisualTreeHelper.GetChild(panel, i))
            .Select(c => (Index: books.IndexOf((Book)c.DataContext), At: VisualTreeHelper.GetOffset(c), c.DesiredSize.Height)).ToList();
        Assert.DoesNotContain(cards, c => c.Index < 10);   // the first rows were scrolled past and their cards removed
        var height = cards.ToLookup(c => books[c.Index].Narrator is not null, c => c.Height).ToDictionary(g => g.Key, g => g.Distinct().Single());
        Assert.Equal(height[false], height[true]);
        var columns = cards.Select(c => c.At.X).Distinct().Count();
        double RowTop(int row) => Enumerable.Range(0, row).Sum(r => books.Skip(r * columns).Take(columns).Max(b => height[b.Narrator is not null]));
        Assert.All(cards, c => Assert.Equal(RowTop(c.Index / columns), c.At.Y, 0.5));
        return Task.CompletedTask;
    });

    [Fact]
    public void NowPlayingShowsTheNarratorUnderTheAuthorOnlyWhenThereIsOne() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var dune = Make(app, "Dune", "Scott Brick");
        var messiah = Make(app, "Dune Messiah", null);
        app.Store.Library.Books.AddRange([dune, messiah]);
        dune.Missing = messiah.Missing = true;   // no files to open: the view shows the book all the same

        app.Main.Controller.LoadBook(dune, play: false);
        var view = new NowPlayingView { DataContext = new NowPlayingViewModel(app.Main) };
        AppThread.Layout(view, 1100, 720);
        var lines = Shown(view);
        Assert.Equal(lines.IndexOf("Frank Herbert") + 1, lines.IndexOf("Narrated by Scott Brick"));

        app.Main.Controller.LoadBook(messiah, play: false);
        AppThread.Layout(view, 1100, 720);
        Assert.Contains("Frank Herbert", Shown(view));
        Assert.DoesNotContain(Shown(view), l => l.Contains("Narrated"));
        return Task.CompletedTask;
    });

    // A rescan that reads an author and a narrator from tags written since shows them on Now Playing at once, for the
    // book that is open there.
    [Fact]
    public void NowPlayingShowsWhatARescanReadsForTheOpenBook() => AppThread.Run(async () =>
    {
        using var app = new TestApp();
        var root = app.Folder("library");
        var file = Path.Combine(root, "Dune", "01.mp3");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var frame = new byte[417];   // a second of silent MPEG-1 Layer III frames, as in MetadataReaderTests
        (frame[0], frame[1], frame[2], frame[3]) = (0xFF, 0xFB, 0x90, 0xC0);
        File.WriteAllBytes(file, Enumerable.Repeat(frame, 40).SelectMany(f => f).ToArray());
        app.Store.Settings.RootFolders.Add(root);
        await app.Main.RescanAsync();
        Assert.True(new ATL.Track(file) { Artist = "Frank Herbert", Composer = "Scott Brick" }.Save());   // tagged before the player opens it
        app.Main.Controller.LoadBook(app.Store.Library.Books.Single(), play: false);
        var view = new NowPlayingView { DataContext = new NowPlayingViewModel(app.Main) };
        AppThread.Layout(view, 1100, 720);
        Assert.DoesNotContain("Frank Herbert", Shown(view));

        await app.Main.RescanAsync();
        AppThread.Layout(view, 1100, 720);

        var lines = Shown(view);
        Assert.Equal(lines.IndexOf("Frank Herbert") + 1, lines.IndexOf("Narrated by Scott Brick"));
    });
}
