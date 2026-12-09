using Audlet.Library;
using Audlet.Models;

namespace Audlet.Tests;

// The library's books under headings: what each heading is, which books it holds and in which order.
public class BookGroupsTests
{
    private static Book B(string title, string author = "", string? narrator = null, string? series = null, double? number = null) =>
        new() { Id = @"C:\Books\" + title, Title = title, Author = author, Narrator = narrator, Series = series, SeriesIndex = number };

    // Headings as "# name", books by title, in the order they show.
    private static string[] Shown(IEnumerable<object> entries) =>
        entries.Select(e => e switch { GroupHeading h => "# " + h.Name, Book b => b.Title, _ => throw new InvalidOperationException() }).ToArray();

    [Fact]
    public void UngroupedIsTheBooksAsGiven()
    {
        Book[] books = [B("Zeta", "Ann Leckie"), B("Alpha", "Frank Herbert")];
        Assert.Equal(books, BookGroups.Arrange(books, GroupMode.None));
    }

    // Authors are looked up by surname, as on a library shelf; each group keeps the order the books came in (the sort).
    [Fact]
    public void AuthorsAreInTheOrderOfTheirSurnamesWithTheirBooksInTheGivenOrder()
    {
        Book[] books = [B("Dune Messiah", "Frank Herbert"), B("Ancillary Justice", "Ann Leckie"), B("Dune", "Frank Herbert"), B("Emma", "Jane Austen")];
        Assert.Equal(["# Jane Austen", "Emma", "# Frank Herbert", "Dune Messiah", "Dune", "# Ann Leckie", "Ancillary Justice"],
            Shown(BookGroups.Arrange(books, GroupMode.Author)));
    }

    [Theory]
    [InlineData("Frank Herbert", "Herbert, Frank")]
    [InlineData("Herbert, Frank", "Herbert, Frank")]
    [InlineData("Ursula K. Le Guin", "Le Guin, Ursula K.")]
    [InlineData("Daphne du Maurier", "du Maurier, Daphne")]
    [InlineData("Martin Luther King Jr.", "King, Martin Luther")]
    [InlineData("Douglas Preston & Lincoln Child", "Preston, Douglas")]
    [InlineData("Douglas Preston, Lincoln Child", "Preston, Douglas")]
    [InlineData("Homer", "Homer")]
    [InlineData("Voltaire", "Voltaire")]
    [InlineData("村上春樹", "村上春樹")]
    // An initial written last is a given name, not a surname; a lone letter without a full stop is a name of its own.
    [InlineData("Ada Dalton B.", "Dalton, Ada")]
    [InlineData("Ada Dalton B. Jr.", "Dalton, Ada")]
    [InlineData("J. R. R. Tolkien", "Tolkien, J. R. R.")]
    [InlineData("Malcolm X", "X, Malcolm")]
    [InlineData("Sammy Davis Jr", "Davis, Sammy")]
    [InlineData("Davis Love III", "Love, Davis")]
    [InlineData("Kurt Vonnegut, Jr.", "Vonnegut, Kurt")]
    [InlineData("Ludwig van Beethoven", "van Beethoven, Ludwig")]
    [InlineData("Wernher von Braun", "von Braun, Wernher")]
    [InlineData("Jean de La Fontaine", "de La Fontaine, Jean")]
    [InlineData("Charles le Brun", "le Brun, Charles")]
    public void APersonIsLookedUpBySurname(string name, string filed) => Assert.Equal(filed, BookGroups.FilingName(name, GroupMode.Narrator));

    [Theory]
    [InlineData("The Expanse", "Expanse")]
    [InlineData("A Song of Ice and Fire", "Song of Ice and Fire")]
    [InlineData("Theodora", "Theodora")]
    [InlineData("Dune", "Dune")]
    public void ASeriesIsLookedUpWithoutItsArticle(string name, string filed) => Assert.Equal(filed, BookGroups.FilingName(name, GroupMode.Series));

    // A series lists its books by number whatever the sort, then any without a number in the sort's order.
    [Fact]
    public void ASeriesListsItsBooksByNumber()
    {
        Book[] books = [B("Children of Dune", series: "Dune", number: 3), B("Leviathan Wakes", series: "The Expanse", number: 1), B("Dune Messiah", series: "Dune", number: 2),
                        B("Dune: a companion", series: "Dune"), B("Dune", series: "Dune", number: 1), B("Dune 1.5", series: "Dune", number: 1.5)];
        Assert.Equal(["# Dune", "Dune", "Dune 1.5", "Dune Messiah", "Children of Dune", "Dune: a companion", "# The Expanse", "Leviathan Wakes"],
            Shown(BookGroups.Arrange(books, GroupMode.Series)));
    }

    // Books without a value for the grouping are gathered last, under a heading that says what they lack.
    [Theory]
    [InlineData(GroupMode.Author, "Unknown author")]
    [InlineData(GroupMode.Series, "Not in a series")]
    [InlineData(GroupMode.Narrator, "Unknown narrator")]
    public void BooksWithoutAValueAreGatheredLast(GroupMode by, string heading)
    {
        Book[] books = [B("None"), B("Blank", " ", " ", " ", 1), B("Has", "Zed", "Zed", "Zed", 1)];
        Assert.Equal(["# Zed", "Has", "# " + heading, "None", "Blank"], Shown(BookGroups.Arrange(books, by)));
    }

    // A tag that reads as the heading for no value, as a tagger writes "Unknown Author", is no value: one group with
    // the books that have none, last, rather than a group of its own filed under U.
    [Theory]
    [InlineData(GroupMode.Author, "Unknown author")]
    [InlineData(GroupMode.Series, "Not in a series")]
    [InlineData(GroupMode.Narrator, "Unknown narrator")]
    public void ATagThatReadsAsTheHeadingForNoValueIsNoValue(GroupMode by, string heading)
    {
        var tag = " " + heading.ToUpperInvariant();
        Book[] books = [B("None"), B("Tagged", tag, tag, tag, 1), B("Has", "Zed", "Zed", "Zed", 1)];
        Assert.Equal(["# Zed", "Has", "# " + heading, "None", "Tagged"], Shown(BookGroups.Arrange(books, by)));
    }

    // One name in any case or with stray spaces is one group, headed as its first book spells it.
    [Fact]
    public void OneNameInAnyCaseIsOneGroup()
    {
        Book[] books = [B("One", narrator: "Scott Brick "), B("Two", narrator: "scott brick"), B("Three", narrator: "Ray Porter")];
        Assert.Equal(["# Scott Brick", "One", "Two", "# Ray Porter", "Three"], Shown(BookGroups.Arrange(books, GroupMode.Narrator)));
    }

    // A book that changes state, or any other book, keeps its place: groups depend on the books given and their order only.
    [Fact]
    public void AStateChangeMovesNothing()
    {
        Book[] books = [B("Dune", "Frank Herbert"), B("Emma", "Jane Austen"), B("Dune Messiah", "Frank Herbert")];
        var before = BookGroups.Arrange(books, GroupMode.Author);
        books[0].State = BookState.Finished;
        books[0].PositionSec = 500;
        Assert.Equal(before, BookGroups.Arrange(books, GroupMode.Author));
    }

    [Fact]
    public void NoBooksIsNoGroups() => Assert.Empty(BookGroups.Arrange([], GroupMode.Author));
}
