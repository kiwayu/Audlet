using Audlet.Data;
using Audlet.Models;
using Audlet.Player;
using Audlet.Views;

namespace Audlet.Tests;

// Loudness levelling learns a book's level across its files and starts afresh for another book.
public class LoudnessLevellingTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wap-level-" + Guid.NewGuid().ToString("N"));
    private readonly FakePlayer _player = new() { DurationSec = 600 };
    private readonly AppStore _store;
    private readonly PlaybackController _controller;

    public LoudnessLevellingTests()
    {
        Directory.CreateDirectory(_dir);
        _store = new AppStore(Path.Combine(_dir, "data")) { DebounceMs = Timeout.Infinite };
        _store.Load();
        _controller = new PlaybackController(_player, _store, UiTimer.Every);
    }

    public void Dispose() => Directory.Delete(_dir, true);

    private Book Book(string title)
    {
        var folder = Path.Combine(_dir, title);
        Directory.CreateDirectory(folder);
        var files = new[] { "01.mp3", "02.mp3" }.Select(f => Path.Combine(folder, f)).ToList();
        files.ForEach(f => File.WriteAllText(f, ""));
        var book = new Book { Id = folder, Title = title, Files = files.Select(f => new AudioFile(f, 600, "x")).ToList() };
        _store.Library.Books.Add(book);
        return book;
    }

    [Fact]
    public void ABookKeepsItsLevelAcrossItsFilesAndAnotherBookStartsAfresh()
    {
        var dune = Book("Dune");
        var emma = Book("Emma");
        _controller.LoadBook(dune, play: true);
        Assert.Equal(1, _player.LevellingResets);

        _controller.NextChapter();   // the next file
        _controller.SeekFile(0, 30);
        _controller.LoadBook(dune, play: true);   // opened again from its card
        Assert.Equal((1, 0), (_player.LevellingResets, _controller.FileIndex));

        _controller.LoadBook(emma, play: true);
        Assert.Equal(2, _player.LevellingResets);
    }

    [Fact]
    public void TheSwitchInSettingsReachesThePlayer()
    {
        _store.Settings.LevelLoudness = true;
        _controller.LoadBook(Book("Dune"), play: true);
        Assert.True(_player.LevelLoudness);

        _store.Settings.LevelLoudness = false;
        _controller.ApplySoundSettings();   // what Settings calls on every change
        Assert.False(_player.LevelLoudness);
    }
}
