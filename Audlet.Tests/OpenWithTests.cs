using Audlet.Data;
using Audlet.Library;
using Audlet.Player;
using Audlet.Tests.E2E;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

// Files opened with Audlet from Explorer or a command line: a file of a book the library has opens that book at its saved
// place, and any other audio file joins the library as a dropped one does and plays.
public class OpenWithTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wap-openwith-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private string Tone(string relative)
    {
        var path = Path.Combine(_dir, relative);
        AppSession.WriteTone(path, 2, 440);
        return path;
    }

    private MainViewModel Main(Func<string, string?>? finalPath = null)
    {
        var store = new AppStore(Path.Combine(_dir, "data")) { DebounceMs = Timeout.Infinite };
        store.Load();
        store.Settings.RootFolders.Add(Path.Combine(_dir, "Books"));
        return new MainViewModel(store, new PlaybackController(new FakePlayer(), store, UiTimer.Every), new CoverCache(Path.Combine(_dir, "covers"), new WpfCoverCodec()), new FakeShell())
            { FinalPath = finalPath ?? OpenedPaths.FinalPath };
    }

    private static async Task Until(Func<bool> done)
    {
        for (var time = System.Diagnostics.Stopwatch.StartNew(); !done() && time.Elapsed < TimeSpan.FromSeconds(20);) await Task.Delay(50);
    }

    // A file on a share that is slow to answer, or offline, is read away from the window, which goes on answering.
    [Fact]
    public void TheWindowGoesOnWhileTheDiskIsSlowToAnswer() => RescanTests.OnUiThread(async () =>
    {
        var circe = Tone(@"Downloads\Circe.wav");
        using var disk = new ManualResetEventSlim();
        var main = Main(p => { disk.Wait(TimeSpan.FromSeconds(10)); return OpenedPaths.FinalPath(p); });
        var time = System.Diagnostics.Stopwatch.StartNew();

        Assert.True(main.Take(OpenedPaths.Parse([circe], _dir)));

        Assert.True(time.Elapsed < TimeSpan.FromSeconds(2), $"the window waited {time.Elapsed} for the disk");
        disk.Set();
        await Until(() => main.Controller.CurrentBook is not null);
        Assert.Equal(circe, main.Controller.CurrentBook?.Id);
    });

    // Two files opened one after the other: the last plays, even when the disk answers for the first one later, and both
    // join the library.
    [Fact]
    public void TheLastFileOpenedPlaysAndTheOthersStillJoinTheLibrary() => RescanTests.OnUiThread(async () =>
    {
        var circe = Tone(@"Downloads\Circe.wav");
        var emma = Tone(@"Elsewhere\Emma.wav");
        using var slow = new ManualResetEventSlim();
        var main = Main(p => { if (p == circe) slow.Wait(TimeSpan.FromSeconds(10)); return OpenedPaths.FinalPath(p); });

        main.Take(OpenedPaths.Parse([circe], _dir));
        main.Take(OpenedPaths.Parse([emma], _dir));
        await Until(() => main.Controller.CurrentBook is not null);
        slow.Set();
        await Until(() => main.Store.Settings.LooseFiles.Count == 2 && !main.IsScanning);
        await Task.Delay(200);

        Assert.Equal(emma, main.Controller.CurrentBook?.Id);
        Assert.Equal([circe, emma], main.Store.Settings.LooseFiles.Order());
    });

    [Fact]
    public void AFileOfABookInTheLibraryPlaysThatBookFromItsSavedPlace() => RescanTests.OnUiThread(async () =>
    {
        Tone(@"Books\Dune\01.wav");
        var second = Tone(@"Books\Dune\02.wav");
        var main = Main();
        await main.RescanAsync();
        var dune = main.Store.Library.Books.Single();
        (dune.FileIndex, dune.PositionSec) = (1, 1.5);

        await main.OpenAsync([Path.Combine(_dir, @"Books\Dune\01.wav")]);

        Assert.Same(dune, main.Controller.CurrentBook);
        Assert.True(main.Controller.IsPlaying);
        Assert.Equal((1, 1.5), (main.Controller.FileIndex, main.Controller.PositionSec));
        Assert.Equal(Section.NowPlaying, main.Section);
        Assert.Single(main.Store.Library.Books);
        Assert.Empty(main.Store.Settings.LooseFiles);

        main.Controller.Pause();
        await main.OpenAsync([second]);   // the book already loaded goes on from where it is

        Assert.True(main.Controller.IsPlaying);
        Assert.Same(dune, main.Controller.CurrentBook);
    });

    // The library's folder reached another way, here through a junction, as a mapped drive, subst or a short name would
    // reach it: the book plays from its place and is not added again.
    [Fact]
    public void AFileOfABookOpenedByAnotherPathToItsFolderPlaysThatBook() => RescanTests.OnUiThread(async () =>
    {
        Tone(@"Books\Dune\01.wav");
        Tone(@"Books\Dune\02.wav");
        var main = Main();
        await main.RescanAsync();
        var dune = main.Store.Library.Books.Single();
        (dune.FileIndex, dune.PositionSec) = (1, 1.5);
        var junction = Path.Combine(_dir, "Shortcut");
        using (var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", junction, Path.Combine(_dir, "Books")]) { CreateNoWindow = true }))
            mklink!.WaitForExit();
        try
        {
            await main.OpenAsync([Path.Combine(junction, @"Dune\02.wav")]);

            Assert.Same(dune, main.Controller.CurrentBook);
            Assert.Equal((1, 1.5), (main.Controller.FileIndex, main.Controller.PositionSec));
            Assert.Single(main.Store.Library.Books);
            Assert.Empty(main.Store.Settings.LooseFiles);
        }
        finally { Directory.Delete(junction); }   // the junction alone: a delete of the folder holding it is refused
    });

    [Fact]
    public void AFileOutsideTheLibraryJoinsItAsADroppedFileAndPlaysOnce() => RescanTests.OnUiThread(async () =>
    {
        Tone(@"Books\Dune\01.wav");
        var circe = Tone(@"Downloads\Circe.wav");
        var main = Main();
        await main.RescanAsync();

        await main.OpenAsync([circe]);
        await main.OpenAsync([circe]);

        Assert.Equal([circe], main.Store.Settings.LooseFiles);
        Assert.Equal(["Circe", "Dune"], main.Store.Library.Books.Select(b => b.Title).Order());
        Assert.Equal(circe, main.Controller.CurrentBook?.Id);
        Assert.True(main.Controller.IsPlaying);
    });

    // The scan at start may still run when the file comes; the book plays once that scan has added it.
    [Fact]
    public void AFileOpenedWhileAScanRunsPlaysOnceTheScanHasIt() => RescanTests.OnUiThread(async () =>
    {
        Tone(@"Books\Dune\01.wav");
        var emma = Tone(@"Books\Emma\01.wav");   // copied into the library folder since the last scan
        var main = Main();

        var scan = main.RescanAsync();
        await main.OpenAsync([emma]);
        await scan;

        Assert.Equal(Path.Combine(_dir, @"Books\Emma"), main.Controller.CurrentBook?.Id);
        Assert.Empty(main.Store.Settings.LooseFiles);
        Assert.Equal(2, main.Store.Library.Books.Count);
    });

    [Fact]
    public void NothingThatCanBeOpenedLeavesTheLibraryAsItWas() => RescanTests.OnUiThread(async () =>
    {
        Tone(@"Books\Dune\01.wav");
        var notes = Path.Combine(_dir, @"Downloads\notes.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(notes)!);
        File.WriteAllText(notes, "");
        var main = Main();
        await main.RescanAsync();
        var before = main.Store.Library.Books.ToList();

        await main.OpenAsync([notes, Path.Combine(_dir, @"Downloads\gone.mp3"), Path.Combine(_dir, "Downloads")]);

        Assert.Equal(before, main.Store.Library.Books);
        Assert.Equal([Path.Combine(_dir, "Books")], main.Store.Settings.RootFolders);
        Assert.Empty(main.Store.Settings.LooseFiles);
        Assert.Null(main.Controller.CurrentBook);
        Assert.Equal("Cannot open notes.txt", main.Toast);
    });
}
