using System.Reflection;
using System.Windows.Threading;
using Audlet.Data;
using Audlet.Models;

namespace Audlet.Tests;

public class AppStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wap-tests-" + Guid.NewGuid().ToString("N"));

    public AppStoreTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void LoadOnEmptyFolderGivesDefaults()
    {
        var store = new AppStore(_dir);
        store.Load();
        Assert.Empty(store.Library.Books);
        Assert.Equal(10, store.Settings.SmallRewindSec);
        Assert.Empty(store.Stats.Months);
    }

    [Fact]
    public void SaveNowThenLoadRoundTrips()
    {
        var store = new AppStore(_dir);
        store.Load();
        store.Library.Books.Add(new Book { Id = @"C:\b\one", Title = "One" });
        store.Settings.BigRewindSec = 90;
        store.Stats.Months.Add(new MonthStats { Month = "2026-09", ListenedSec = 5 });
        store.SaveNow();

        var again = new AppStore(_dir);
        again.Load();
        Assert.Equal("One", again.Library.Books.Single().Title);
        Assert.Equal(90, again.Settings.BigRewindSec);
        Assert.Equal(5, again.Stats.Months.Single().ListenedSec);
    }

    private string[] Titles(string file) =>
        System.Text.Json.JsonSerializer.Deserialize<LibraryFile>(File.ReadAllText(Path.Combine(_dir, file)), Json.Options)!.Books.Select(b => b.Title).ToArray();

    [Fact]
    public void EachSaveKeepsTheFileItReplacesAsBak()
    {
        var store = new AppStore(_dir);
        store.Load();
        store.Library.Books.Add(new Book { Id = @"C:\b\one", Title = "One" });
        store.SaveNow();
        store.Library.Books.Add(new Book { Id = @"C:\b\two", Title = "Two" });
        store.SaveNow();

        Assert.Equal(["One", "Two"], Titles("library.json"));
        Assert.Equal(["One"], Titles("library.json.bak"));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    private void WriteLibrary(string file, params string[] titles)
    {
        var path = Path.Combine(_dir, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new LibraryFile { Books = titles.Select(t => new Book { Id = @"C:\b\" + t, Title = t }).ToList() }, Json.Options));
    }

    // A power cut during a save can leave the file full of zeros.
    [Fact]
    public void ADamagedLibraryFileIsRestoredFromTheCopyKeptOnTheLastSave()
    {
        WriteLibrary("library.json.bak", "One");
        File.WriteAllBytes(Path.Combine(_dir, "library.json"), new byte[4096]);

        var store = new AppStore(_dir);
        store.Load();

        Assert.Equal(["One"], store.Library.Books.Select(b => b.Title));
        Assert.Equal(new byte[4096], File.ReadAllBytes(Path.Combine(_dir, "library.json.bad")));
        Assert.Equal(["One"], Titles("library.json"));
    }

    [Fact]
    public void AnEmptyLibraryFileWithADamagedBakIsRestoredFromTheNewestDailyBackup()
    {
        File.WriteAllText(Path.Combine(_dir, "library.json"), "");
        File.WriteAllText(Path.Combine(_dir, "library.json.bak"), "{ \"books\": [ { \"id\"");
        WriteLibrary(@"backups\2026-11-30\library.json", "Older");
        WriteLibrary(@"backups\2026-12-01\library.json", "Newer");
        File.SetLastWriteTimeUtc(Path.Combine(_dir, @"backups\2026-11-30\library.json"), new DateTime(2026, 11, 30, 9, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(Path.Combine(_dir, @"backups\2026-12-01\library.json"), new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc));

        var store = new AppStore(_dir);
        store.Load();

        Assert.Equal(["Newer"], store.Library.Books.Select(b => b.Title));
    }

    private string? ToastAtStart()
    {
        var store = new AppStore(_dir) { DebounceMs = Timeout.Infinite };
        store.Load();
        using var player = new Audlet.Audio.BassPlayer();
        var main = new Audlet.ViewModels.MainViewModel(store, new Audlet.Player.PlaybackController(player, store, Audlet.Views.UiTimer.Every),
            new Audlet.Library.CoverCache(Path.Combine(_dir, "covers"), new Audlet.Views.WpfCoverCodec()), new FakeShell());
        return main.Toast;
    }

    [Fact]
    public void TheListenerIsToldWhenTheLibraryWasRestoredFromACopy()
    {
        WriteLibrary("library.json.bak", "One");
        File.SetLastWriteTime(Path.Combine(_dir, "library.json.bak"), new DateTime(2026, 12, 2, 21, 30, 0));
        File.WriteAllBytes(Path.Combine(_dir, "library.json"), new byte[4096]);

        Assert.Equal("The library file was damaged. Audlet restored the copy from 2 December.", ToastAtStart());
    }

    [Fact]
    public void TheListenerIsToldWhenNoCopyOfADamagedFileCouldBeRead()
    {
        File.WriteAllText(Path.Combine(_dir, "stats.json"), "{ not json");

        Assert.Equal("The statistics file was damaged and no copy could be read, so Audlet started without it.", ToastAtStart());
    }

    [Fact]
    public void NothingIsSaidWhenTheFilesAreSound()
    {
        WriteLibrary("library.json", "One");

        Assert.Null(ToastAtStart());
    }

    // A newer Audlet may write a state, kind or setting this one does not know; only that field falls back.
    [Fact]
    public void AValueOrFieldFromANewerVersionKeepsTheRestOfTheFile()
    {
        File.WriteAllText(Path.Combine(_dir, "library.json"), """
            { "books": [
              { "id": "C:\\b\\one", "title": "One", "state": "Abandoned", "positionSec": 33, "rating": 5,
                "history": [ { "kind": "Teleport", "fileIndex": 0, "positionSec": 12, "atUtc": "2026-12-01T10:00:00Z" } ] },
              { "id": "C:\\b\\two", "title": "Two", "state": "Finished" } ] }
            """);
        File.WriteAllText(Path.Combine(_dir, "settings.json"), """{ "theme": "Nord", "endOfBookAction": "Shuffle", "sortMode": 3, "newOption": { "a": 1 } }""");

        var store = new AppStore(_dir);
        store.Load();

        Assert.Equal(["One", "Two"], store.Library.Books.Select(b => b.Title));
        var one = store.Library.Books[0];
        Assert.Equal((BookState.New, 33.0), (one.State, one.PositionSec));
        Assert.Equal((HistoryKind.Seek, 12.0), (one.History.Single().Kind, one.History.Single().PositionSec));
        Assert.Equal(BookState.Finished, store.Library.Books[1].State);
        Assert.Equal(("Nord", EndOfBookAction.Stop, SortMode.RecentlyPlayed), (store.Settings.Theme, store.Settings.EndOfBookAction, store.Settings.SortMode));
        Assert.False(File.Exists(Path.Combine(_dir, "library.json.bad")));
    }

    [Fact]
    public void EnumsAreStillWrittenByName()
    {
        var store = new AppStore(_dir);
        store.Load();
        store.Library.Books.Add(new Book { Id = @"C:\b\one", State = BookState.Finished });
        store.SaveNow();

        Assert.Contains("\"state\": \"Finished\"", File.ReadAllText(Path.Combine(_dir, "library.json")));
    }

    [Fact]
    public void AnEarlierDamagedFileIsKeptWhenAnotherOneIsSetAside()
    {
        File.WriteAllText(Path.Combine(_dir, "library.json.bad"), "first");
        File.WriteAllText(Path.Combine(_dir, "library.json"), "{ not json");

        new AppStore(_dir).Load();

        Assert.Equal("first", File.ReadAllText(Path.Combine(_dir, "library.json.bad")));
        Assert.Equal("{ not json", File.ReadAllText(Path.Combine(_dir, "library.json.bad2")));
    }

    [Fact]
    public void CorruptFileIsRenamedAndDefaultsUsed()
    {
        File.WriteAllText(Path.Combine(_dir, "library.json"), "{ not json");
        var store = new AppStore(_dir);
        store.Load();
        Assert.Empty(store.Library.Books);
        Assert.True(File.Exists(Path.Combine(_dir, "library.json.bad")));
    }

    [Fact]
    public async Task ACopyStillQueuedWhenTheAppSavesOnExitDoesNotOverwriteThatSave()
    {
        var store = new AppStore(_dir);
        store.Load();
        store.Settings.WindowWidth = 1000;
        // Holding the store's lock keeps the rescan's write queued, as a busy thread pool would; the lock lets the
        // same thread in again, so the exit save below still runs first.
        var gate = typeof(AppStore).GetField("_gate", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(store)!;
        Task rescanSave;
        lock (gate)
        {
            rescanSave = store.SaveCopyAsync();
            store.Settings.WindowWidth = 1400;
            store.SaveNow();
        }
        await rescanSave;

        var again = new AppStore(_dir);
        again.Load();
        Assert.Equal(1400, again.Settings.WindowWidth);
    }

    [Fact]
    public void ADelayedSaveWritesTheFilesAsTheyWereWhileTheUiThreadKeepsChangingThem() => RescanTests.OnUiThread(async () =>
    {
        var store = new AppStore(_dir) { DebounceMs = 10 };
        store.Load();
        var days = Enumerable.Range(0, 100_000).Select(i => "day " + i).ToList();
        store.Stats.Days.AddRange(days.Select(d => new DayStats { Day = d }));
        store.SaveSoon();
        // Until the delayed save has written its files, the UI thread keeps changing a list it writes out; each change
        // is undone in the same step, so between steps the list is as it was when the save was asked for.
        var stats = Path.Combine(_dir, "stats.json");
        var extra = new DayStats { Day = "extra" };
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!File.Exists(stats) && DateTime.UtcNow < deadline)
        {
            store.Stats.Days.Insert(0, extra); store.Stats.Days.RemoveAt(0);
            await Dispatcher.Yield(DispatcherPriority.Background);
        }

        var again = new AppStore(_dir);
        again.Load();
        Assert.Equal(days, again.Stats.Days.Select(d => d.Day));
    });

    [Fact]
    public async Task SaveSoonWritesAfterDebounce()
    {
        var store = new AppStore(_dir) { DebounceMs = 50 };
        store.Load();
        store.Settings.BigRewindSec = 120;
        store.SaveSoon();
        Assert.False(File.Exists(Path.Combine(_dir, "settings.json")));
        // A busy thread pool can hold the write back well past the 50 ms, so wait for the file rather than a fixed time.
        for (var i = 0; i < 100 && !File.Exists(Path.Combine(_dir, "settings.json")); i++) await Task.Delay(50);
        Assert.True(File.Exists(Path.Combine(_dir, "settings.json")));
        store.SaveNow();   // waits for a write still under way, so the folder can be deleted
    }

    // The first run has no file yet to keep a copy of.
    [Fact]
    public void TheFirstSaveWritesTheFileAndNoCopy()
    {
        var store = new AppStore(_dir);
        store.Load();
        store.Library.Books.Add(new Book { Id = @"C:\b\one", Title = "One" });
        store.SaveNow();

        Assert.Equal(["One"], Titles("library.json"));
        Assert.False(File.Exists(Path.Combine(_dir, "library.json.bak")));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    // Another program, such as a sync client or a virus scanner, can hold the copy open.
    [Fact]
    public void ASaveStillLandsWhenTheCopyCannotBeKept()
    {
        var store = new AppStore(_dir);
        store.Load();
        store.Library.Books.Add(new Book { Id = @"C:\b\one", Title = "One" });
        store.SaveNow();
        store.SaveNow();
        store.Library.Books.Add(new Book { Id = @"C:\b\two", Title = "Two" });

        using (new FileStream(Path.Combine(_dir, "library.json.bak"), FileMode.Open, FileAccess.Read, FileShare.Read))
            store.SaveNow();

        Assert.Equal(["One", "Two"], Titles("library.json"));
    }

    [Fact]
    public void ASaveThatCannotWriteTheFileFailsAloudAndTheNextSaveWritesIt()
    {
        var store = new AppStore(_dir);
        store.Load();
        store.SaveNow();
        store.Library.Books.Add(new Book { Id = @"C:\b\one", Title = "One" });

        using (new FileStream(Path.Combine(_dir, "library.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.ThrowsAny<Exception>(store.SaveNow);
        store.SaveNow();

        Assert.Equal(["One"], Titles("library.json"));
    }

    // A save stopped half way can leave the copy and the new file, but no library.json.
    [Fact]
    public void ALibraryFileASaveLeftMissingIsRestoredFromTheCopy()
    {
        WriteLibrary("library.json.bak", "One");

        var store = new AppStore(_dir);
        store.Load();

        Assert.Equal(["One"], store.Library.Books.Select(b => b.Title));
        Assert.Equal(["One"], Titles("library.json"));
    }

    [Fact]
    public void ALibraryFileASaveLeftMissingIsRestoredFromTheNewFileItWroteWhenThatIsNewer()
    {
        WriteLibrary("library.json.bak", "One");
        WriteLibrary("library.json.tmp", "One", "Two");
        File.SetLastWriteTimeUtc(Path.Combine(_dir, "library.json.bak"), new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(Path.Combine(_dir, "library.json.tmp"), new DateTime(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc));

        var store = new AppStore(_dir);
        store.Load();

        Assert.Equal(["One", "Two"], store.Library.Books.Select(b => b.Title));
    }

    [Fact]
    public void TheListenerIsToldWhenAMissingLibraryWasRestoredFromACopy()
    {
        WriteLibrary("library.json.bak", "One");
        File.SetLastWriteTime(Path.Combine(_dir, "library.json.bak"), new DateTime(2026, 12, 2, 21, 30, 0));

        Assert.Equal("The library file was missing. Audlet restored the copy from 2 December.", ToastAtStart());
    }
}
