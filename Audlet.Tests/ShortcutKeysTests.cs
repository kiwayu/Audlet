using System.Windows.Controls;
using System.Windows.Input;
using System.Xml.Linq;
using Audlet.Models;
using Audlet.ViewModels;
using Audlet.Views;

namespace Audlet.Tests;

// Which key presses the window turns into player shortcuts, by what has keyboard focus and how focus got there.
public class ShortcutKeysTests
{
    private static string? Shortcut(Settings s, Key key, ModifierKeys mods, Func<object?> focused, bool byKeyboard = true)
    {
        string? action = null;
        RescanTests.OnUiThread(() => { action = MainWindow.ShortcutFor(s, key, mods, focused(), byKeyboard); return Task.CompletedTask; });
        return action;
    }

    private static object? Make(Type? control) => control is null ? null : Activator.CreateInstance(control);

    [Theory]
    // Nothing that acts on the key has focus, so the shortcut runs.
    [InlineData(null, Key.Space, "PlayPause")]
    [InlineData(typeof(Button), Key.Space, "PlayPause")]
    [InlineData(typeof(Button), Key.Left, "Rewind")]
    [InlineData(typeof(Button), Key.B, "Bookmark")]
    // A list or a drop-down, open or closed, moves with Up and Down; every other key stays a shortcut.
    [InlineData(typeof(ListBoxItem), Key.Up, null)]
    [InlineData(typeof(ListBoxItem), Key.Down, null)]
    [InlineData(typeof(ListBoxItem), Key.Space, "PlayPause")]
    [InlineData(typeof(ListBoxItem), Key.Left, "Rewind")]
    [InlineData(typeof(ListBoxItem), Key.B, "Bookmark")]
    [InlineData(typeof(ListBox), Key.Down, null)]
    [InlineData(typeof(ComboBox), Key.Up, null)]
    [InlineData(typeof(ComboBox), Key.Down, null)]
    [InlineData(typeof(ComboBox), Key.Left, "Rewind")]
    [InlineData(typeof(ComboBox), Key.B, "Bookmark")]
    [InlineData(typeof(ComboBoxItem), Key.Down, null)]
    // A check box or a tab toggles with Space.
    [InlineData(typeof(CheckBox), Key.Space, null)]
    [InlineData(typeof(CheckBox), Key.Left, "Rewind")]
    [InlineData(typeof(CheckBox), Key.Up, "SpeedUp")]
    [InlineData(typeof(CheckBox), Key.B, "Bookmark")]
    [InlineData(typeof(RadioButton), Key.Space, null)]
    [InlineData(typeof(RadioButton), Key.Right, "Forward")]
    // A slider moves along its own axis and a splitter between columns; Space and the other axis stay shortcuts.
    [InlineData(typeof(Slider), Key.Left, null)]
    [InlineData(typeof(Slider), Key.Right, null)]
    [InlineData(typeof(Slider), Key.Up, "SpeedUp")]
    [InlineData(typeof(Slider), Key.Space, "PlayPause")]
    [InlineData(typeof(GridSplitter), Key.Left, null)]
    [InlineData(typeof(GridSplitter), Key.Right, null)]
    [InlineData(typeof(GridSplitter), Key.Down, "SpeedDown")]
    [InlineData(typeof(GridSplitter), Key.Space, "PlayPause")]
    // A scroll pane with nothing to scroll leaves Up and Down to the shortcuts; one with something to scroll, see the Statistics test below.
    [InlineData(typeof(ScrollViewer), Key.Up, "SpeedUp")]
    [InlineData(typeof(ScrollViewer), Key.Left, "Rewind")]
    [InlineData(typeof(ScrollViewer), Key.Space, "PlayPause")]
    public void AControlTheKeyboardReachedKeepsTheKeysItActsOn(Type? focused, Key key, string? action) =>
        Assert.Equal(action, Shortcut(new Settings(), key, ModifierKeys.None, () => Make(focused)));

    [Fact]
    public void AVerticalSliderKeepsUpAndDownOnly()
    {
        Assert.Null(Shortcut(new Settings(), Key.Up, ModifierKeys.None, () => new Slider { Orientation = Orientation.Vertical }));
        Assert.Null(Shortcut(new Settings(), Key.Down, ModifierKeys.None, () => new Slider { Orientation = Orientation.Vertical }));
        Assert.Equal("Rewind", Shortcut(new Settings(), Key.Left, ModifierKeys.None, () => new Slider { Orientation = Orientation.Vertical }));
    }

    // A click leaves focus where a mouse user never looks, so the keys must still reach the player.
    [Theory]
    [InlineData(typeof(ListBoxItem), Key.Down, "SpeedDown")]
    [InlineData(typeof(ComboBox), Key.Left, "Rewind")]
    [InlineData(typeof(ComboBox), Key.Down, "SpeedDown")]
    [InlineData(typeof(ComboBoxItem), Key.Up, "SpeedUp")]
    [InlineData(typeof(CheckBox), Key.Space, "PlayPause")]
    [InlineData(typeof(RadioButton), Key.Space, "PlayPause")]
    [InlineData(typeof(Slider), Key.Left, "Rewind")]
    [InlineData(typeof(GridSplitter), Key.Right, "Forward")]
    [InlineData(typeof(ScrollViewer), Key.Down, "SpeedDown")]
    public void AControlReachedByAClickKeepsNoKeys(Type focused, Key key, string action) =>
        Assert.Equal(action, Shortcut(new Settings(), key, ModifierKeys.None, () => Make(focused), byKeyboard: false));

    // A shortcut with a modifier runs whatever has focus.
    [Theory]
    [InlineData(typeof(ListBoxItem), Key.Down, ModifierKeys.Shift, null)]
    [InlineData(typeof(Slider), Key.Left, ModifierKeys.Control, "PrevChapter")]
    [InlineData(typeof(GridSplitter), Key.Right, ModifierKeys.Shift, "BigForward")]
    [InlineData(typeof(CheckBox), Key.L, ModifierKeys.Control, "Lock")]
    public void AModifierKeepsTheShortcut(Type focused, Key key, ModifierKeys mods, string? action) =>
        Assert.Equal(action, Shortcut(new Settings(), key, mods, () => Make(focused)));

    // The seek bar's arrows already seek, by the rewind step; the slider's own step would be a tenth of a second.
    [Fact]
    public void TheSeekBarsArrowsStayRewindForwardAndSpeed()
    {
        Assert.Equal("Rewind", Shortcut(new Settings(), Key.Left, ModifierKeys.None, () => new Slider { Name = "Seek" }));
        Assert.Equal("SpeedUp", Shortcut(new Settings(), Key.Up, ModifierKeys.None, () => new Slider { Name = "Seek" }));
        XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation", x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var seek = XDocument.Load(Path.Combine(ScreenReaderNameTests.AppFolder(), "Views", "NowPlayingView.xaml")).Descendants(wpf + "Slider").Where(e => (string?)e.Attribute(x + "Name") == "Seek");
        Assert.Single(seek);
    }

    private static object Card() => new Border { DataContext = new Book { Id = "card" } };

    // A library card the keyboard reached opens on Enter or Space and moves to its neighbours with the arrows.
    [Theory]
    [InlineData(Key.Space)]
    [InlineData(Key.Left)]
    [InlineData(Key.Right)]
    [InlineData(Key.Up)]
    [InlineData(Key.Down)]
    public void ALibraryCardTheKeyboardReachedKeepsSpaceAndTheArrows(Key key) =>
        Assert.Null(Shortcut(new Settings(), key, ModifierKeys.None, Card));

    [Fact]
    public void ALibraryCardKeepsEnterEvenWhenEnterIsAShortcut()
    {
        var s = new Settings();
        s.Keys["Bookmark"] = KeyGestures.Format(Key.Enter, ModifierKeys.None);   // Enter as Settings records it

        Assert.Null(Shortcut(s, Key.Enter, ModifierKeys.None, Card));
        Assert.Equal("Bookmark", Shortcut(s, Key.Enter, ModifierKeys.None, () => new Button()));
    }

    [Fact]
    public void ALibraryCardLeavesOtherKeysModifiersAndClicksToTheShortcuts()
    {
        Assert.Equal("Bookmark", Shortcut(new Settings(), Key.B, ModifierKeys.None, Card));
        Assert.Equal("BigForward", Shortcut(new Settings(), Key.Right, ModifierKeys.Shift, Card));
        Assert.Equal("PlayPause", Shortcut(new Settings(), Key.Space, ModifierKeys.None, Card, byKeyboard: false));
    }

    private static object Row(object data) => new Border { DataContext = data };
    private static readonly ChapterRow ChapterData = new(new Chapter("One", 0, 0, 10), 0, "0:10", false, false);
    private static readonly HistoryEntry HistoryData = new(HistoryKind.Seek, 0, 4, DateTime.UnixEpoch);
    private static readonly Bookmark BookmarkData = new(0, 4, "Note", DateTime.UnixEpoch);

    // A Chapters or History row the keyboard reached walks its list with Up and Down.
    [Theory]
    [InlineData(Key.Up, null)]
    [InlineData(Key.Down, null)]
    [InlineData(Key.Space, "PlayPause")]
    [InlineData(Key.Left, "Rewind")]
    [InlineData(Key.B, "Bookmark")]
    public void AChapterOrHistoryRowKeepsUpAndDown(Key key, string? action)
    {
        Assert.Equal(action, Shortcut(new Settings(), key, ModifierKeys.None, () => Row(ChapterData)));
        Assert.Equal(action, Shortcut(new Settings(), key, ModifierKeys.None, () => Row(HistoryData)));
    }

    // A bookmark row shares Tab with its delete button, so Up and Down stay speed keys there.
    [Theory]
    [InlineData(Key.Up, "SpeedUp")]
    [InlineData(Key.Down, "SpeedDown")]
    [InlineData(Key.Space, "PlayPause")]
    public void ABookmarkRowLeavesTheArrowsToTheShortcuts(Key key, string action) =>
        Assert.Equal(action, Shortcut(new Settings(), key, ModifierKeys.None, () => Row(BookmarkData)));

    // Enter jumps to the row, also when a shortcut uses Enter; after a click it is the shortcut again.
    [Fact]
    public void EveryRowKeepsEnterEvenWhenEnterIsAShortcut()
    {
        var s = new Settings();
        s.Keys["Bookmark"] = KeyGestures.Format(Key.Enter, ModifierKeys.None);

        foreach (var data in new object[] { ChapterData, HistoryData, BookmarkData, new BookmarkRow(new Book { Id = "b" }, BookmarkData) })
            Assert.Null(Shortcut(s, Key.Enter, ModifierKeys.None, () => Row(data)));
        Assert.Equal("Bookmark", Shortcut(s, Key.Enter, ModifierKeys.None, () => Row(ChapterData), byKeyboard: false));
    }

    // A Statistics panel with more than it shows is a Tab stop that Up and Down scroll; one that shows all it has is
    // neither, so Up and Down stay speed keys.
    [Fact]
    public void OnlyAStatisticsPanelWithSomethingToScrollIsATabStopThatKeepsUpAndDown() => AppThread.Run(() =>
    {
        using var app = new TestApp();
        app.Store.Stats.Months.AddRange(Enumerable.Range(0, 40).Select(i => new MonthStats { Month = $"{2023 + i / 12}-{i % 12 + 1:00}", ListenedSec = 3600 }));
        var view = new StatisticsView { DataContext = new StatisticsViewModel(app.Main) };
        AppThread.Layout(view, 1100, 700);

        var panels = AppThread.Descendants(view).OfType<ScrollViewer>().ToList();
        Assert.Equal(2, panels.Count);
        var (months, books) = (panels[0], panels[1]);   // the months run past the bottom; no book has been listened to
        Assert.True(months.Focusable);
        Assert.True(KeyboardNavigation.GetIsTabStop(months));
        Assert.Null(MainWindow.ShortcutFor(new Settings(), Key.Down, ModifierKeys.None, months, true));
        Assert.False(books.Focusable);
        Assert.Equal("SpeedDown", MainWindow.ShortcutFor(new Settings(), Key.Down, ModifierKeys.None, books, true));
        Assert.Equal("SpeedUp", MainWindow.ShortcutFor(new Settings(), Key.Up, ModifierKeys.None, books, true));
        return Task.CompletedTask;
    });

    [Fact]
    public void AReboundShortcutStillRunsOverAFocusedControl()
    {
        var s = new Settings();
        s.Keys["PlayPause"] = "P";
        s.Keys["SpeedDown"] = "J";

        Assert.Equal("PlayPause", Shortcut(s, Key.P, ModifierKeys.None, () => new CheckBox()));
        Assert.Equal("SpeedDown", Shortcut(s, Key.J, ModifierKeys.None, () => new ListBoxItem()));
        Assert.Null(Shortcut(s, Key.Space, ModifierKeys.None, () => new Button()));
    }
}
