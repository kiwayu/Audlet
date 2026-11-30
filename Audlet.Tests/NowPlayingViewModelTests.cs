using Audlet.Audio;
using Audlet.Data;
using Audlet.Library;
using Audlet.Models;
using Audlet.Player;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

// Each visit to Now Playing makes a new view model; MainWindow.ShowSection disposes the one it leaves.
public class NowPlayingViewModelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wap-nowplaying-" + Guid.NewGuid().ToString("N"));
    private readonly BassPlayer _player = new();

    public void Dispose()
    {
        _player.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void ANowPlayingThatWasLeftNoLongerFollowsThePlayer()
    {
        var store = new AppStore(_dir) { DebounceMs = Timeout.Infinite };
        store.Load();
        var one = new Book { Id = Path.Combine(_dir, "One"), Title = "One", Chapters = [new Chapter("A", 0, 0, 1)] };
        var two = new Book { Id = Path.Combine(_dir, "Two"), Title = "Two", Chapters = [new Chapter("B", 0, 0, 1)] };
        store.Library.Books.AddRange([one, two]);
        var main = new MainViewModel(store, new PlaybackController(_player, store, UiTimer.Every), new CoverCache(Path.Combine(_dir, "covers"), new WpfCoverCodec()), new WpfShell());
        main.Controller.LoadBook(one, play: false);
        var left = new NowPlayingViewModel(main);
        var changes = new List<string>();
        left.Chapters.CollectionChanged += (_, e) => changes.Add("chapters " + e.Action);
        left.PropertyChanged += (_, e) => changes.Add(e.PropertyName!);

        ((object)left as IDisposable)?.Dispose();   // what ShowSection does to the view model of the section it leaves
        main.Controller.LoadBook(two, play: false);

        Assert.Empty(changes);
    }
}
