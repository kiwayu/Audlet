using Audlet.Data;
using Audlet.Models;

namespace Audlet.Tests;

// What an error nothing else caught leaves behind: the details in errors.log and the library saved as it stood.
public class UnhandledErrorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wap-error-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => Directory.Delete(_dir, true);

    private AppStore StoreWithAnUnsavedBook()
    {
        var store = new AppStore(_dir) { DebounceMs = Timeout.Infinite };
        store.Load();
        store.Library.Books.Add(new Book { Id = @"C:\b\one", Title = "One", PositionSec = 33 });
        return store;
    }

    [Fact]
    public void AnErrorSavesTheLibraryAndWritesTheDetails()
    {
        var store = StoreWithAnUnsavedBook();

        var message = ErrorLog.WriteAndSave(_dir, "ui", new InvalidOperationException("boom"), store.SaveNow, []);

        var saved = new AppStore(_dir);
        saved.Load();
        Assert.Equal(33, saved.Library.Books.Single().PositionSec);
        Assert.Contains("boom", File.ReadAllText(ErrorLog.FilePath(_dir)));
        Assert.Equal("Something went wrong, and Audlet has saved your library. The details are in " + ErrorLog.FilePath(_dir) + ".", message);
    }

    [Fact]
    public void ASaveThatFailsAfterAnErrorIsWrittenDownToo()
    {
        var store = StoreWithAnUnsavedBook();
        Directory.CreateDirectory(Path.Combine(_dir, "library.json.tmp"));   // the save cannot write its file

        var message = ErrorLog.WriteAndSave(_dir, "ui", new InvalidOperationException("boom"), store.SaveNow, []);

        var log = File.ReadAllText(ErrorLog.FilePath(_dir));
        Assert.Contains("boom", log);
        Assert.Contains("[save]", log);
        Assert.Equal("Something went wrong, and Audlet could not save your library. The details are in " + ErrorLog.FilePath(_dir) + ".", message);
    }

    // Before the library is loaded there is nothing to save, and a save then would write an empty library over the real one.
    [Fact]
    public void AnErrorBeforeTheLibraryIsLoadedOnlyWritesTheDetails()
    {
        ErrorLog.WriteAndSave(_dir, "ui", new InvalidOperationException("boom"), save: null, []);

        Assert.Contains("boom", File.ReadAllText(ErrorLog.FilePath(_dir)));
        Assert.False(File.Exists(Path.Combine(_dir, "library.json")));
    }

    // A timer that throws on every tick would otherwise save twenty times a second and fill the log until its trimming
    // dropped the first error, which says the most.
    [Fact]
    public void AnErrorThatRepeatsSavesOnceAndIsWrittenOnceAndAnotherErrorIsStillWritten()
    {
        var store = StoreWithAnUnsavedBook();
        var saves = 0;
        HashSet<string> seen = [];

        for (var i = 0; i < 20; i++) ErrorLog.WriteAndSave(_dir, "ui", new InvalidOperationException("tick"), () => { saves++; store.SaveNow(); }, seen);
        ErrorLog.WriteAndSave(_dir, "task", new ArgumentException("other"), () => saves++, seen);

        var log = File.ReadAllText(ErrorLog.FilePath(_dir));
        Assert.Equal(1, saves);
        Assert.Single(log.Split("InvalidOperationException: tick").Skip(1));
        Assert.Contains("ArgumentException: other", log);
    }
}
