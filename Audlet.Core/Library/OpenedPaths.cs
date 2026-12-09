using Audlet.Models;

namespace Audlet.Library;

public enum OpenStep { Play, Scan, Add, Refuse }

// Paths handed to Audlet to open, by Explorer's Open with or a command line. They are untrusted: each is read as a path,
// then checked against the disk and the library before anything acts on it.
public static class OpenedPaths
{
    // Full paths in the order given, without repeats. A relative one is taken from dir, the folder the launch ran in.
    // Quotes left around a path are dropped, as is text that is no path.
    public static List<string> Parse(IEnumerable<string> args, string dir)
    {
        var paths = new List<string>();
        foreach (var arg in args)
        {
            var text = arg.Trim().Trim('"');
            if (text.Length == 0) continue;
            string full;
            try { full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(text, dir)); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException) { continue; }
            if (!paths.Contains(full, StringComparer.OrdinalIgnoreCase)) paths.Add(full);
        }
        return paths;
    }

    // A book the library has plays at its saved place. A file or folder in a library folder, or of a book whose files had
    // gone missing, waits for a scan to find it. Any other audio file is added as a dropped one is. Anything else (a
    // folder outside the library, another kind of file, a path that is not there) is refused.
    public static OpenStep Decide(string path, IReadOnlyList<Book> books, IReadOnlyList<string> roots)
    {
        var audio = AudioExtensions.IsAudio(path) && File.Exists(path);
        if (!audio && !Directory.Exists(path)) return OpenStep.Refuse;
        var book = BookOf(path, books);
        if (book is { Missing: false }) return OpenStep.Play;
        if (book is not null || roots.Any(r => LibraryMerger.IsUnder(path, r))) return OpenStep.Scan;
        return audio ? OpenStep.Add : OpenStep.Refuse;
    }

    // The book that is this folder or file, or holds this file.
    public static Book? BookOf(string path, IEnumerable<Book> books) =>
        books.FirstOrDefault(b => b.Id.Equals(path, StringComparison.OrdinalIgnoreCase) || b.Files.Any(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase)));
}
