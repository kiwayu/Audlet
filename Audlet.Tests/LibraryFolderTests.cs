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

    // Two books under one library folder, and one under another; the first library folder is the one removed.
    private async Task<(AppStore Store, MainViewModel Main, string Folder, string Other)> TwoFolders()
    {
        var folder = Path.Combine(_dir, "Books");
        var other = Path.Combine(_dir, "More");
        AppSession.WriteTone(Path.Combine(folder, "Dune", "01.wav"), 1, 440);
        AppSession.WriteTone(Path.Combine(folder, "Piranesi", "01.wav"), 1, 500);
        AppSession.WriteTone(Path.Combine(other, "Emma", "01.wav"), 1, 600);
        var store = Store();
        store.Settings.RootFolders.AddRange([folder, other]);
        var main = Main(store);
        await main.RescanAsync();
        return (store, main, folder, other);
    }

    [Fact]
    public async Task RemovingAFolderWhoseBooksHaveSavedPlacesAsksFirstAndCancelKeepsEverything()
    {
        var (store, main, folder, _) = await TwoFolders();
        store.Library.Books.Single(b => b.Title == "Dune").PositionSec = 0.5;
        store.Library.Books.Single(b => b.Title == "Piranesi").Bookmarks.Add(new Bookmark(0, 0.2, "", DateTime.UtcNow));
        _shell.Confirms = false;

        await new SettingsViewModel(main).RemoveRootCommand.ExecuteAsync(folder);

        Assert.Equal(["Remove this folder? 2 books under it have saved places or bookmarks. They will be removed from the library. The files stay on disk."], _shell.Confirmed);
        Assert.True(_shell.CancelByDefault);
        Assert.Contains(folder, store.Settings.RootFolders);
        Assert.Equal(["Dune", "Emma", "Piranesi"], store.Library.Books.Select(b => b.Title).Order());
        Assert.Equal(0.5, store.Library.Books.Single(b => b.Title == "Dune").PositionSec);
    }

    [Fact]
    public async Task RemovingAFolderAfterSayingOkDropsItsBooksAndLeavesTheFiles()
    {
        var (store, main, folder, other) = await TwoFolders();
        store.Library.Books.Single(b => b.Title == "Dune").PositionSec = 0.5;
        _shell.Confirms = true;

        await new SettingsViewModel(main).RemoveRootCommand.ExecuteAsync(folder);

        Assert.Equal(["Remove this folder? 1 book under it has a saved place or bookmarks. It will be removed from the library. The files stay on disk."], _shell.Confirmed);
        Assert.Equal([other], store.Settings.RootFolders);
        Assert.Equal(["Emma"], store.Library.Books.Select(b => b.Title));
        Assert.True(File.Exists(Path.Combine(folder, "Dune", "01.wav")));
    }

    [Fact]
    public async Task ABookFolderMovedOutsideAudletKeepsItsPlaceAndItsPlaceInTheQueue()
    {
        var (store, main, folder, _) = await TwoFolders();
        var dune = store.Library.Books.Single(b => b.Title == "Dune");
        dune.PositionSec = 0.5;
        store.Settings.Queue.Add(dune.Id);
        store.Settings.LastBookId = dune.Id;
        var moved = Path.Combine(folder, "Frank Herbert", "Dune");
        Directory.CreateDirectory(Path.GetDirectoryName(moved)!);
        Directory.Move(dune.Id, moved);

        await main.RescanAsync();

        var kept = store.Library.Books.Single(b => b.Title == "Dune");
        Assert.Equal((moved, 0.5, false), (kept.Id, kept.PositionSec, kept.Missing));
        Assert.Equal([moved], store.Settings.Queue);
        Assert.Equal(moved, store.Settings.LastBookId);
        Assert.Equal(3, store.Library.Books.Count);
    }

    [Theory]
    [InlineData("rename")]
    [InlineData("move")]
    public async Task RenamingOrMovingABookInAudletKeepsItsPlaceInTheQueue(string how)
    {
        var (store, main, folder, _) = await TwoFolders();
        var dune = store.Library.Books.Single(b => b.Title == "Dune");
        store.Settings.Queue.AddRange([dune.Id, store.Library.Books.Single(b => b.Title == "Piranesi").Id]);
        var library = new LibraryViewModel(main, Section.Library);

        if (how == "rename") { _shell.Answer = "Dune Messiah"; await library.RenameCommand.ExecuteAsync(dune); }
        else { _shell.Answer = Path.Combine(folder, "Frank Herbert"); await library.MoveToFolderCommand.ExecuteAsync(dune); }

        Assert.Equal([dune.Title, "Piranesi"], new LibraryViewModel(main, Section.Queue).Books.Select(b => b.Title));
        Assert.False(dune.Missing);
    }

    // A book kept as missing for its saved place, here one whose folder lies outside every library folder, leaves only when asked.
    [Fact]
    public void RemovingAMissingBookFromTheLibraryAsksFirstAndTakesItOutOfTheQueueButLeavesItsFiles()
    {
        var store = Store();
        var folder = Path.Combine(_dir, "Elsewhere", "Emma");
        AppSession.WriteTone(Path.Combine(folder, "01.wav"), 1, 600);
        var emma = new Book { Id = folder, Title = "Emma", Missing = true, PositionSec = 0.5, Files = [new AudioFile(Path.Combine(folder, "01.wav"), 1, "01")] };
        store.Library.Books.Add(emma);
        store.Settings.Queue.Add(folder);
        var library = new LibraryViewModel(Main(store), Section.Library);

        _shell.Confirms = false;
        library.RemoveFromLibraryCommand.Execute(emma);
        Assert.Equal(["Emma"], library.Books.Select(b => b.Title));

        _shell.Confirms = true;
        library.RemoveFromLibraryCommand.Execute(emma);

        Assert.Equal(["Remove this book from the library? Its saved place and bookmarks will be removed. The files stay on disk."], _shell.Confirmed.Distinct());
        Assert.True(_shell.CancelByDefault);
        Assert.Empty(library.Books);
        Assert.Empty(store.Library.Books);
        Assert.Empty(store.Settings.Queue);
        Assert.True(File.Exists(Path.Combine(folder, "01.wav")));
    }

    [Fact]
    public void SettingACoverFromAFileThatIsNotAnImageSaysSoAndKeepsTheCover()
    {
        var store = Store();
        var book = new Book { Id = Path.Combine(_dir, "Dune"), Title = "Dune" };
        store.Library.Books.Add(book);
        var main = Main(store);
        Directory.CreateDirectory(_dir);
        _shell.Answer = Path.Combine(_dir, "notes.jpg");
        File.WriteAllText(_shell.Answer, "not an image");

        new LibraryViewModel(main, Section.Library).SetCoverCommand.Execute(book);

        Assert.Equal("Could not use that image as a cover", main.Toast);
        Assert.Null(book.CoverPath);
    }

    private async Task<(AppStore Store, MainViewModel Main, string File)> DroppedFile()
    {
        var file = Path.Combine(_dir, "Loose", "Emma.wav");
        AppSession.WriteTone(file, 1, 600);
        var store = Store();
        var main = Main(store);
        await main.AddDroppedAsync([file]);
        return (store, main, file);
    }

    private const string RemoveFileText = "Remove this file? Its book has a saved place or bookmarks. It will be removed from the library. The file stays on disk.";

    [Fact]
    public async Task RemovingADroppedAudioFileWhoseBookHasASavedPlaceAsksFirstAndCancelKeepsIt()
    {
        var (store, main, file) = await DroppedFile();
        store.Library.Books.Single().PositionSec = 0.5;
        _shell.Confirms = false;

        await new SettingsViewModel(main).RemoveLooseCommand.ExecuteAsync(file);

        Assert.Equal([RemoveFileText], _shell.Confirmed);
        Assert.True(_shell.CancelByDefault);
        Assert.Equal([file], store.Settings.LooseFiles);
        Assert.Equal(0.5, store.Library.Books.Single().PositionSec);
    }

    [Fact]
    public async Task RemovingADroppedAudioFileAfterSayingOkDropsItsBookAndLeavesTheFile()
    {
        var (store, main, file) = await DroppedFile();
        store.Library.Books.Single().PositionSec = 0.5;
        _shell.Confirms = true;

        await new SettingsViewModel(main).RemoveLooseCommand.ExecuteAsync(file);

        Assert.Equal([RemoveFileText], _shell.Confirmed);
        Assert.Empty(store.Library.Books);
        Assert.Empty(store.Settings.LooseFiles);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task RemovingADroppedAudioFileWhoseBookHasNoSavedStateAsksNothing()
    {
        var (store, main, file) = await DroppedFile();

        await new SettingsViewModel(main).RemoveLooseCommand.ExecuteAsync(file);

        Assert.Empty(_shell.Confirmed);
        Assert.Empty(store.Library.Books);
    }

    [Fact]
    public async Task RemovingAFolderWhoseBooksHaveNoSavedStateAsksNothing()
    {
        var (store, main, folder, other) = await TwoFolders();
        store.Library.Books.Single(b => b.Title == "Emma").PositionSec = 0.5;   // under the folder that stays

        await new SettingsViewModel(main).RemoveRootCommand.ExecuteAsync(folder);

        Assert.Empty(_shell.Confirmed);
        Assert.Equal([other], store.Settings.RootFolders);
        Assert.Equal(["Emma"], store.Library.Books.Select(b => b.Title));
    }
}
