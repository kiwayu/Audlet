using System.Runtime.InteropServices;
using Audlet.Models;
using Microsoft.Win32.SafeHandles;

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

    // What the disk says of an opened path: an audio file, a folder or neither, in the library's own spelling of it.
    public static Found Look(string path, IReadOnlyList<string> roots, IReadOnlyList<string> loose, Func<string, string?> finalPath)
    {
        var audio = AudioExtensions.IsAudio(path) && File.Exists(path);
        var folder = !audio && Directory.Exists(path);
        return new(audio || folder ? InLibrarySpelling(path, roots, loose, finalPath) : path, audio, folder);
    }

    // A path into a library folder or to a dropped file by another way in (a junction or link, a mapped drive against its
    // share's name, subst, a short 8.3 name, a \\?\ prefix) is the same file: Windows opens both at one final path. Only a
    // path in neither by its own spelling is read again, so a book opened as the library has it costs nothing more.
    private static string InLibrarySpelling(string path, IReadOnlyList<string> roots, IReadOnlyList<string> loose, Func<string, string?> finalPath)
    {
        if (loose.Contains(path, StringComparer.OrdinalIgnoreCase) || roots.Any(r => LibraryMerger.IsUnder(path, r)) || finalPath(path) is not { } final) return path;
        if (loose.FirstOrDefault(l => final.Equals(finalPath(l), StringComparison.OrdinalIgnoreCase)) is { } dropped) return dropped;
        foreach (var root in roots)
            if (finalPath(root) is { } at && LibraryMerger.IsUnder(final, at))
                return Path.Join(root, final[Path.TrimEndingDirectorySeparator(at).Length..].TrimStart(Path.DirectorySeparatorChar));
        return path;
    }

    // The path Windows opens a file or folder at, with links, junctions, mapped and subst drives and short names resolved;
    // null when it cannot be opened.
    public static string? FinalPath(string path)
    {
        // As .NET's own file calls do, a long local path gets the prefix that lifts the 260 character limit.
        using var handle = CreateFileW(path.Length < 260 || path.StartsWith(@"\\") ? path : @"\\?\" + path, 0, 7, IntPtr.Zero, 3, BackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid) return null;
        var buffer = new char[32768];
        var length = GetFinalPathNameByHandleW(handle, buffer, buffer.Length, 0);
        return length is > 0 and < 32768 ? new string(buffer, 0, length) : null;
    }

    private const uint BackupSemantics = 0x02000000;   // lets a folder be opened, as a file is, to read its path
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetFinalPathNameByHandleW(SafeFileHandle file, [Out] char[] path, int length, int flags);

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
