using Audlet.Data;
using Audlet.Library;
using Audlet.Models;
using Audlet.Player;
using Audlet.Tests.E2E;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

// A book that leaves the library while it is the loaded one is let go: nothing plays it, saves a place onto it or opens
// it at the next start, and the window is as it is with no book.
public class RemovedBookTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wap-removed-" + Guid.NewGuid().ToString("N"));
    private readonly FakePlayer _player = new() { DurationSec = 1 };
    private readonly FakeShell _shell = new() { Confirms = true };

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private AppStore Store()
    {
        var store = new AppStore(Path.Combine(_dir, "data")) { DebounceMs = Timeout.Infinite };
        store.Load();
        return store;
    }

    private MainViewModel Main(AppStore store) =>
        new(store, new PlaybackController(_player, store, UiTimer.Every), new CoverCache(Path.Combine(_dir, "covers"), new WpfCoverCodec()), _shell);

    private (Book? Book, bool Playing, bool Open, string? LastBookId) Loaded(MainViewModel main) =>
        (main.Controller.CurrentBook, main.Controller.IsPlaying, _player.IsOpen, main.Store.Settings.LastBookId);

    [Fact]
    public void RemovingTheLoadedBookFromItsCardStopsItAndNothingSavesItBack()
    {
        var store = Store();
        var folder = Path.Combine(_dir, "Elsewhere", "Emma");
        AppSession.WriteTone(Path.Combine(folder, "01.wav"), 1, 600);
        var emma = new Book
        {
            Id = folder, Title = "Emma", State = BookState.Started, PositionSec = 0.5, DozeFileIndex = 0, DozePositionSec = 0.2,
            Files = [new AudioFile(Path.Combine(folder, "01.wav"), 1, "01")],
        };
        store.Library.Books.Add(emma);
        var main = Main(store);
        main.Controller.LoadBook(emma, play: true);   // the doze prompt comes up as it plays
        main.Controller.StartSleep(30);
        emma.Missing = true;   // its drive went while it played, so its card offers Remove from library

        new LibraryViewModel(main, Section.Library).RemoveFromLibraryCommand.Execute(emma);

        Assert.Equal(((Book?)null, false, false, (string?)null), Loaded(main));
        Assert.Equal((false, false), (main.Controller.SleepActive, main.Controller.DozePromptVisible));
        main.Controller.Shutdown();   // the save on quit
        var saved = Store();
        Assert.Empty(saved.Library.Books);
        Assert.Null(saved.Settings.LastBookId);
    }

    // As with a pause, the listening up to the removal is counted in the statistics.
    [Fact]
    public void ListeningUpToTheRemovalStaysInTheStatistics()
    {
        var store = Store();
        var file = Path.Combine(_dir, "Elsewhere", "Emma.wav");
        AppSession.WriteTone(file, 1, 600);
        var emma = new Book { Id = file, Title = "Emma", Files = [new AudioFile(file, 1, "01")] };
        store.Library.Books.Add(emma);
        var main = Main(store);
        main.Controller.LoadBook(emma, play: true);
        Thread.Sleep(1100);   // no tick counts it meanwhile here, so the removal counts all of it or none
        emma.Missing = true;

        new LibraryViewModel(main, Section.Library).RemoveFromLibraryCommand.Execute(emma);

        Assert.NotEqual(0, store.Stats.Days.Sum(d => d.ListenedSec));
    }

    [Fact]
    public async Task RemovingTheFolderOfThePlayingBookStopsItAtOnceEvenWhileAScanRuns()
    {
        var folder = Path.Combine(_dir, "Books");
        AppSession.WriteTone(Path.Combine(folder, "Dune", "01.wav"), 1, 440);
        var store = Store();
        store.Settings.RootFolders.Add(folder);
        var main = Main(store);
        await main.RescanAsync();
        main.Controller.LoadBook(store.Library.Books.Single(), play: true);
        main.IsScanning = true;   // the scan at start is still running, so the rescan after the removal waits for it to end

        await new SettingsViewModel(main).RemoveRootCommand.ExecuteAsync(folder);

        Assert.Equal(((Book?)null, false, false, (string?)null), Loaded(main));
    }

    [Fact]
    public async Task RemovingTheDroppedFileOfThePlayingBookStopsIt()
    {
        var file = Path.Combine(_dir, "Loose", "Emma.wav");
        AppSession.WriteTone(file, 1, 600);
        var store = Store();
        var main = Main(store);
        await main.AddDroppedAsync([file]);
        main.Controller.LoadBook(store.Library.Books.Single(), play: true);
        main.IsScanning = true;   // a scan is still running, so the rescan after the removal is not what lets go of the book

        await new SettingsViewModel(main).RemoveLooseCommand.ExecuteAsync(file);

        Assert.Equal(((Book?)null, false, false, (string?)null), Loaded(main));
    }

    // A loaded book that has not played yet has nothing to lose, so a rescan drops it once its folder has left Settings.
    [Fact]
    public async Task ARescanThatDropsTheLoadedBookLeavesNowPlaying()
    {
        var folder = Path.Combine(_dir, "Books");
        AppSession.WriteTone(Path.Combine(folder, "Dune", "01.wav"), 1, 440);
        var store = Store();
        store.Settings.RootFolders.Add(folder);
        var main = Main(store);
        await main.RescanAsync();
        main.Controller.LoadBook(store.Library.Books.Single(), play: false);
        main.Section = Section.NowPlaying;
        store.Settings.RootFolders.Clear();

        await main.RescanAsync();

        Assert.Empty(store.Library.Books);
        Assert.Equal(((Book?)null, false, false, (string?)null), Loaded(main));
        Assert.Equal(Section.Library, main.Section);
    }
}
