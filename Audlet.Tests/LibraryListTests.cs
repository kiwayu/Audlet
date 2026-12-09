using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Audlet.Library;
using Audlet.Models;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

// The library as a list: a row for each book in place of its card, under the same headings, named, opened and walked as
// the cards are, and every row as tall with its columns in line.
public class LibraryListTests
{
    private static Book Make(TestApp app, string title, string author, string? narrator = null, double position = 0) => new()
    {
        Id = app.Folder(title), Title = title, Author = author, Narrator = narrator, PositionSec = position, State = position > 0 ? BookState.Started : BookState.New,
        Files = [new AudioFile(app.Folder(title + ".wav"), 100, "01")],
    };

    private static bool Shown(DependencyObject e, DependencyObject root)
    {
        for (; e != root && e is not null; e = VisualTreeHelper.GetParent(e))
            if (e is UIElement { Visibility: not Visibility.Visible }) return false;
        return true;
    }

    private static ListEntry Entry(FrameworkElement view, object item) =>
        AppThread.Descendants(view).OfType<ListEntry>().Single(e => Equals(e.DataContext, item) && Shown(e, view));

    private static TextBlock Line(FrameworkElement row, string text) => AppThread.Descendants(row).OfType<TextBlock>().Single(t => t.Text == text);

    [Fact]
    public void TheListIsKeptAndShowsARowForEachBookWithItsColumnsInLine() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var dune = Make(app, "Dune", "Frank Herbert", "Scott Brick", position: 50);
        var emma = Make(app, "Emma", "Jane Austen");
        var long_ = Make(app, "A title long enough to run past the end of the row that it has to stop short", "Someone with a long name");
        app.Store.Library.Books.AddRange([dune, emma, long_]);
        var vm = new LibraryViewModel(app.Main, Section.Library) { Sort = SortMode.Title, ListView = true };
        Assert.True(app.Store.Settings.ListView);
        Assert.True(new LibraryViewModel(app.Main, Section.Started).ListView);
        var view = new LibraryView { DataContext = vm };
        AppThread.Layout(view, 900, 700);

        Assert.DoesNotContain(AppThread.Descendants(view).OfType<ListEntry>(), e => e.Style == view.Resources["Card"] && Shown(e, view));
        var rows = new[] { dune, emma, long_ }.Select(b => Entry(view, b)).ToList();
        Assert.Single(rows.Select(r => r.ActualHeight).Distinct());
        Assert.Single(rows.Select(r => r.ActualWidth).Distinct());
        double Left(FrameworkElement row, string text) => Math.Round(Line(row, text).TranslatePoint(default, row).X, 2);
        Assert.Equal(Left(rows[0], "Frank Herbert"), Left(rows[1], "Jane Austen"));
        Assert.Equal(Left(rows[0], "Dune"), Left(rows[2], long_.Title));
        double Right(FrameworkElement row, string text) { var t = Line(row, text); return Math.Round(t.TranslatePoint(new Point(t.ActualWidth, 0), row).X, 2); }
        Assert.Equal(Right(rows[0], "1:40"), Right(rows[1], "1:40"));
        Assert.True(Line(rows[2], long_.Title).DesiredSize.Width <= Line(rows[2], long_.Title).ActualWidth + 0.5);   // cut short with an ellipsis, not run on
        Assert.Contains("Narrated by Scott Brick", AppThread.Descendants(rows[0]).OfType<TextBlock>().Where(t => Shown(t, rows[0])).Select(t => t.Text));

        vm.ListView = false;
        AppThread.Layout(view, 900, 700);
        Assert.Equal(view.Resources["Card"], Entry(view, dune).Style);
        return Task.CompletedTask;
    });

    // A row says what a card says: where the progress bar is not, the book's state, as on the card's badge; and the
    // folder where the tags name no author, as the card's lines do.
    [Fact]
    public void ARowShowsTheStateAndTheFolderWhereACardDoes() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var dune = Make(app, "Dune", "Frank Herbert", position: 50);
        var emma = Make(app, "Emma", "Jane Austen");
        var done = Make(app, "Persuasion", "Jane Austen", position: 30);
        done.State = BookState.Finished;   // marked finished part way through
        var untagged = Make(app, "Untagged", "");
        (untagged.Breadcrumb, emma.Breadcrumb) = ("Unsorted", "Classics");
        app.Store.Library.Books.AddRange([dune, emma, done, untagged]);
        var view = new LibraryView { DataContext = new LibraryViewModel(app.Main, Section.Library) { Sort = SortMode.Title, ListView = true } };
        AppThread.Layout(view, 900, 700);

        List<string> Texts(Book b) { var row = Entry(view, b); return AppThread.Descendants(row).OfType<TextBlock>().Where(t => Shown(t, row)).Select(t => t.Text).ToList(); }
        bool Bar(Book b) { var row = Entry(view, b); return AppThread.Descendants(row).OfType<ProgressBar>().Any(p => Shown(p, row)); }
        Assert.Equal((true, false), (Bar(dune), Texts(dune).Contains("Started")));
        Assert.Equal((false, true), (Bar(emma), Texts(emma).Contains("New")));
        Assert.Equal((false, true), (Bar(done), Texts(done).Contains("Finished")));
        Assert.Contains("Unsorted", Texts(untagged));
        Assert.DoesNotContain("Classics", Texts(emma));
        Assert.Equal(Line(Entry(view, emma), "Jane Austen").TranslatePoint(default, Entry(view, emma)).X, Line(Entry(view, untagged), "Unsorted").TranslatePoint(default, Entry(view, untagged)).X);
        return Task.CompletedTask;
    });

    // The list lays itself out again at every scroll step. In a library of more than about 10,600 entries, an array with
    // one number for each is a large object, which only a full collection frees: a pass that changes no row makes none.
    [Fact]
    public void ALayoutPassOfALargeLibraryMakesNoArrayAsLongAsTheLibrary() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        app.Store.Library.Books.AddRange(Enumerable.Range(0, 11_000).Select(i => Make(app, $"Book {i:00000}", $"Author {i / 8:0000}")));
        var view = new LibraryView { DataContext = new LibraryViewModel(app.Main, Section.Library) { Sort = SortMode.Title, GroupBy = GroupMode.Author, ListView = true } };
        AppThread.Layout(view, 900, 700);
        var panel = AppThread.Descendants(view).OfType<CardPanel>().Single(p => Shown(p, view));

        panel.InvalidateMeasure();
        var before = GC.GetAllocatedBytesForCurrentThread();
        panel.UpdateLayout();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(allocated < 85_000, $"a layout pass allocated {allocated} bytes");
        return Task.CompletedTask;
    });

    // The view is laid out once before its bindings arrive, as the window does at start: then it makes neither cards nor
    // rows, rather than the cards of a pane that is about to be hidden.
    [Fact]
    public void ALayoutBeforeTheBindingsArriveMakesNoCardsForTheListView() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        app.Store.Library.Books.AddRange(Enumerable.Range(0, 30).Select(i => Make(app, $"Book {i:00}", "Frank Herbert")));
        var view = new LibraryView { DataContext = new LibraryViewModel(app.Main, Section.Library) { ListView = true } };
        view.Measure(new Size(900, 700));
        view.Arrange(new Rect(0, 0, 900, 700));
        Assert.DoesNotContain(AppThread.Descendants(view).OfType<ListEntry>(), e => e.Style == view.Resources["Card"]);
        AppThread.Layout(view, 900, 700);
        Assert.DoesNotContain(AppThread.Descendants(view).OfType<ListEntry>(), e => e.Style == view.Resources["Card"]);
        Assert.Contains(AppThread.Descendants(view).OfType<ListEntry>(), e => e.Style == view.Resources["Row"]);
        return Task.CompletedTask;
    });

    // A row is a list item named as its card is, that Invoke opens; Up and Down walk the rows and headings, Left and Right stay.
    [Fact]
    public void ARowIsNamedOpenedAndWalkedAsACardIs() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var dune = Make(app, "Dune", "Frank Herbert", "Scott Brick", position: 50);
        var emma = Make(app, "Emma", "Jane Austen");
        var persuasion = Make(app, "Persuasion", "Jane Austen");
        app.Store.Library.Books.AddRange([dune, emma, persuasion]);
        var vm = new LibraryViewModel(app.Main, Section.Library) { Sort = SortMode.Title, GroupBy = GroupMode.Author, ListView = true };
        var view = new LibraryView { DataContext = vm };
        AppThread.Layout(view, 900, 700);

        var row = UIElementAutomationPeer.CreatePeerForElement(Entry(view, dune));
        Assert.Equal((AutomationControlType.ListItem, "Dune, Frank Herbert, narrated by Scott Brick, Started 50%"), (row.GetAutomationControlType(), row.GetName()));
        Assert.Equal((3, 3), (row.GetPositionInSet(), row.GetSizeOfSet()));
        Assert.NotNull(Entry(view, dune).ContextMenu);

        var list = AppThread.Descendants(view).OfType<ItemList>().Single(l => Shown(l, view));
        var herbert = vm.Entries.OfType<GroupHeading>().Single(h => h.Name == "Frank Herbert");
        object? Next(object from, Key key) => list.Next(Entry(view, from), key)?.DataContext;
        Assert.Equal(persuasion, Next(emma, Key.Down));
        Assert.Equal(herbert, Next(persuasion, Key.Down));
        Assert.Equal(dune, Next(herbert, Key.Down));
        Assert.Equal(herbert, Next(dune, Key.Up));
        Assert.Null(Next(emma, Key.Right));
        Assert.Null(Next(dune, Key.Down));

        ((IInvokeProvider)row.GetPattern(PatternInterface.Invoke)).Invoke();
        AppThread.Layout(view, 900, 700);
        Assert.Equal((Section.NowPlaying, dune), (app.Main.Section, app.Main.Controller.CurrentBook));
        return Task.CompletedTask;
    });
}
