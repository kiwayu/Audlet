using System.Text.Json;
using System.Windows.Automation;
using System.Windows.Input;

namespace Audlet.Tests.E2E;

[Trait("Category", "E2E")]
public class PlayerTests
{
    // An app that fails to start is closed, so no test leaves one running.
    internal static AppSession OpenDune(object[]? bookmarks = null, int fileIndex = 0)
    {
        var app = new AppSession();
        try
        {
            app.WriteSettings(new { rootFolders = new[] { app.LibraryDir }, lastBookId = app.DuneId, closeToTray = false });
            // A pre-scanned library lets the app restore the book at startup.
            var files = new[] { Path.Combine(app.DuneId, "CD1", "01.wav"), Path.Combine(app.DuneId, "CD2", "01.wav") };
            var book = new
            {
                id = app.DuneId, title = "Dune", author = "", breadcrumb = "Frank Herbert",
                files = files.Select(f => new { path = f, durationSec = 15.0, title = "01" }),
                chapters = files.Select((f, i) => new { title = "01", fileIndex = i, startSec = 0.0, endSec = 15.0 }),
                state = "New", addedUtc = "2026-09-20T00:00:00Z", bookmarks = bookmarks ?? [], fileIndex,
            };
            File.WriteAllText(Path.Combine(app.DataDir, "library.json"), JsonSerializer.Serialize(new { books = new[] { book } }));
            app.Launch();
            return app;
        }
        catch { app.Dispose(); throw; }
    }

    [Fact]
    public void RestoredBookOpensOnNowPlaying()
    {
        using var app = OpenDune();
        Assert.Equal("Dune", app.Text("BookTitle"));
        Assert.Equal("Chapter 1 of 2", app.WaitForText("ChapterLabel", t => t.StartsWith("Chapter")));
        Assert.Equal("0:00", app.Text("Position"));
    }

    [Fact]
    public void PlayAdvancesAndForwardJumps()
    {
        using var app = OpenDune();
        app.WaitFor("Play");
        app.Invoke("Play");
        app.WaitForText("Position", t => t != "0:00", 8000);
        app.Invoke("SmallForward");
        var after = app.WaitForText("Position", t => t.StartsWith("0:1"), 8000);
        Assert.StartsWith("0:1", after);
        app.Invoke("Play");
    }

    [Fact]
    public void ChapterButtonsSkipBetweenChapters()
    {
        using var app = OpenDune();
        app.WaitFor("Play");
        app.Invoke("NextChapter");
        Assert.Equal("Chapter 2 of 2", app.WaitForText("ChapterLabel", t => t.StartsWith("Chapter 2"), 8000));
        app.Invoke("PrevChapter");
        Assert.Equal("Chapter 1 of 2", app.WaitForText("ChapterLabel", t => t.StartsWith("Chapter 1"), 8000));
    }

    [Fact]
    public void SleepButtonStartsCountdown()
    {
        using var app = OpenDune();
        app.WaitFor("Play");
        app.SelectNav("All books");
        app.WaitFor("BarSleep");
        app.Invoke("BarSleep");
        app.Invoke("BarPlay");
        var label = app.WaitForText("BarSleep", t => t.Contains("29:"), 8000);
        Assert.Contains("29:", label);
        app.Invoke("BarSleep");
        Assert.DoesNotContain(":", app.WaitForText("BarSleep", t => !t.Contains(":"), 5000));
        app.Invoke("BarPlay");
    }

    [Fact]
    public void QuickBookmarkShowsToastAndPersists()
    {
        using var app = OpenDune();
        app.WaitFor("QuickBookmark");
        app.Invoke("QuickBookmark");
        Assert.Equal("Bookmark added", app.WaitForText("Toast", t => t.Length > 0, 5000));
        app.CloseAndWait();
        var dune = app.ReadBook(app.DuneId);
        Assert.Equal(1, dune.GetProperty("bookmarks").GetArrayLength());
    }

    [Fact]
    public void PositionSurvivesClose()
    {
        using var app = OpenDune();
        app.WaitFor("Play");
        app.Invoke("Play");
        app.WaitForText("Position", t => t != "0:00" && t != "0:01", 10000);
        app.CloseAndWait();
        var dune = app.ReadBook(app.DuneId);
        Assert.True(dune.GetProperty("positionSec").GetDouble() > 1.0, "position was not saved");
        Assert.Equal("Started", dune.GetProperty("state").GetString());
    }

    // These press real keys and click, so they need this app in the foreground of an unlocked desktop that nobody is
    // using; they run only when asked for, with --filter Category=E2E-Keys.
    [Trait("Category", "E2E-Keys")]
    public class Keys
    {
        // The Bookmarks tab is one list: one Tab stop, Up and Down between rows, Delete removes the row's bookmark, and the
        // ✕ buttons are for the mouse. After Delete, focus goes to the next row, else the one before, else the tab. A held
        // Delete removes one bookmark, not one per repeat.
        [Fact]
        public void TheBookmarksListIsOneTabStopThatDeleteEmptiesRowByRow()
        {
            using var app = OpenDune([
                new { fileIndex = 0, positionSec = 4.0, note = "Gom", createdUtc = "2026-11-01T10:00:00Z" },
                new { fileIndex = 1, positionSec = 9.0, note = "Worm", createdUtc = "2026-11-02T10:00:00Z" }]);
            app.WaitFor("Play");
            app.Activate();
            app.TabTo("Bookmarks");
            app.Press(Key.Space);
            app.TabTo("Gom 0:04");

            Assert.Equal("Worm 0:09", app.Move(Key.Down).Current.Name);
            Assert.Equal("Panel width", app.Move(Key.Tab).Current.Name);
            Assert.Equal("Worm 0:09", app.Move(Key.Tab, ModifierKeys.Shift).Current.Name);

            app.Hold(Key.Delete, () => app.WaitForFocus("Gom 0:04"));
            AppSession.Holds(() => app.Focused().Current.Name == "Gom 0:04", "Gom kept through the repeats of a held Delete");
            app.Press(Key.Delete);
            Assert.Equal(ControlType.RadioButton, app.WaitForFocus("Bookmarks").Current.ControlType);

            app.CloseAndWait();
            Assert.Equal(0, app.ReadBook(app.DuneId).GetProperty("bookmarks").GetArrayLength());
        }

        // Tab into Chapters lands on the chapter that plays, here the second of two.
        [Fact]
        public void TabIntoChaptersLandsOnTheCurrentChapter()
        {
            using var app = OpenDune(fileIndex: 1);
            Assert.Equal("Chapter 2 of 2", app.WaitForText("ChapterLabel", t => t.StartsWith("Chapter")));
            app.Activate();
            app.TabTo("History");   // the three tabs come first, then the list they show

            var row = app.Move(Key.Tab);
            var rows = TreeWalker.ControlViewWalker.GetParent(row).FindAll(TreeScope.Children, Condition.TrueCondition);
            Assert.Equal(ControlType.ListItem, row.Current.ControlType);
            Assert.Equal(rows[1].Current.BoundingRectangle, row.Current.BoundingRectangle);
        }

        // A pop-up opened from the keyboard drops from the button that opened it, below or above it, not at the pointer.
        [Fact]
        public void APopupOpenedFromTheKeyboardHangsFromItsButton()
        {
            using var app = OpenDune();
            app.WaitFor("Play");
            app.Activate();
            var pill = app.TabTo("Speed 1.00x");
            var button = pill.Current.BoundingRectangle;

            app.Press(Key.Enter);
            var popup = app.WaitForPopup("Speed");

            Assert.True(Math.Abs(popup.Top - button.Bottom) <= 3 || Math.Abs(popup.Bottom - button.Top) <= 3, $"pop-up {popup} against its button {button}");
            Assert.True(popup.Left < button.Right && popup.Right > button.Left, $"pop-up {popup} against its button {button}");
            // Focus goes into the pop-up, on its first control, and back to the button when Escape closes it.
            Assert.Equal(ControlType.Slider, app.WaitForFocus("Speed").Current.ControlType);
            app.Press(Key.Escape);
            app.WaitForFocus("Speed 1.00x");
        }
    }
}
