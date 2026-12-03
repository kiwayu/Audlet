using Audlet.Audio;
using Audlet.Data;
using Audlet.Library;
using Audlet.Models;
using Audlet.Player;
using Audlet.Tests.E2E;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

// What the library keeps of a book when its folders change on disk or in Settings: its place, bookmarks and history.
public class LibraryFolderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wap-folders-" + Guid.NewGuid().ToString("N"));
    private readonly BassPlayer _player = new();
    private readonly FakeShell _shell = new();

    public void Dispose()
    {
        _player.Dispose();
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

    [Fact]
    public async Task RenamingABookThatIsItsOwnLibraryFolderKeepsItsPlace()
    {
        var folder = Path.Combine(_dir, "Dune");
        AppSession.WriteTone(Path.Combine(folder, "01.wav"), 1, 440);
        var store = Store();
        var main = Main(store);
        await main.AddDroppedAsync([folder]);   // one book folder dropped onto the window becomes a library folder
        var book = store.Library.Books.Single();
        book.State = BookState.Started; book.PositionSec = 0.5;
        _shell.Answer = "Dune Messiah";

        await new LibraryViewModel(main, Section.Library).RenameCommand.ExecuteAsync(book);

        var kept = Assert.Single(store.Library.Books);
        Assert.Equal(Path.Combine(_dir, "Dune Messiah"), kept.Id);
        Assert.False(kept.Missing);
        Assert.Equal((BookState.Started, 0.5), (kept.State, kept.PositionSec));
    }
}
