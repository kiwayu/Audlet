using Audlet.Models;

namespace Audlet.Library;

public sealed record FileMeta(double DurationSec, string? Title, string? Album, string? Artist, IReadOnlyList<Chapter> Chapters, string? Series = null, double? SeriesIndex = null, string? Narrator = null);

public sealed class LibraryScanner
{
    private static readonly System.Text.RegularExpressions.Regex DiscPart = new(@"^(cd|disc|disk|part|vol|volume)\s*[-_.]?\s*\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    // A folder the user may not read is passed over. Nothing is skipped by attribute: a Samba share or a folder with its own
    // icon marks book folders System, and hidden ones were always scanned. A drive's own folders are skipped by name.
    private static readonly EnumerationOptions Here = new() { IgnoreInaccessible = true, AttributesToSkip = 0 };
    private static readonly EnumerationOptions Below = new() { IgnoreInaccessible = true, AttributesToSkip = 0, RecurseSubdirectories = true };
    private static readonly HashSet<string> DriveFolders = new(["$RECYCLE.BIN", "System Volume Information"], StringComparer.OrdinalIgnoreCase);
    private readonly Func<string, FileMeta> _readMeta;

    public LibraryScanner(Func<string, FileMeta> readMeta) => _readMeta = readMeta;

    public IReadOnlyList<Book> Scan(IEnumerable<string> roots, IProgress<string>? progress = null, IEnumerable<string>? looseFiles = null)
    {
        var books = new List<Book>();
        foreach (var root in roots.Where(Directory.Exists))
            Walk(root, root, books, progress);
        foreach (var file in (looseFiles ?? []).Where(f => File.Exists(f) && AudioExtensions.IsAudio(f)))
            Passable(() => books.Add(Build(Path.GetDirectoryName(file)!, file, [file], Directory.EnumerateFiles(Path.GetDirectoryName(file)!, "*", Here).ToList(), progress)));
        return books;
    }

    // A folder that goes away during the scan (another program, or a network drop) leaves its books unfound, which the
    // merge keeps as missing; the rest of the scan goes on.
    private static void Passable(Action scan)
    {
        try { scan(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private void Walk(string root, string folder, List<Book> books, IProgress<string>? progress) => Passable(() =>
    {
        var listing = Directory.EnumerateFiles(folder, "*", Here).ToList();
        var files = listing.Where(AudioExtensions.IsAudio).OrderBy(f => f, NaturalComparer.Instance).ToList();
        var subs = Directory.EnumerateDirectories(folder, "*", Here).Where(d => !DriveFolders.Contains(Path.GetFileName(d))).OrderBy(d => d, NaturalComparer.Instance).ToList();
        var subsWithAudio = subs.Where(HasAudioBelow).ToList();

        // Shortcut: a folder holding only CD1/CD2-style sub-folders is one book; any other layout needs a manual merge later
        var discParts = files.Count == 0 && subsWithAudio.Count > 0 &&
                        subsWithAudio.All(d => DiscPart.IsMatch(Path.GetFileName(d)) && !Directory.EnumerateDirectories(d, "*", Here).Any(HasAudioBelow));
        if ((files.Count > 0 && subsWithAudio.Count == 0) || discParts)
        {
            // With no audio in any sub-folder, the audio below this folder is exactly its own files, already listed and sorted.
            books.Add(Build(root, folder, subsWithAudio.Count == 0 ? files : AllAudioBelow(folder).ToList(), listing, progress));
            return;
        }
        foreach (var file in files)
            books.Add(Build(root, file, [file], listing, progress));
        foreach (var sub in subsWithAudio)
            Walk(root, sub, books, progress);
    });

    private static bool HasAudioBelow(string folder) =>
        Directory.EnumerateFiles(folder, "*", Below).Any(AudioExtensions.IsAudio);

    private static IEnumerable<string> AllAudioBelow(string folder) =>
        Directory.EnumerateFiles(folder, "*", Below).Where(AudioExtensions.IsAudio)
            .OrderBy(f => f, NaturalComparer.Instance);

    // siblings: the files directly in the folder that holds the book's companions (the book folder, or a file book's folder).
    private Book Build(string root, string id, List<string> paths, List<string> siblings, IProgress<string>? progress)
    {
        progress?.Report(id);
        var isFolder = Directory.Exists(id);
        var files = new List<AudioFile>();
        var chapters = new List<Chapter>();
        FileMeta? first = null;
        for (var i = 0; i < paths.Count; i++)
        {
            var meta = _readMeta(paths[i]);
            first ??= meta;
            var title = string.IsNullOrWhiteSpace(meta.Title) ? Path.GetFileNameWithoutExtension(paths[i]) : meta.Title;
            files.Add(new AudioFile(paths[i], meta.DurationSec, title));
            if (meta.Chapters.Count > 0)
                chapters.AddRange(meta.Chapters.Select(c => c with { FileIndex = i }));
            else
                chapters.Add(new Chapter(title, i, 0, meta.DurationSec));
        }

        var parent = Path.GetDirectoryName(id)!;
        var breadcrumb = Path.GetRelativePath(root, parent);
        var fallbackTitle = Path.GetFileNameWithoutExtension(id);
        // Series from tags first, then from names like "Dune 03" or "03 - Dune Messiah" inside a series folder.
        var (series, seriesIndex) = first?.Series is { Length: > 0 } ? (first.Series, first.SeriesIndex)
            : SeriesInfo.Parse(fallbackTitle, breadcrumb == "." ? null : Path.GetFileName(parent));
        return new Book
        {
            Id = id,
            Title = isFolder ? (first?.Album is { Length: > 0 } album ? album : fallbackTitle)
                             : (first?.Title is { Length: > 0 } t ? t : fallbackTitle),
            Author = first?.Artist ?? "",
            Narrator = first?.Narrator,
            Breadcrumb = breadcrumb == "." ? "" : breadcrumb,
            Series = series,
            SeriesIndex = seriesIndex,
            Files = files,
            Chapters = chapters,
            Companions = FindCompanions(id, isFolder, siblings),
            AddedUtc = DateTime.UtcNow,
        };
    }

    private static readonly string[] CompanionExtensions = [".txt", ".pdf", ".srt"];

    // A folder book takes every companion file in its folder; a lone audio file takes the ones that share its name.
    private static List<string> FindCompanions(string id, bool isFolder, List<string> siblings)
    {
        var stem = isFolder ? null : Path.GetFileNameWithoutExtension(id);
        return siblings
            .Where(f => CompanionExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .Where(f => stem is null || Path.GetFileNameWithoutExtension(f).StartsWith(stem, StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, NaturalComparer.Instance).ToList();
    }
}
