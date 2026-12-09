using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Audlet.Library;
using Audlet.Models;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

// The library grouped by author, series or narrator: what each shelf lists under which heading, how the cards lie under
// their headings, and how the keyboard and a screen reader meet the headings.
public class LibraryGroupsTests
{
    private static Book Make(TestApp app, string title, string author, BookState state = BookState.New) => new()
    {
        Id = app.Folder(title), Title = title, Author = author, State = state, AddedUtc = DateTime.UtcNow,
        Files = [new AudioFile(app.Folder(title + ".wav"), 100, "01")],
    };

    // Headings as "# name", books by title, in the order the view model lists them.
    private static string[] Shown(LibraryViewModel vm) =>
        vm.Entries.Select(e => e switch { GroupHeading h => "# " + h.Name, Book b => b.Title, _ => "?" }).ToArray();

    private static ListEntry Entry(FrameworkElement view, object item) =>
        AppThread.Descendants(view).OfType<ListEntry>().Single(e => Equals(e.DataContext, item));

    [Fact]
    public void TheGroupingIsKeptAndEveryShelfAndSearchListsOnlyItsGroups() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        app.Store.Library.Books.AddRange([Make(app, "Dune", "Frank Herbert", BookState.Started), Make(app, "Emma", "Jane Austen"), Make(app, "Dune Messiah", "Frank Herbert"), Make(app, "Persuasion", "Jane Austen", BookState.Started)]);
        var all = new LibraryViewModel(app.Main, Section.Library) { Sort = SortMode.Title, GroupBy = GroupMode.Author };
        Assert.Equal(["# Jane Austen", "Emma", "Persuasion", "# Frank Herbert", "Dune", "Dune Messiah"], Shown(all));
        Assert.Equal(GroupMode.Author, app.Store.Settings.GroupBy);
        Assert.Equal(GroupMode.Author, new LibraryViewModel(app.Main, Section.New).GroupBy);

        Assert.Equal(["# Jane Austen", "Persuasion", "# Frank Herbert", "Dune"], Shown(new LibraryViewModel(app.Main, Section.Started)));
        Assert.Equal(["# Jane Austen", "Emma"], Shown(new LibraryViewModel(app.Main, Section.New) { Search = "emma" }));
        var none = new LibraryViewModel(app.Main, Section.Library) { Search = "zzz" };
        Assert.Empty(none.Entries);
        Assert.Equal("No books match \"zzz\"", none.EmptyText);

        // A book marked from its menu keeps its place in its group on All books.
        all.MarkFinishedCommand.Execute(app.Store.Library.Books[0]);
        Assert.Equal(["# Jane Austen", "Emma", "Persuasion", "# Frank Herbert", "Dune", "Dune Messiah"], Shown(all));
        all.GroupBy = GroupMode.None;
        Assert.Equal(["Dune", "Dune Messiah", "Emma", "Persuasion"], Shown(all));
        return Task.CompletedTask;
    });

    // Each group starts a row under its heading, which spans the list; its cards fill rows from the left as before.
    [Fact]
    public void EachGroupsCardsStartARowUnderItsHeading() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var herbert = Enumerable.Range(1, 6).Select(i => Make(app, $"Dune {i}", "Frank Herbert")).ToList();
        var austen = Make(app, "Emma", "Jane Austen");
        app.Store.Library.Books.AddRange([.. herbert, austen]);
        var vm = new LibraryViewModel(app.Main, Section.Library) { Sort = SortMode.Title, GroupBy = GroupMode.Author };
        var view = new LibraryView { DataContext = vm };
        AppThread.Layout(view, 1100, 2000);

        var list = AppThread.Descendants(view).OfType<ItemList>().Single();
        Point At(object item) => Entry(view, item).TranslatePoint(default, list);
        var (austenHeading, herbertHeading) = ((GroupHeading)vm.Entries[0], (GroupHeading)vm.Entries[2]);
        var columns = herbert.Select(b => At(b).Y).Count(y => y == At(herbert[0]).Y);
        Assert.InRange(columns, 2, 5);
        Assert.Equal(vm.Entries.Min(e => At(e).Y), At(austenHeading).Y);
        Assert.Equal(Entry(view, austenHeading).ActualWidth, list.ActualWidth, 1);
        Assert.True(At(austen).Y > At(austenHeading).Y && At(herbertHeading).Y > At(austen).Y && At(herbert[0]).Y > At(herbertHeading).Y);
        Assert.Equal((0.0, 0.0), (At(austen).X, At(herbert[0]).X));
        Assert.Equal(At(herbert[0]).X, At(herbert[columns]).X);   // the next row starts at the left again
        Assert.True(At(herbert[columns]).Y > At(herbert[0]).Y);
        return Task.CompletedTask;
    });

    // The arrows go by row and column: Down from the end of a full row goes to the last card of the short row under it,
    // then onto the next group's heading and into its cards; Up comes back the same way. Left and Right stay in a row.
    [Fact]
    public void TheArrowsGoByRowOntoAndPastTheHeadings() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var austen = Enumerable.Range(1, 6).Select(i => Make(app, $"Austen {i}", "Jane Austen")).ToList();
        var herbert = Enumerable.Range(1, 3).Select(i => Make(app, $"Herbert {i}", "Frank Herbert")).ToList();
        app.Store.Library.Books.AddRange([.. austen, .. herbert]);
        var vm = new LibraryViewModel(app.Main, Section.Library) { Sort = SortMode.Title, GroupBy = GroupMode.Author };
        var view = new LibraryView { DataContext = vm };
        AppThread.Layout(view, 1100, 2000);
        var list = AppThread.Descendants(view).OfType<ItemList>().Single();
        var columns = austen.Count(b => Entry(view, b).TranslatePoint(default, list).Y == 0 + Entry(view, austen[0]).TranslatePoint(default, list).Y);
        Assert.InRange(columns, 2, 5);
        var heading = vm.Entries.OfType<GroupHeading>().Single(h => h.Name == "Frank Herbert");

        object? Next(object from, Key key) => list.Next(Entry(view, from), key)?.DataContext;
        Assert.Equal(austen[columns], Next(austen[columns - 1], Key.Down));   // the short row's only card
        Assert.Equal(heading, Next(austen[columns], Key.Down));
        Assert.Equal(herbert[0], Next(heading, Key.Down));
        Assert.Equal(heading, Next(herbert[1], Key.Up));
        Assert.Equal(austen[columns], Next(heading, Key.Up));
        Assert.Equal(austen[1], Next(austen[0], Key.Right));
        Assert.Null(Next(austen[columns - 1], Key.Right));   // the end of a row
        Assert.Null(Next(heading, Key.Left));
        Assert.Null(Next(herbert[2], Key.Down));   // the last row
        return Task.CompletedTask;
    });

    // A screen reader hears a heading as a heading named by its group, and counts headings and books apart: "Emma, 1 of 3"
    // among the books, not among the books and headings together.
    [Fact]
    public void AHeadingIsAnnouncedAsAHeadingAndCountedApartFromTheBooks() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var books = new[] { Make(app, "Emma", "Jane Austen"), Make(app, "Dune", "Frank Herbert"), Make(app, "Persuasion", "Jane Austen") };
        app.Store.Library.Books.AddRange(books);
        var vm = new LibraryViewModel(app.Main, Section.Library) { Sort = SortMode.Title, GroupBy = GroupMode.Author };
        var view = new LibraryView { DataContext = vm };
        AppThread.Layout(view, 1100, 700);

        var heading = UIElementAutomationPeer.CreatePeerForElement(Entry(view, vm.Entries[0]));
        Assert.Equal((AutomationControlType.ListItem, "Jane Austen", AutomationHeadingLevel.Level2), (heading.GetAutomationControlType(), heading.GetName(), heading.GetHeadingLevel()));
        Assert.Equal((1, 2), (heading.GetPositionInSet(), heading.GetSizeOfSet()));
        var persuasion = UIElementAutomationPeer.CreatePeerForElement(Entry(view, books[2]));
        Assert.Equal(("Persuasion, Jane Austen, New", 2, 3), (persuasion.GetName(), persuasion.GetPositionInSet(), persuasion.GetSizeOfSet()));
        Assert.Equal(AutomationHeadingLevel.None, persuasion.GetHeadingLevel());
        return Task.CompletedTask;
    });
}
