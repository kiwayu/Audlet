using Audlet.Library;
using Audlet.Models;
using Audlet.Tests.E2E;

namespace Audlet.Tests;

// What Explorer's Open with or a command line hands Audlet is untrusted: it is read as paths, and each path is checked
// against the disk and the library before anything acts on it.
public class OpenedPathsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wap-open-" + Guid.NewGuid().ToString("N"));

    public OpenedPathsTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    private string At(string relative) => Path.Combine(_dir, relative);

    [Fact]
    public void ArgumentsBecomeFullPathsInTheirOrderWithoutRepeats()
    {
        string[] args =
        [
            At(@"Downloads\b.mp3"),
            @"Ünïcödé 書\Kapitel 1 – Anfang.mp3",      // relative to the folder the launch ran in
            "\"" + At(@"With spaces\a b.m4b") + "\"",  // quotes left around a path
            At(@"Books\Dune") + "\\",                  // a folder written with its separator
            At(@"Books\Emma") + "\"",                  // "C:\Books\Emma\" on a command line arrives as C:\Books\Emma"
            At(@"DOWNLOADS\B.MP3"),                    // the first again
        ];

        Assert.Equal([At(@"Downloads\b.mp3"), At(@"Ünïcödé 書\Kapitel 1 – Anfang.mp3"), At(@"With spaces\a b.m4b"), At(@"Books\Dune"), At(@"Books\Emma")],
            OpenedPaths.Parse(args, _dir).Paths);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\"\"")]
    [InlineData("a\0b.mp3")]
    public void TextThatIsNoPathIsDropped(string arg) => Assert.Empty(OpenedPaths.Parse([arg], _dir).Paths);

    // What a launch hands the running copy is read there as a command line, with a folder of the running copy's own.
    [Theory]
    [InlineData(@"Books\Dune\01.wav", "x.mp3")]
    [InlineData("--startup")]
    public void ALaunchHandedOverReadsAsItDidAtTheLaunch(params string[] args)
    {
        var once = OpenedPaths.Parse(args, _dir);
        var again = OpenedPaths.Parse(once.Args, @"C:\");
        Assert.Equal(once.Startup, again.Startup);
        Assert.Equal(once.Paths, again.Paths);
    }

    // The start-up entry starts Audlet with --startup. That launch is Windows', not the listener's, so it opens nothing.
    [Theory]
    [InlineData("--startup")]
    [InlineData("--STARTUP")]
    [InlineData("\"--startup\"")]
    public void TheStartUpSwitchIsReadAsOne(string arg)
    {
        var launch = OpenedPaths.Parse([At(@"Books\Dune"), arg], _dir);
        Assert.True(launch.Startup);
        Assert.Empty(launch.Paths);
        Assert.False(OpenedPaths.Parse([At("--startup")], _dir).Startup);   // a file of that name, given by its path, is a path
    }

    // The library: Books holds Dune, scanned, and Emma, copied in since; Loose\Piranesi.wav was dropped onto the window,
    // and Loose\Gone.wav went missing while its drive was out. Downloads lies outside the library.
    private (List<Book> Books, List<string> Roots) Library()
    {
        foreach (var f in new[] { @"Books\Dune\01.wav", @"Books\Dune\02.wav", @"Books\Emma\01.wav", @"Loose\Piranesi.wav", @"Loose\Gone.wav", @"Downloads\Circe.m4b" })
            AppSession.WriteTone(At(f), 1, 440);
        File.WriteAllText(At(@"Books\Dune\cover.jpg"), "");
        File.WriteAllText(At(@"Downloads\notes.txt"), "");
        static AudioFile F(string path) => new(path, 1, Path.GetFileName(path));
        List<Book> books =
        [
            new() { Id = At(@"Books\Dune"), Files = [F(At(@"Books\Dune\01.wav")), F(At(@"Books\Dune\02.wav"))] },
            new() { Id = At(@"Loose\Piranesi.wav"), Files = [F(At(@"Loose\Piranesi.wav"))] },
            new() { Id = At(@"Loose\Gone.wav"), Files = [F(At(@"Loose\Gone.wav"))], Missing = true },
        ];
        return (books, [At("Books")]);
    }

    private List<string> Loose => [At(@"Loose\Piranesi.wav"), At(@"Loose\Gone.wav")];

    // Windows' final path as a test has it: Shortcut is Books by another way in, as a junction, a mapped drive against
    // its share's name, subst or a short 8.3 name would be, and Mapped\Piranesi.wav is the dropped Loose\Piranesi.wav.
    private string? Final(string path) => @"\\?\" + path.Replace(At("Shortcut"), At("Books"), StringComparison.OrdinalIgnoreCase)
        .Replace(At(@"Mapped\Piranesi.wav"), At(@"Loose\Piranesi.wav"), StringComparison.OrdinalIgnoreCase);

    [Theory]
    [InlineData(@"Shortcut\Dune\02.wav", OpenStep.Play)]   // a file of a book the library has
    [InlineData(@"SHORTCUT\dune", OpenStep.Play)]          // the book's folder, in other letters
    [InlineData(@"Shortcut\Emma\01.wav", OpenStep.Scan)]   // in a library folder, not yet scanned
    [InlineData(@"Mapped\Piranesi.wav", OpenStep.Play)]    // a dropped file
    [InlineData(@"Downloads\Circe.m4b", OpenStep.Add)]     // outside the library by any path
    public void APathToTheLibraryByAnotherWayInIsTheLibrarysOwn(string path, OpenStep step)
    {
        var (books, roots) = Library();
        foreach (var f in new[] { @"Shortcut\Dune\01.wav", @"Shortcut\Dune\02.wav", @"Shortcut\Emma\01.wav", @"Mapped\Piranesi.wav" }) AppSession.WriteTone(At(f), 1, 440);

        Assert.Equal(step, OpenedPaths.Decide(OpenedPaths.Look(At(path), roots, Loose, Final), books, roots));
    }

    // Only a path in no library folder or dropped file by its own spelling is read again, so a book opened as the library
    // has it costs no more than before.
    [Theory]
    [InlineData(@"Books\Dune\02.wav")]
    [InlineData(@"Loose\Piranesi.wav")]
    public void APathAsTheLibrarySpellsItIsNotReadAgain(string path)
    {
        var (books, roots) = Library();
        Assert.Equal(OpenStep.Play, OpenedPaths.Decide(OpenedPaths.Look(At(path), roots, Loose, _ => throw new InvalidOperationException("read again")), books, roots));
    }

    [Theory]
    [InlineData(@"Books\Dune\02.wav", OpenStep.Play)]       // a file of a book the library has
    [InlineData(@"books\dune\02.WAV", OpenStep.Play)]       // written in other letters
    [InlineData(@"Books\Dune", OpenStep.Play)]              // the book's folder
    [InlineData(@"Loose\Piranesi.wav", OpenStep.Play)]      // a dropped file
    [InlineData(@"Books\Emma\01.wav", OpenStep.Scan)]       // in a library folder, not yet scanned
    [InlineData(@"Books\Emma", OpenStep.Scan)]
    [InlineData(@"Loose\Gone.wav", OpenStep.Scan)]          // the drive is back, so a scan finds the book again
    [InlineData(@"Downloads\Circe.m4b", OpenStep.Add)]      // an audio file outside the library
    [InlineData(@"Downloads", OpenStep.Refuse)]             // a folder outside the library
    [InlineData(@"Books\Dune\cover.jpg", OpenStep.Refuse)]  // not audio
    [InlineData(@"Downloads\notes.txt", OpenStep.Refuse)]
    [InlineData(@"Downloads\nope.mp3", OpenStep.Refuse)]    // not there
    [InlineData(@"Downloads\a|b.mp3", OpenStep.Refuse)]     // no file can have this name
    [InlineData("Downloads\\\"Circe\".m4b", OpenStep.Refuse)]
    public void EachPathPlaysABookNeedsAScanIsAddedOrIsRefused(string path, OpenStep step)
    {
        var (books, roots) = Library();
        Assert.Equal(step, OpenedPaths.Decide(OpenedPaths.Look(At(path), roots, Loose, OpenedPaths.FinalPath), books, roots));
    }

    [Fact]
    public void AFileOnALongPathIsReadAndAddedLikeAnyOther()
    {
        var (books, roots) = Library();
        var path = Path.Combine([_dir, "Downloads", .. Enumerable.Repeat("A folder name of some length", 10), "01.wav"]);
        Assert.True(path.Length >= 300, $"the path is {path.Length} characters");
        AppSession.WriteTone(path, 1, 440);

        Assert.Equal([path], OpenedPaths.Parse([path], _dir).Paths);
        Assert.Equal(OpenStep.Add, OpenedPaths.Decide(OpenedPaths.Look(path, roots, Loose, OpenedPaths.FinalPath), books, roots));
    }
}
