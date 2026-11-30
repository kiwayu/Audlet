using System.Reflection;
using System.Windows;
using Windows.Media;
using Audlet.Audio;
using Audlet.Data;
using Audlet.Models;
using Audlet.Player;
using Audlet.Views;

namespace Audlet.Tests;

// The media overlay Windows shows for the media keys and on the lock screen, as MediaControls fills it in.
public class MediaControlsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wap-media-" + Guid.NewGuid().ToString("N"));
    private readonly BassPlayer _player = new();

    public void Dispose()
    {
        _player.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 100 && !done(); i++) await Task.Delay(50);
    }

    [Fact]
    public void ABookWithNoCoverShowsNoCoverInTheMediaOverlay() => RescanTests.OnUiThread(async () =>
    {
        _ = new Application();   // MediaControls updates on the application's dispatcher, as in the app
        var store = new AppStore(Path.Combine(_dir, "data")) { DebounceMs = Timeout.Infinite };
        store.Load();
        var cover = Path.Combine(_dir, "cover.png");
        File.WriteAllBytes(cover, [0x89, 0x50, 0x4E, 0x47]);
        var dune = new Book { Id = Path.Combine(_dir, "Dune"), Title = "Dune", CoverPath = cover };
        var piranesi = new Book { Id = Path.Combine(_dir, "Piranesi"), Title = "Piranesi" };
        var controller = new PlaybackController(_player, store, UiTimer.Every);
        var media = new MediaControls(controller);
        var overlay = ((SystemMediaTransportControls)typeof(MediaControls).GetField("_smtc", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(media)!).DisplayUpdater;

        controller.LoadBook(dune, play: false);
        await Until(() => overlay.Thumbnail is not null);
        Assert.NotNull(overlay.Thumbnail);

        controller.LoadBook(piranesi, play: false);
        await Until(() => overlay.MusicProperties.Title == "Piranesi");
        Assert.Null(overlay.Thumbnail);

        controller.LoadBook(dune, play: false);
        await Until(() => overlay.Thumbnail is not null);
        Assert.NotNull(overlay.Thumbnail);
    });
}
