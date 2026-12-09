using Audlet.Models;
using Audlet.ViewModels;

namespace Audlet.Tests;

// A bookmark row says where its bookmark is by the title of its chapter, or by the chapter's number counted from one
// when the chapter has no title.
public class BookmarkRowTests
{
    private static readonly Book Book = new()
    {
        Id = "b", Files = [new AudioFile("1.mp3", 600, "01"), new AudioFile("2.mp3", 600, "02")],
        Chapters = [new Chapter("Arrakis", 0, 0, 300), new Chapter(" ", 0, 300, 600), new Chapter("The Desert", 1, 0, 600)],
    };

    [Theory]
    [InlineData(0, 10, "Arrakis")]
    [InlineData(0, 450, "Chapter 2")]
    [InlineData(1, 5, "The Desert")]
    public void ARowNamesTheChapterItsBookmarkIsIn(int file, double sec, string place) =>
        Assert.Equal(place, new BookmarkRow(Book, new Bookmark(file, sec, "", DateTime.UnixEpoch)).Place);

    // A book without chapters counts its files instead.
    [Fact]
    public void InABookWithoutChaptersARowCountsTheFileFromOne() =>
        Assert.Equal("Chapter 2", new BookmarkRow(new Book { Id = "c" }, new Bookmark(1, 5, "", DateTime.UnixEpoch)).Place);
}
