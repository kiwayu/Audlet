using Audlet.Models;

namespace Audlet.Library;

// The heading over a group of the library's books: the author, series or narrator they share.
public sealed record GroupHeading(string Name);

// The library's books under headings, as one list of headings and books. Groups come in the order a person looks their
// names up, books without a value for the grouping last; each group keeps the order its books came in, a series by number.
public static class BookGroups
{
    private static readonly string[] Particles = ["de", "du", "da", "di", "del", "della", "des", "la", "le", "van", "von", "der", "den"];
    private static readonly string[] Suffixes = ["Jr", "Jr.", "Sr", "Sr.", "II", "III", "IV"];
    private static readonly string[] Articles = ["The ", "A ", "An "];

    public static List<object> Arrange(IEnumerable<Book> books, GroupMode by)
    {
        if (by == GroupMode.None) return [.. books];
        var entries = new List<object>();
        var none = by switch { GroupMode.Author => "Unknown author", GroupMode.Series => "Not in a series", _ => "Unknown narrator" };
        // A tag that reads as the heading for no value, as "Unknown Author" does, is no value.
        var groups = books.GroupBy(b => Value(b, by)?.Trim() is { } v && !v.Equals(none, StringComparison.CurrentCultureIgnoreCase) ? v : "", StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(g => g.Key.Length == 0)
            .ThenBy(g => FilingName(g.Key, by), StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(g => g.Key, StringComparer.Ordinal);
        foreach (var group in groups)
        {
            entries.Add(new GroupHeading(group.Key.Length > 0 ? group.Key : none));
            entries.AddRange(by == GroupMode.Series && group.Key.Length > 0 ? group.OrderBy(b => b.SeriesIndex ?? double.MaxValue) : group);   // OrderBy keeps ties in the given order
        }
        return entries;
    }

    private static string? Value(Book b, GroupMode by) => by switch { GroupMode.Author => b.Author, GroupMode.Series => b.Series, _ => b.Narrator };

    // Where a person looks a name up: a series without its article, "The Expanse" under Expanse; a person by surname,
    // "Ursula K. Le Guin" as "Le Guin, Ursula K.", and a book by several people under the first of them.
    public static string FilingName(string name, GroupMode by)
    {
        if (by == GroupMode.Series) return Articles.FirstOrDefault(a => name.StartsWith(a, StringComparison.OrdinalIgnoreCase) && name.Length > a.Length) is { } article ? name[article.Length..] : name;
        var person = name.Split(['&', ';', '/'])[0].Split(" and ")[0].Trim();
        if (person.IndexOf(',') is var comma and > 0)
        {
            if (!person[..comma].Trim().Contains(' ')) return person;   // written surname first already
            person = person[..comma].Trim();
        }
        var words = person.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        // A suffix, or an initial written last ("Ada Dalton B."), is not the surname; a lone letter is, as in "Malcolm X".
        while (words.Count > 1 && (Suffixes.Contains(words[^1]) || words[^1] is [var initial, '.'] && char.IsLetter(initial))) words.RemoveAt(words.Count - 1);
        if (words.Count <= 1) return string.Join(' ', words);
        var surname = words.Count - 1;
        while (surname > 1 && Particles.Contains(words[surname - 1], StringComparer.OrdinalIgnoreCase)) surname--;
        return string.Join(' ', words[surname..]) + ", " + string.Join(' ', words[..surname]);
    }
}
