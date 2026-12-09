using Audlet.Models;

namespace Audlet.Library;

public enum OpenStep { Play, Scan, Add, Refuse }

// An opened path as the disk has it: an audio file, a folder, or neither when it is not there or is another kind of file.
public sealed record Found(string Path, bool Audio, bool Folder);

// What a launch asks of Audlet. Startup: Windows started it at sign-in, which opens nothing. PlayPause: the jump list's
// Play or pause. Paths: files and folders to open.
public sealed record Launch(bool Startup, bool PlayPause, List<string> Paths)
{
    // Written out again for the copy already running, which reads them with Parse as it would a command line.
    public string[] Args => Startup ? [OpenedPaths.StartupSwitch] : PlayPause ? [OpenedPaths.PlayPauseSwitch, .. Paths] : [.. Paths];
}

// What Audlet is started with, by Explorer's Open with, the start-up entry, the jump list or a command line. It is
// untrusted: a known switch is read as one, anything else as a path, which is then checked against the disk and the
// library before anything acts on it.
public static class OpenedPaths
{
    public const string StartupSwitch = "--startup";
    public const string PlayPauseSwitch = "--play-pause";

    // Full paths in the order given, without repeats. A relative one is taken from dir, the folder the launch ran in.
    // Quotes left around a path are dropped, as is text that is no path. A start-up launch is Windows', not the
    // listener's, so it opens and plays nothing it may also have been given.
    public static Launch Parse(IEnumerable<string> args, string dir)
    {
        var paths = new List<string>();
        bool startup = false, playPause = false;
        foreach (var arg in args)
        {
            var text = arg.Trim().Trim('"');
            if (text.Equals(StartupSwitch, StringComparison.OrdinalIgnoreCase)) { startup = true; continue; }
            if (text.Equals(PlayPauseSwitch, StringComparison.OrdinalIgnoreCase)) { playPause = true; continue; }
            if (text.Length == 0) continue;
            string full;
            try { full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(text, dir)); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException) { continue; }
            if (!paths.Contains(full, StringComparer.OrdinalIgnoreCase)) paths.Add(full);
        }
        return startup ? new Launch(true, false, []) : new Launch(false, playPause, paths);
    }

    // What the disk says of an opened path: an audio file, a folder or neither.
    public static Found Look(string path)
    {
        var audio = AudioExtensions.IsAudio(path) && File.Exists(path);
        return new(path, audio, !audio && Directory.Exists(path));
    }

    // A book the library has plays at its saved place. A file or folder in a library folder, or of a book whose files had
    // gone missing, waits for a scan to find it. Any other audio file is added as a dropped one is. Anything else (a
    // folder outside the library, another kind of file, a path that is not there) is refused.
    public static OpenStep Decide(Found found, IReadOnlyList<Book> books, IReadOnlyList<string> roots)
    {
        if (!found.Audio && !found.Folder) return OpenStep.Refuse;
        var book = BookOf(found.Path, books);
        if (book is { Missing: false }) return OpenStep.Play;
        if (book is not null || roots.Any(r => LibraryMerger.IsUnder(found.Path, r))) return OpenStep.Scan;
        return found.Audio ? OpenStep.Add : OpenStep.Refuse;
    }

    // The book that is this folder or file, or holds this file.
    public static Book? BookOf(string path, IEnumerable<Book> books) =>
        books.FirstOrDefault(b => b.Id.Equals(path, StringComparison.OrdinalIgnoreCase) || b.Files.Any(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase)));
}
