using System.Runtime.InteropServices;
using Audlet.Data;
using Audlet.Library;
using Audlet.Models;
using Audlet.Player;
using Audlet.Tests.E2E;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

// The taskbar jump list: Play or pause, and the books played last, each a command line that starts Audlet. What comes in
// that way is read like any other command line.
public class JumpListTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wap-jump-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private static Book Played(string title, int minutesAgo, bool missing = false) =>
        new() { Id = @"C:\Books\" + title, Title = title, LastPlayedUtc = DateTime.UtcNow.AddMinutes(-minutesAgo), Missing = missing };

    [Fact]
    public void TheBooksPlayedLastComeFirstAndOnlyAFew()
    {
        Book[] books = [Played("Emma", 30), new() { Id = @"C:\Books\Never", Title = "Never" }, Played("Dune", 5), Played("Gone", 1, missing: true),
            Played("Circe", 60), Played("Piranesi", 90), Played("Middlemarch", 120), Played("Ulysses", 200)];

        Assert.Equal(["Dune", "Emma", "Circe", "Piranesi", "Middlemarch"], RecentBooks.Of(books).Select(b => b.Title));
    }

    // A title from the tags can hold line breaks, control characters or a whole blurb; the list shows one short line.
    [Theory]
    [InlineData("Dune", "Dune")]
    [InlineData("  Dune:\r\n\tMessiah\0 ", "Dune: Messiah")]
    [InlineData("Ünïcödé 書 & \"quotes\" 100% <b>", "Ünïcödé 書 & \"quotes\" 100% <b>")]
    [InlineData("", "Untitled folder")]
    [InlineData(" \n ", "Untitled folder")]
    public void TheTitleIsOneReadableLine(string title, string shown) =>
        Assert.Equal(shown, RecentBooks.Title(new Book { Id = @"C:\Books\Untitled folder", Title = title }));

    [Fact]
    public void ALongTitleIsCutWithoutSplittingACharacter()
    {
        var shown = RecentBooks.Title(new Book { Id = @"C:\x", Title = new string('a', 58) + "🎧🎧 and the rest of a very long title" });
        Assert.Equal(new string('a', 58) + "…", shown);   // the emoji at the cut is two UTF-16 units and goes whole
        Assert.Equal(60, RecentBooks.Title(new Book { Id = @"C:\x", Title = new string('b', 500) }).Length);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CommandLineToArgvW(string commandLine, out int count);

    // Split as Windows splits the command line it starts the exe with.
    private static string[] Split(string commandLine)
    {
        var argv = CommandLineToArgvW(commandLine, out var count);
        try { return [.. Enumerable.Range(0, count).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size))!).Skip(1)]; }
        finally { Marshal.FreeHGlobal(argv); }
    }

    // A book's entry starts Audlet with the book's path, which reads back as that one path, whatever the name holds.
    [Theory]
    [InlineData(@"C:\Books\Dune")]
    [InlineData(@"C:\Books\Dune & Messiah (1969) 100% ^unabridged^")]
    [InlineData(@"C:\Books\Ünïcödé 書 🎧\Kapitel – 1.m4b")]
    [InlineData(@"\\server\share\Books\Emma")]
    public void ABooksArgumentReadsBackAsItsPath(string id)
    {
        var launch = OpenedPaths.Parse(Split("Audlet.exe " + RecentBooks.Argument(new Book { Id = id })), @"C:\Windows");
        Assert.Equal([id], launch.Paths);
        Assert.False(launch.Startup || launch.PlayPause);
    }

    [Fact]
    public void ABookOnALongPathReadsBackAsItsPath()
    {
        var id = Path.Combine([@"C:\Books", .. Enumerable.Repeat("A folder name of some length", 20)]);
        Assert.Equal([id], OpenedPaths.Parse(Split("Audlet.exe " + RecentBooks.Argument(new Book { Id = id })), @"C:\Windows").Paths);
    }

    [Theory]
    [InlineData("--play-pause")]
    [InlineData("--PLAY-PAUSE")]
    public void ThePlayOrPauseSwitchIsReadAsOne(string arg)
    {
        var launch = OpenedPaths.Parse([arg], _dir);
        Assert.True(launch.PlayPause);
        Assert.Empty(launch.Paths);
        Assert.True(OpenedPaths.Parse(launch.Args, @"C:\").PlayPause);   // and so it is in the copy it is handed to
        Assert.False(OpenedPaths.Parse(["--startup", arg], _dir).PlayPause);   // a start at sign-in plays nothing
    }

    private MainViewModel Main()
    {
        var store = new AppStore(Path.Combine(_dir, "data")) { DebounceMs = Timeout.Infinite };
        store.Load();
        store.Settings.RootFolders.Add(Path.Combine(_dir, "Books"));
        return new MainViewModel(store, new PlaybackController(new FakePlayer(), store, UiTimer.Every), new CoverCache(Path.Combine(_dir, "covers"), new WpfCoverCodec()), new FakeShell());
    }

    // Play or pause acts on the book loaded, where the window is, even hidden in the tray; with none loaded the window shows.
    [Fact]
    public void PlayOrPausePlaysAndPausesTheLoadedBookWithoutShowingTheWindow() => RescanTests.OnUiThread(async () =>
    {
        AppSession.WriteTone(Path.Combine(_dir, @"Books\Dune\01.wav"), 2, 440);
        var main = Main();
        var playPause = OpenedPaths.Parse(["--play-pause"], _dir);
        Assert.True(main.Take(playPause));   // nothing loaded yet
        Assert.False(main.Controller.IsPlaying);

        await main.RescanAsync();
        main.Controller.LoadBook(main.Store.Library.Books.Single(), play: false);

        Assert.False(main.Take(playPause));
        Assert.True(main.Controller.IsPlaying);
        Assert.False(main.Take(playPause));
        Assert.False(main.Controller.IsPlaying);
    });

    // A book's entry is a path, so it goes the way of Open with: the book plays from its saved place, or a book no longer
    // in the library is refused with a message.
    [Fact]
    public void ABooksEntryOpensItAtItsSavedPlaceAndAGoneOneIsRefused() => RescanTests.OnUiThread(async () =>
    {
        AppSession.WriteTone(Path.Combine(_dir, @"Books\Dune\01.wav"), 2, 440);
        AppSession.WriteTone(Path.Combine(_dir, @"Books\Dune\02.wav"), 2, 440);
        var main = Main();
        await main.RescanAsync();
        var dune = main.Store.Library.Books.Single();
        (dune.FileIndex, dune.PositionSec) = (1, 1.5);

        Assert.True(main.Take(OpenedPaths.Parse(Split("Audlet.exe " + RecentBooks.Argument(dune)), _dir)));
        for (var i = 0; i < 200 && !main.Controller.IsPlaying; i++) await Task.Delay(50);   // the disk is read away from the UI thread

        Assert.Same(dune, main.Controller.CurrentBook);
        Assert.Equal((1, 1.5), (main.Controller.FileIndex, main.Controller.PositionSec));
        Assert.True(main.Controller.IsPlaying);

        Assert.True(main.Take(OpenedPaths.Parse([RecentBooks.Argument(new Book { Id = Path.Combine(_dir, @"Elsewhere\Gone") })], _dir)));
        for (var i = 0; i < 200 && main.Toast != "Cannot open Gone"; i++) await Task.Delay(50);
        Assert.Equal("Cannot open Gone", main.Toast);
        Assert.Same(dune, main.Controller.CurrentBook);
    });
}
