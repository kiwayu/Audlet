using Audlet.Audio;
using Audlet.Data;
using Audlet.Library;
using Audlet.Models;
using Audlet.Player;
using Audlet.Views;
using Audlet.ViewModels;

namespace Audlet.Tests;

// Escape answers what sits on top first, and leaves Now Playing only when nothing else is open.
public class EscapeKeyTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wap-escape-" + Guid.NewGuid().ToString("N"));
    private readonly BassPlayer _player = new();
    private readonly MainViewModel _main;
    private int _closed;

    public EscapeKeyTests()
    {
        // Debounced saves never fire, so nothing is written after the folder is deleted.
        var store = new AppStore(_dir) { DebounceMs = Timeout.Infinite };
        store.Load();
        _main = new MainViewModel(store, new PlaybackController(_player, store, UiTimer.Every), new CoverCache(Path.Combine(_dir, "covers"), new WpfCoverCodec()), new WpfShell());
    }

    public void Dispose()
    {
        _player.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private bool Escape(bool popupOpen, bool typing = false) => MainWindow.Escape(_main, typing, () => { if (popupOpen) _closed++; return popupOpen; });

    [Fact]
    public void EscapeOnTheDozePromptMeansKeepGoing()
    {
        _main.Section = Section.NowPlaying;
        _main.Controller.DozePromptVisible = true;

        Assert.True(Escape(popupOpen: true));

        Assert.False(_main.Controller.DozePromptVisible);
        Assert.Equal(0, _closed);
        Assert.Equal(Section.NowPlaying, _main.Section);
    }

    [Fact]
    public void EscapeOnTheDozePromptOutsideNowPlayingMeansKeepGoing()
    {
        _main.Controller.DozePromptVisible = true;

        Assert.True(Escape(popupOpen: false));

        Assert.False(_main.Controller.DozePromptVisible);
        Assert.Equal(Section.Library, _main.Section);
    }

    [Fact]
    public void EscapeClosesAnOpenPopupAndStaysOnNowPlaying()
    {
        _main.Section = Section.NowPlaying;

        Assert.True(Escape(popupOpen: true));

        Assert.Equal(1, _closed);
        Assert.Equal(Section.NowPlaying, _main.Section);
    }

    // The skip boxes under EQ and the Characters boxes sit in pop-ups and use no Escape of their own.
    [Fact]
    public void EscapeInATextBoxClosesThePopupItSitsIn()
    {
        _main.Section = Section.NowPlaying;

        Assert.True(Escape(popupOpen: true, typing: true));

        Assert.Equal(1, _closed);
        Assert.Equal(Section.NowPlaying, _main.Section);
    }

    // Leaving would drop a bookmark note being typed.
    [Fact]
    public void EscapeInATextBoxNeverLeavesNowPlaying()
    {
        _main.Section = Section.NowPlaying;

        Assert.False(Escape(popupOpen: false, typing: true));

        Assert.Equal(Section.NowPlaying, _main.Section);
    }

    [Fact]
    public void EscapeLeavesNowPlayingWhenNothingIsOpen()
    {
        _main.Section = Section.NowPlaying;

        Assert.True(Escape(popupOpen: false));

        Assert.Equal(Section.Library, _main.Section);
        Assert.False(Escape(popupOpen: false));
    }
}
