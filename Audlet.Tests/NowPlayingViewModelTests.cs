using Audlet.Audio;
using Audlet.Data;
using Audlet.Library;
using Audlet.Models;
using Audlet.Player;
using Audlet.Tests.E2E;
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

    // A sleep timer shows its time on the Sleep buttons as soon as it starts, playing or not, with the hours of a long one.
    [Fact]
    public void TheSleepButtonsShowANewTimerAtOnceWithItsHours()
    {
        var store = new AppStore(Path.Combine(_dir, "data")) { DebounceMs = Timeout.Infinite };
        store.Load();
        var main = new MainViewModel(store, new PlaybackController(_player, store, UiTimer.Every), new CoverCache(Path.Combine(_dir, "covers"), new WpfCoverCodec()), new WpfShell());
        using var vm = new NowPlayingViewModel(main);
        string Bar() => (string)new Audlet.Converters.SleepGlyph().Convert(main.Controller.SleepRemaining, typeof(string), null!, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(("Sleep", ""), (vm.SleepLabel, Bar()));
        main.Controller.StartSleep(30);
        Assert.Equal(("30:00", " 30:00"), (vm.SleepLabel, Bar()));
        main.Controller.StartSleep(90);
        Assert.Equal(("1:30:00", " 1:30:00"), (vm.SleepLabel, Bar()));
        main.Controller.StartSleepUntilChapterEnd();
        Assert.Equal(("chapter", ""), (vm.SleepLabel, Bar()));
        main.Controller.StopSleep();
        Assert.Equal(("Sleep", ""), (vm.SleepLabel, Bar()));
    }

    // The sleep pop-up reads what the timer will do, and follows it.
    [Fact]
    public void TheSleepPopupReadsWhatTheTimerWillDo()
    {
        var store = new AppStore(Path.Combine(_dir, "data")) { DebounceMs = Timeout.Infinite };
        store.Load();
        var main = new MainViewModel(store, new PlaybackController(_player, store, UiTimer.Every), new CoverCache(Path.Combine(_dir, "covers"), new WpfCoverCodec()), new WpfShell());
        using var vm = new NowPlayingViewModel(main);
        var raised = new List<string>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName!);

        Assert.Equal("Sleep timer off", vm.SleepStatus);
        main.Controller.StartSleep(90);
        Assert.Equal("Pauses in 1:30:00", vm.SleepStatus);
        Assert.Contains(nameof(vm.SleepStatus), raised);
        main.Controller.StartSleepUntilChapterEnd();
        Assert.Equal("Pauses at end of chapter", vm.SleepStatus);
        main.Controller.StopSleep();
        Assert.Equal("Sleep timer off", vm.SleepStatus);
    }

    // The finish time is when the rest of the book plays out, in file mode too, as when a file ends is of no use to a listener.
    [Fact]
    public void TheFinishTimeIsWhenTheRestOfTheBookEndsInEitherPositionMode()
    {
        var store = new AppStore(Path.Combine(_dir, "data")) { DebounceMs = Timeout.Infinite };
        store.Load();
        var files = new[] { "01.wav", "02.wav" }.Select(f => Path.Combine(_dir, "Two parts", f)).ToList();
        files.ForEach(f => AppSession.WriteTone(f, 120, 440));
        var book = new Book
        {
            Id = Path.Combine(_dir, "Two parts"), Title = "Two parts",
            Files = files.Select(f => new AudioFile(f, 120, Path.GetFileName(f))).ToList(),
            Chapters = [new Chapter("01", 0, 0, 120), new Chapter("02", 1, 0, 120)],
        };
        store.Library.Books.Add(book);
        var main = new MainViewModel(store, new PlaybackController(_player, store, UiTimer.Every), new CoverCache(Path.Combine(_dir, "covers"), new WpfCoverCodec()), new WpfShell());
        using var vm = new NowPlayingViewModel(main);
        Assert.Equal("", vm.FinishText);   // no book loaded
        main.Controller.LoadBook(book, play: false);
        var raised = new List<string>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName!);
        string After(Action change) { raised.Clear(); change(); Assert.Contains(nameof(vm.FinishText), raised); return vm.FinishText; }

        Assert.StartsWith("4 min left, finishes ", vm.FinishText);                                       // the book at 1x, in file mode
        Assert.StartsWith("3 min left, finishes ", After(() => main.Controller.SetSpeed(1.5)));          // 160 s
        Assert.StartsWith("2 min left, finishes ", After(() => main.Controller.SeekBook(60, record: false)));   // 120 s; the file's rest is 40 s
        vm.TogglePositionModeCommand.Execute(null);
        Assert.StartsWith("2 min left, finishes ", vm.FinishText);                                       // the same in book mode
    }
}
