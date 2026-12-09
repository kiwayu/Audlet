using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Audlet.Models;
using Audlet.Tests.E2E;
using Audlet.Views;

namespace Audlet.Tests;

// The mini player as it is built, laid out off screen over the app's view models: what it shows and what its keys and
// buttons do. Where it shows on the screens is MiniPlayerPlaceTests.
public class MiniPlayerTests
{
    // Built and not shown, so nothing comes on screen.
    private static (MiniPlayerWindow Window, FrameworkElement Root) Open(TestApp app)
    {
        var mini = new MiniPlayerWindow { DataContext = app.Main };
        var root = (FrameworkElement)mini.Content;
        AppThread.Layout(root, 440, 104);
        return (mini, root);
    }

    private static T Find<T>(FrameworkElement root, string id) where T : FrameworkElement =>
        AppThread.Descendants(root).OfType<T>().Single(e => AutomationProperties.GetAutomationId(e) == id);

    // Shown when it and every element around it is.
    private static bool Shown(DependencyObject? e)
    {
        for (; e is not null; e = System.Windows.Media.VisualTreeHelper.GetParent(e)) if (e is UIElement { Visibility: not Visibility.Visible }) return false;
        return true;
    }

    private static Book Load(TestApp app)
    {
        var file = app.Folder("Mini.wav");
        AppSession.WriteTone(file, 60, 440);
        var book = new Book { Id = app.Folder("Mini"), Title = "Mini", Files = [new AudioFile(file, 60, "01")], Chapters = [new("One", 0, 0, 60)] };
        app.Store.Library.Books.Add(book);
        app.Main.Controller.LoadBook(book, play: false);
        app.Main.Controller.SeekBook(30);
        return book;
    }

    [Fact]
    public void CtrlMOpensTheMiniPlayerAndBringsBackTheFullWindowAndAnOlderSettingsFileHasIt() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var s = new Settings { Keys = new() { ["PlayPause"] = "Space" } };   // written before there was a mini player
        Assert.Equal("Ctrl+M", Keybindings.Gesture(s, "MiniPlayer"));
        var action = MainWindow.ActionFor(app.Store.Settings, Key.M, ModifierKeys.Control, new Button(), focusByKeyboard: true);
        Assert.Equal("MiniPlayer", action);

        Assert.True(MainWindow.Perform(app.Main, action));
        Assert.True(app.Main.MiniPlayer);
        Assert.True(MainWindow.Perform(app.Main, action));
        Assert.False(app.Main.MiniPlayer);
        return Task.CompletedTask;
    });

    [Fact]
    public void KeysPressedInTheMiniPlayerRunTheShortcutsOfTheMainWindow() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var book = Load(app);
        var c = app.Main.Controller;
        var root = Open(app).Root;
        var play = Find<Button>(root, "MiniPlay");
        void Press(Key key) => ShortcutKeysTests.Press(play, key, Keyboard.PreviewKeyDownEvent);

        Press(Key.Space);
        Assert.True(c.IsPlaying);
        Press(Key.Space);
        Assert.False(c.IsPlaying);
        Press(Key.MediaPlayPause);
        Assert.True(c.IsPlaying);
        Press(Key.MediaPlayPause);
        Assert.False(c.IsPlaying);
        var paused = book.PositionSec;   // a little past 30 for the moment it played
        Press(Key.Left);
        Assert.Equal(paused - 10, c.PositionSec, 1);
        Press(Key.Right);
        Assert.Equal(paused, c.PositionSec, 1);
        Press(Key.Up);
        Assert.Equal(1.05, c.Speed, 2);
        Press(Key.Down);
        Assert.Equal(1.0, c.Speed, 2);
        Press(Key.B);
        Assert.Single(book.Bookmarks);
        Assert.Equal("Bookmark added", Find<TextBlock>(root, "MiniToast").Text);
        return Task.CompletedTask;
    });

    [Fact]
    public void LockedItHidesTheStepsNowPlayingHidesAndKeepsPlay() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        Load(app);
        var mini = Open(app).Root;
        var now = new NowPlayingView { DataContext = new ViewModels.NowPlayingViewModel(app.Main) };
        AppThread.Layout(now, 1100, 720);
        var steps = new[] { Find<Button>(mini, "MiniBack"), Find<Button>(mini, "MiniForward"), Find<Button>(now, "SmallBack"), Find<Button>(now, "SmallForward") };
        var plays = new[] { Find<Button>(mini, "MiniPlay"), Find<Button>(now, "Play") };
        Assert.All(steps.Concat(plays), b => Assert.True(Shown(b)));

        app.Main.Controller.Locked = true;
        AppThread.Layout(mini, 440, 104);
        AppThread.Layout(now, 1100, 720);
        Assert.All(steps, b => Assert.False(Shown(b)));
        Assert.All(plays, b => Assert.True(Shown(b)));
        // Hidden rather than collapsed, so play stays where the hand expects it.
        Assert.Equal(Visibility.Hidden, steps[0].Visibility);
        return Task.CompletedTask;
    });

    [Fact]
    public void WithNoBookItSaysSoAndItsButtonsAreOff() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var root = Open(app).Root;
        Assert.Equal("No book open", Find<TextBlock>(root, "MiniTitle").Text);
        Assert.All(new[] { "MiniBack", "MiniPlay", "MiniForward" }, id => Assert.False(Find<Button>(root, id).IsEnabled));

        Load(app);
        AppThread.Layout(root, 440, 104);
        Assert.Equal("Mini", Find<TextBlock>(root, "MiniTitle").Text);
        Assert.All(new[] { "MiniBack", "MiniPlay", "MiniForward" }, id => Assert.True(Find<Button>(root, id).IsEnabled));
        return Task.CompletedTask;
    });

    [Fact]
    public void TheWakePromptTakesThePlaceOfTheControlsAndRewindsToTheDoze() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var book = Load(app);
        (book.DozeFileIndex, book.DozePositionSec) = (0, 12);
        var c = app.Main.Controller;
        var root = Open(app).Root;
        c.Play();
        c.Pause();
        AppThread.Layout(root, 440, 104);
        var rewind = Find<Button>(root, "MiniDozeRewind");
        Assert.True(Shown(rewind));
        Assert.False(Shown(Find<Button>(root, "MiniPlay")));

        rewind.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        AppThread.Layout(root, 440, 104);
        Assert.Equal(12, c.PositionSec, 1);
        Assert.False(Shown(rewind));
        Assert.True(Shown(Find<Button>(root, "MiniPlay")));
        return Task.CompletedTask;
    });

    // Alt+Tab lists a window that is not a tool window, so the keyboard can come back to the mini player once it has left;
    // the taskbar button stays the main window's. MiniPlayerE2E checks the two windows as the shell sees them.
    [Fact]
    public void TheMiniPlayerIsAWindowAltTabListsWithoutATaskbarButton() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        var mini = Open(app).Window;
        Assert.NotEqual(WindowStyle.ToolWindow, mini.WindowStyle);
        Assert.False(mini.ShowInTaskbar);
        return Task.CompletedTask;
    });
}
