using Audlet.Library;
using Audlet.Models;

namespace Audlet.Tests;

public class LibraryMergerTests
{
    private static Book B(string id, params string[] files) => new()
    {
        Id = id, Title = Path.GetFileName(id),
        Files = files.Select(f => new AudioFile(Path.Combine(id, f), 60, f)).ToList(),
        Chapters = files.Select((f, i) => new Chapter(f, i, 0, 60)).ToList(),
        AddedUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
    };

    [Fact]
    public void BookUnderARemovedRootIsDroppedButAnUnpluggedOneIsKept()
    {
        var gone = B(@"C:\old\one", "1.mp3");
        var unplugged = B(@"D:\books\two", "1.mp3");
        var existing = new List<Book> { gone, unplugged };

        LibraryMerger.Merge(existing, [], roots: [@"D:\books"], looseFiles: []);

        var kept = Assert.Single(existing);
        Assert.Same(unplugged, kept);
        Assert.True(kept.Missing);
    }

    // A rescan never takes listening state away; only removing the folder in Settings, after asking, does.
    [Theory]
    [InlineData("place")]
    [InlineData("file")]
    [InlineData("bookmark")]
    [InlineData("history")]
    [InlineData("character")]
    [InlineData("listened")]
    [InlineData("finished")]
    public void ABookWithListeningStateIsKeptAsMissingWhenNoLibraryFolderHoldsIt(string state)
    {
        var book = B(@"C:\old\one", "1.mp3", "2.mp3");
        switch (state)
        {
            case "place": book.PositionSec = 33; break;
            case "file": book.FileIndex = 1; break;
            case "bookmark": book.Bookmarks.Add(new Bookmark(0, 5, "", DateTime.UtcNow)); break;
            case "history": book.History.Add(new HistoryEntry(HistoryKind.Seek, 0, 1, DateTime.UtcNow)); break;
            case "character": book.Characters.Add(new Character("Paul", "")); break;
            case "listened": book.ListenedSec = 60; break;
            case "finished": book.State = BookState.Finished; break;
        }
        var existing = new List<Book> { book };

        LibraryMerger.Merge(existing, [], roots: [@"D:\books"], looseFiles: []);

        Assert.Same(book, Assert.Single(existing));
        Assert.True(book.Missing);
    }

    // A book folder moved, or whose parent folder was renamed, is the same book in a new place.
    [Fact]
    public void ABookFoundUnderANewFolderWithTheSameNameAndFilesKeepsItsPlace()
    {
        var old = B(@"C:\b\Herbert\Dune", "1.mp3", "2.mp3");
        old.PositionSec = 33; old.FileIndex = 1; old.Bookmarks.Add(new Bookmark(0, 5, "n", DateTime.UtcNow));
        var existing = new List<Book> { old, B(@"C:\b\Other", "1.mp3") };
        var moved = B(@"C:\b\Frank Herbert\Dune", "1.mp3", "2.mp3");
        moved.Files = [moved.Files[0], moved.Files[1] with { DurationSec = 61.5 }];   // a rescan can measure a file a little differently

        var moves = LibraryMerger.Merge(existing, [moved, B(@"C:\b\Other", "1.mp3")], roots: [@"C:\b"], looseFiles: []);

        var dune = existing.Single(b => b.Title == "Dune");
        Assert.Same(old, dune);
        Assert.Equal(@"C:\b\Frank Herbert\Dune", dune.Id);
        Assert.Equal([@"C:\b\Frank Herbert\Dune\1.mp3", @"C:\b\Frank Herbert\Dune\2.mp3"], dune.Files.Select(f => f.Path));
        Assert.Equal((1, 33.0, 1, false), (dune.FileIndex, dune.PositionSec, dune.Bookmarks.Count, dune.Missing));
        Assert.Equal(2, existing.Count);
        Assert.Equal([(@"C:\b\Herbert\Dune", @"C:\b\Frank Herbert\Dune")], moves);
    }

    [Fact]
    public void TwoNewFoldersThatMatchOneMissingBookLeaveItMissing()
    {
        var old = B(@"C:\b\Herbert\Dune", "1.mp3");
        old.PositionSec = 33;
        var existing = new List<Book> { old };

        var moves = LibraryMerger.Merge(existing, [B(@"C:\b\A\Dune", "1.mp3"), B(@"C:\b\B\Dune", "1.mp3")], roots: [@"C:\b"], looseFiles: []);

        Assert.Empty(moves);
        Assert.Equal(3, existing.Count);
        Assert.True(old.Missing);
        Assert.Equal(@"C:\b\Herbert\Dune", old.Id);
    }

    // "Book 1" holding 01.mp3 and 02.mp3 is a common shape, so the names alone do not make it the same book.
    [Fact]
    public void AnotherBookWithTheSameFolderAndFileNamesButOtherLengthsDoesNotTakeTheMissingBooksPlace()
    {
        var old = B(@"C:\b\Herbert\Book 1", "01.mp3", "02.mp3");
        old.PositionSec = 33; old.Bookmarks.Add(new Bookmark(0, 5, "n", DateTime.UtcNow));
        var existing = new List<Book> { old };
        var other = B(@"C:\b\Austen\Book 1", "01.mp3", "02.mp3");
        other.Files = [other.Files[0], other.Files[1] with { DurationSec = 63 }];

        var moves = LibraryMerger.Merge(existing, [other], roots: [@"C:\b"], looseFiles: []);

        Assert.Empty(moves);
        Assert.Equal((@"C:\b\Herbert\Book 1", true, 33.0, 1), (old.Id, old.Missing, old.PositionSec, old.Bookmarks.Count));
        Assert.Equal(2, existing.Count);
    }

    [Fact]
    public void ANewFolderWithTheSameNameButOtherFilesIsANewBook()
    {
        var old = B(@"C:\b\Herbert\Dune", "1.mp3");
        old.PositionSec = 33;
        var existing = new List<Book> { old };

        var moves = LibraryMerger.Merge(existing, [B(@"C:\b\A\Dune", "01.mp3")], roots: [@"C:\b"], looseFiles: []);

        Assert.Empty(moves);
        Assert.Equal(2, existing.Count);
        Assert.True(old.Missing);
    }

    // One book folder dropped onto the window becomes a library folder, so the book's id is the library folder itself.
    [Theory]
    [InlineData(@"E:\Dune")]
    [InlineData(@"E:\Dune\")]
    public void ABookThatIsItsOwnLibraryFolderIsKeptWhileTheFolderIsAway(string root)
    {
        var book = B(@"E:\Dune", "1.mp3");
        var existing = new List<Book> { book };

        LibraryMerger.Merge(existing, [], roots: [root], looseFiles: []);

        Assert.Same(book, Assert.Single(existing));
        Assert.True(book.Missing);
    }

    [Fact]
    public void ABookOnADriveThatIsALibraryFolderIsKeptWhileTheDriveIsAway()
    {
        var book = B(@"E:\Dune", "1.mp3");
        var existing = new List<Book> { book };

        LibraryMerger.Merge(existing, [], roots: [@"E:\"], looseFiles: []);

        Assert.Same(book, Assert.Single(existing));
        Assert.True(book.Missing);
    }

    [Fact]
    public void CompanionsComeFromTheFreshScan()
    {
        var old = B(@"C:\b\one", "1.mp3");
        var fresh = B(@"C:\b\one", "1.mp3");
        fresh.Companions = [@"C:\b\one\notes.txt"];
        var existing = new List<Book> { old };

        LibraryMerger.Merge(existing, [fresh]);

        Assert.Equal([@"C:\b\one\notes.txt"], old.Companions);
    }

    [Fact]
    public void ExistingBookKeepsStateAndGetsFreshFiles()
    {
        var old = B(@"C:\b\one", "1.mp3");
        old.State = BookState.Started; old.PositionSec = 33;
        old.Bookmarks.Add(new Bookmark(0, 5, "n", DateTime.UtcNow));
        old.Characters.Add(new Character("A", "B"));
        old.History.Add(new HistoryEntry(HistoryKind.Seek, 0, 1, DateTime.UtcNow));
        old.ListenedSec = 99;
        var existing = new List<Book> { old };

        LibraryMerger.Merge(existing, [B(@"C:\b\one", "1.mp3", "2.mp3")]);

        var merged = Assert.Single(existing);
        Assert.Same(old, merged);
        Assert.Equal(2, merged.Files.Count);
        Assert.Equal(2, merged.Chapters.Count);
        Assert.Equal(BookState.Started, merged.State);
        Assert.Equal(33, merged.PositionSec);
        Assert.Single(merged.Bookmarks);
        Assert.Single(merged.Characters);
        Assert.Single(merged.History);
        Assert.Equal(99, merged.ListenedSec);
        Assert.Equal(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), merged.AddedUtc);
        Assert.False(merged.Missing);
    }

    [Fact]
    public void NewBookIsAddedAndVanishedBookIsMarkedMissing()
    {
        var existing = new List<Book> { B(@"C:\b\gone", "1.mp3") };
        LibraryMerger.Merge(existing, [B(@"C:\b\new", "1.mp3")]);
        Assert.Equal(2, existing.Count);
        Assert.True(existing.Single(b => b.Id == @"C:\b\gone").Missing);
        Assert.False(existing.Single(b => b.Id == @"C:\b\new").Missing);
    }

    [Fact]
    public void MissingBookThatReturnsIsUnmarked()
    {
        var old = B(@"C:\b\back", "1.mp3"); old.Missing = true;
        LibraryMerger.Merge([old], [B(@"C:\b\back", "1.mp3")]);
        Assert.False(old.Missing);
    }

    [Fact]
    public void FileIndexIsClampedWhenFilesShrink()
    {
        var old = B(@"C:\b\x", "1.mp3", "2.mp3", "3.mp3"); old.FileIndex = 2; old.PositionSec = 10;
        LibraryMerger.Merge([old], [B(@"C:\b\x", "1.mp3")]);
        Assert.Equal(0, old.FileIndex);
        Assert.Equal(0, old.PositionSec);
    }

    [Fact]
    public void IdComparisonIgnoresCase()
    {
        var existing = new List<Book> { B(@"C:\b\Case", "1.mp3") };
        LibraryMerger.Merge(existing, [B(@"c:\B\case", "1.mp3")]);
        Assert.Single(existing);
    }

    // Tags are read again on every scan, so a narrator added to the files or taken out of them reaches the book.
    [Fact]
    public void ARescanTakesTheNarratorFromTheTags()
    {
        var existing = new List<Book> { B(@"C:\b\one", "1.mp3") };
        var tagged = B(@"C:\b\one", "1.mp3");
        tagged.Narrator = "Ray Porter";

        LibraryMerger.Merge(existing, [tagged]);
        Assert.Equal("Ray Porter", existing.Single().Narrator);
        LibraryMerger.Merge(existing, [B(@"C:\b\one", "1.mp3")]);
        Assert.Null(existing.Single().Narrator);
    }
}
