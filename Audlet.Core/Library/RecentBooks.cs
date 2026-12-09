using System.Text.RegularExpressions;
using Audlet.Models;

namespace Audlet.Library;

// The books the taskbar jump list offers, each opening at its saved place: the few played last.
public static class RecentBooks
{
    public const int Count = 5;
    private const int TitleLength = 60;

    // Played most recently first. A missing book is left out until a scan finds its files again.
    public static List<Book> Of(IEnumerable<Book> books) =>
        books.Where(b => b.LastPlayedUtc is not null && !b.Missing).OrderByDescending(b => b.LastPlayedUtc).Take(Count).ToList();

    // One line of readable length, as a tag may hold line breaks or a whole blurb. An untitled book shows its folder or file name.
    public static string Title(Book book)
    {
        var title = Regex.Replace(book.Title, @"[\s\p{Cc}]+", " ").Trim();
        if (title.Length == 0) title = Path.GetFileNameWithoutExtension(Path.TrimEndingDirectorySeparator(book.Id)) is { Length: > 0 } name ? name : book.Id;
        if (title.Length <= TitleLength) return title;
        var cut = char.IsHighSurrogate(title[TitleLength - 2]) ? TitleLength - 2 : TitleLength - 1;   // a character in two UTF-16 units goes whole
        return title[..cut] + "…";
    }

    // The book's path as one quoted argument, which OpenedPaths.Parse reads back as that path.
    public static string Argument(Book book) => "\"" + book.Id + "\"";
}
