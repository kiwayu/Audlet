using Audlet.Data;
using Audlet.Models;
using Audlet.Player;
using Audlet.Views;

namespace Audlet.Tests;

// The engine ends a file at its end, and also, it is thought, when it can no longer read it: a drive unplugged or a
// network drop. Only the first is the end of the book.
public class EarlyEndTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wap-earlyend-" + Guid.NewGuid().ToString("N"));
    private readonly FakePlayer _player = new() { DurationSec = 600 };
    private readonly AppStore _store;
    private readonly PlaybackController _controller;
    private readonly Book _book;

    public EarlyEndTests()
    {
        Directory.CreateDirectory(_dir);
        _store = new AppStore(Path.Combine(_dir, "data")) { DebounceMs = Timeout.Infinite };
        _store.Load();
        var files = new[] { "01.mp3", "02.mp3" }.Select(f => Path.Combine(_dir, f)).ToList();
        files.ForEach(f => File.WriteAllText(f, ""));
        _book = new Book { Id = _dir, Title = "Dune", State = BookState.Started, Files = files.Select(f => new AudioFile(f, 600, "x")).ToList() };
        _store.Library.Books.Add(_book);
        _controller = new PlaybackController(_player, _store, UiTimer.Every);
    }

    public void Dispose() => Directory.Delete(_dir, true);

    private Book Saved()
    {
        var saved = new AppStore(Path.Combine(_dir, "data"));
        saved.Load();
        return saved.Library.Books.Single();
    }

    [Fact]
    public void AFileThatStopsWellShortOfItsLengthKeepsThePlaceAndSaysSo()
    {
        _book.FileIndex = 1;
        _controller.LoadBook(_book, play: true);
        _player.PositionSec = 100;

        _player.End();

        Assert.False(_controller.IsPlaying);
        Assert.Equal("Stopped because the rest of this file could not be read. Your place is kept.", _controller.Toast);
        Assert.Equal((BookState.Started, 1, 100.0), (_book.State, _book.FileIndex, _book.PositionSec));
        var saved = Saved();
        Assert.Equal((BookState.Started, 1, 100.0), (saved.State, saved.FileIndex, saved.PositionSec));
    }

    [Fact]
    public void AnEarlyEndInTheMiddleOfABookDoesNotSkipToTheNextFile()
    {
        _controller.LoadBook(_book, play: true);
        _player.PositionSec = 100;

        _player.End();

        Assert.Equal((0, 100.0), (_controller.FileIndex, _book.PositionSec));
    }

    [Fact]
    public void AFileThatIsGoneWhenItEndsKeepsThePlace()
    {
        _book.FileIndex = 1;
        _controller.LoadBook(_book, play: true);
        _player.PositionSec = 600;
        File.Delete(_book.Files[1].Path);

        _player.End();

        Assert.Equal((BookState.Started, 1, 600.0), (_book.State, _book.FileIndex, _book.PositionSec));
    }

    [Fact]
    public void AFileThatPlaysToItsEndStillFinishesTheBook()
    {
        _book.FileIndex = 1;
        _controller.LoadBook(_book, play: true);
        _player.PositionSec = 600;

        _player.End();

        Assert.Equal((BookState.Finished, 0, 0.0), (_book.State, _book.FileIndex, _book.PositionSec));
    }

    // An engine that overstates a file's length ends it short at the same place every time it is played.
    [Fact]
    public void AFileThatEndsShortAgainWhereItDidBeforeMovesOnToTheNextFile()
    {
        _controller.LoadBook(_book, play: true);
        _player.PositionSec = 300;
        _player.End();

        _controller.Play();
        _player.PositionSec = 300.5;
        _player.End();

        Assert.Equal((1, true), (_controller.FileIndex, _controller.IsPlaying));
    }

    [Fact]
    public void AFileThatEndsShortAgainFurtherOnKeepsThePlaceAgain()
    {
        _controller.LoadBook(_book, play: true);
        _player.PositionSec = 300;
        _player.End();

        _controller.Play();
        _player.PositionSec = 400;
        _player.End();

        Assert.Equal((0, false, 400.0), (_controller.FileIndex, _controller.IsPlaying, _book.PositionSec));
    }
}
