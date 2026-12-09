using Audlet.Models;

namespace Audlet.Library;

public static class LibraryMerger
{
    // Books that are no longer found are kept as "missing" while their root is still configured (an unplugged drive),
    // and dropped once the root itself has been removed from Settings, unless the listener would lose a place,
    // bookmarks or history with them: those stay as missing. Removing a folder in Settings drops its books itself.
    public static List<(string From, string To)> Merge(List<Book> existing, IReadOnlyList<Book> scanned, IEnumerable<string>? roots = null, IEnumerable<string>? looseFiles = null)
    {
        var rootList = roots?.ToList();
        var looseSet = new HashSet<string>(looseFiles ?? [], StringComparer.OrdinalIgnoreCase);
        var byId = existing.ToDictionary(b => b.Id, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // A book folder that was moved, or whose parent was renamed, comes back as a new id with the same folder name and
        // files. When exactly one book not found matches exactly one new one, it takes the new id and keeps its state.
        var moves = new List<(string From, string To)>();
        var scannedIds = new HashSet<string>(scanned.Select(b => b.Id), StringComparer.OrdinalIgnoreCase);
        var unseen = existing.Where(b => !scannedIds.Contains(b.Id)).ToList();
        var arrived = scanned.Where(b => !byId.ContainsKey(b.Id)).ToList();
        foreach (var fresh in arrived)
        {
            var match = unseen.Where(b => SameBook(b, fresh)).ToList();
            if (match.Count != 1 || arrived.Count(f => SameBook(match[0], f)) != 1) continue;
            var old = match[0];
            unseen.Remove(old);
            byId.Remove(old.Id);
            moves.Add((old.Id, fresh.Id));
            old.Id = fresh.Id;
            byId[old.Id] = old;
        }

        foreach (var fresh in scanned)
        {
            seen.Add(fresh.Id);
            if (byId.TryGetValue(fresh.Id, out var old))
            {
                old.Files = fresh.Files;
                old.Chapters = fresh.Chapters;
                old.Companions = fresh.Companions;
                old.Breadcrumb = fresh.Breadcrumb;
                old.Series = fresh.Series;
                old.SeriesIndex = fresh.SeriesIndex;
                old.Narrator = fresh.Narrator;
                if (string.IsNullOrWhiteSpace(old.Title)) old.Title = fresh.Title;
                if (string.IsNullOrWhiteSpace(old.Author)) old.Author = fresh.Author;
                old.Missing = false;
                if (old.FileIndex >= old.Files.Count) { old.FileIndex = 0; old.PositionSec = 0; }
            }
            else
            {
                existing.Add(fresh);
                byId[fresh.Id] = fresh;
            }
        }
        foreach (var book in existing.ToList())
        {
            if (seen.Contains(book.Id)) continue;
            var stillConfigured = rootList is null || looseSet.Contains(book.Id) || rootList.Any(r => IsUnder(book.Id, r));
            if (stillConfigured || book.HasState()) book.Missing = true;
            else existing.Remove(book);
        }
        return moves;
    }

    // Names alone are shared by many books ("Book 1" holding 01.mp3), so each file must also be as long, to within the
    // 2 s by which two scans of one file can differ.
    private static bool SameBook(Book a, Book b) =>
        Name(a.Id).Equals(Name(b.Id), StringComparison.OrdinalIgnoreCase) && a.Files.Count == b.Files.Count &&
        a.Files.Zip(b.Files).All(p => Path.GetFileName(p.First.Path).Equals(Path.GetFileName(p.Second.Path), StringComparison.OrdinalIgnoreCase)
                                      && Math.Abs(p.First.DurationSec - p.Second.DurationSec) <= 2);

    private static string Name(string id) => Path.GetFileName(id.TrimEnd(Path.DirectorySeparatorChar));

    // A book is under a library folder when it lies inside it or is that folder: one book folder dropped onto the window
    // becomes a library folder of its own.
    public static bool IsUnder(string id, string root) =>
        (id.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar)
            .StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
