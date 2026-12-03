using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Audlet.Audio;
using Audlet.Data;
using Audlet.Library;
using Audlet.Models;
using Audlet.Player;
using Audlet.Tests.E2E;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

// The seek bar's own keys, pressed while it has focus, move playback and not just the thumb.
public class SeekKeysTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wap-seekkeys-" + Guid.NewGuid().ToString("N"));
    private readonly BassPlayer _player = new();

    public void Dispose()
    {
        _player.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Theory]
    [InlineData(Key.PageUp, 31)]
    [InlineData(Key.PageDown, 29)]
    [InlineData(Key.Home, 0)]
    [InlineData(Key.End, 100)]
    public void AKeyThatMovesTheSeekBarSeeksWhereItMovedTo(Key key, double to) => RescanTests.OnUiThread(() =>
    {
        var seek = new Slider { Maximum = 100, Value = 30 };
        var seeks = new List<double>();
        NowPlayingView.SeekOnKeys(seek, (v, _) => seeks.Add(v));

        seek.RaiseEvent(Press(key));

        Assert.Equal(to, seek.Value);
        Assert.Equal([to], seeks);
        return Task.CompletedTask;
    });

    [Fact]
    public void AKeyTheSeekBarIgnoresDoesNotSeek() => RescanTests.OnUiThread(() =>
    {
        var seek = new Slider { Maximum = 100, Value = 30 };
        var seeks = new List<double>();
        NowPlayingView.SeekOnKeys(seek, (v, _) => seeks.Add(v));

        seek.RaiseEvent(Press(Key.Space));

        Assert.Empty(seeks);
        return Task.CompletedTask;
    });

    // A held key repeats about 30 times a second; one History entry per repeat would push out the whole list in seconds.
    [Fact]
    public void AHeldKeyMovesPlaybackOnEveryRepeatAndMarksHistoryOnce() => RescanTests.OnUiThread(() =>
    {
        var store = new AppStore(Path.Combine(_dir, "data")) { DebounceMs = Timeout.Infinite };
        store.Load();
        var path = Path.Combine(_dir, "library", "One", "01.wav");
        AppSession.WriteTone(path, 20, 440);
        var book = new Book { Id = Path.GetDirectoryName(path)!, Title = "One", State = BookState.Started, Files = [new AudioFile(path, 20, "01")] };
        store.Library.Books.Add(book);
        var main = new MainViewModel(store, new PlaybackController(_player, store, UiTimer.Every), new CoverCache(Path.Combine(_dir, "covers"), new WpfCoverCodec()), new WpfShell());
        main.Controller.LoadBook(book, play: false);
        var nowPlaying = new NowPlayingViewModel(main);
        var seek = new Slider { Maximum = 20, Value = 0 };
        NowPlayingView.SeekOnKeys(seek, nowPlaying.SeekTo);
        var before = book.History.Count;

        seek.RaiseEvent(Press(Key.PageUp));
        for (var i = 0; i < 5; i++) seek.RaiseEvent(Press(Key.PageUp, repeat: true));

        Assert.Equal(6, main.Controller.PositionSec, 1);
        Assert.Equal(before + 1, book.History.Count);
        Assert.Equal(0, book.History[0].PositionSec, 1);   // where the hold began

        seek.RaiseEvent(Press(Key.PageUp));   // a new press is a new hold
        Assert.Equal(before + 2, book.History.Count);
        return Task.CompletedTask;
    });

    // A key press as the keyboard raises it on the focused control, from a source with no window behind it.
    internal static KeyEventArgs Press(Key key, bool repeat = false)
    {
        var press = new KeyEventArgs(Keyboard.PrimaryDevice, new NoWindow(), 0, key) { RoutedEvent = Keyboard.KeyDownEvent };
        typeof(KeyEventArgs).GetMethod("SetRepeat", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(press, [repeat]);
        return press;
    }

    private sealed class NoWindow : PresentationSource
    {
        public override Visual? RootVisual { get; set; }
        public override bool IsDisposed => false;
        protected override CompositionTarget? GetCompositionTargetCore() => null;
    }
}
