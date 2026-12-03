using System.Diagnostics;
using System.Text.Json;
using System.Windows.Automation;
using System.Windows.Input;

namespace Audlet.Tests.E2E;

[Trait("Category", "E2E")]
public class DesktopFeatureE2E
{
    // A two-book series of short tone files, prescanned into library.json so the app can restore book one at startup.
    // An app that fails to start is closed, so no test leaves one running.
    private static AppSession OpenSeries(double positionSec, string endOfBook = "Stop", object? extra = null)
    {
        var app = new AppSession();
        try
        {
            var seriesDir = Path.Combine(app.LibraryDir, "Series");
            var one = Path.Combine(seriesDir, "Dune 01"); var two = Path.Combine(seriesDir, "Dune 02");
            AppSession.WriteTone(Path.Combine(one, "01.wav"), 12, 300);
            AppSession.WriteTone(Path.Combine(two, "01.wav"), 12, 400);
            object Book(string id, string title, double index) => new
            {
                id, title, author = "", breadcrumb = "Series", series = "Dune", seriesIndex = index,
                files = new[] { new { path = Path.Combine(id, "01.wav"), durationSec = 12.0, title = "01" } },
                chapters = new[] { new { title = "01", fileIndex = 0, startSec = 0.0, endSec = 12.0 } },
                state = "New", addedUtc = "2026-09-20T00:00:00Z",
                positionSec = id == one ? positionSec : 0.0,
                dozeFileIndex = extra is null ? (int?)null : 0,
                dozePositionSec = extra is null ? (double?)null : 3.0,
            };
            File.WriteAllText(Path.Combine(app.DataDir, "library.json"), JsonSerializer.Serialize(new { books = new[] { Book(one, "Dune 01", 1), Book(two, "Dune 02", 2) } }));
            app.WriteSettings(new { rootFolders = new[] { app.LibraryDir }, lastBookId = one, endOfBookAction = endOfBook, closeToTray = true });
            app.Launch();
            return app;
        }
        catch { app.Dispose(); throw; }
    }

    [Fact]
    public void SpeedPillCyclesThroughPresets()
    {
        using var app = OpenSeries(0);
        app.WaitFor("Play");
        app.SelectNav("All books");
        app.WaitFor("BarSpeed");
        // The automation name is the visible label, which ContentStringFormat alone would leave as the raw value.
        Assert.Equal("1.00x", app.Text("BarSpeed"));
        app.Invoke("BarSpeed");
        Assert.Equal("1.25x", app.WaitForText("BarSpeed", t => t == "1.25x"));
        app.Invoke("BarSpeed");
        Assert.Equal("1.50x", app.WaitForText("BarSpeed", t => t == "1.50x"));
    }

    [Fact]
    public void ClosingTheWindowKeepsTheAppRunningInTheTray()
    {
        using var app = OpenSeries(0);
        app.WaitFor("Play");
        var process = app.Process;
        ((WindowPattern)app.Root.GetCurrentPattern(WindowPattern.Pattern)).Close();
        Thread.Sleep(2000);
        process.Refresh();
        Assert.False(process.HasExited);
        Assert.Equal(IntPtr.Zero, process.MainWindowHandle);   // hidden, not just minimised
    }

    [Fact]
    public void WakePromptOffersRewindAfterSleepFade()
    {
        using var app = OpenSeries(9, extra: new { });
        app.WaitFor("Play");
        app.Invoke("Play");
        app.WaitFor("DozeRewind", 5000);
        app.Invoke("DozeRewind");
        var pos = app.WaitForText("Position", t => t.StartsWith("0:0"), 5000);
        Assert.StartsWith("0:0", pos);
        app.Invoke("Play");
    }

    [Fact]
    public void SeriesLabelsAppearOnCards()
    {
        using var app = OpenSeries(0);
        app.WaitFor("Play");
        app.SelectNav("All books");
        Assert.NotNull(app.WaitForName("Dune 1 of 2"));
        Assert.NotNull(app.WaitForName("Dune 2 of 2"));
    }

    [Fact]
    public void NextBookInSeriesStartsWhenOneEnds()
    {
        using var app = OpenSeries(10.5, endOfBook: "NextBookPlay");
        app.WaitFor("Play");
        Assert.Equal("Dune 01", app.Text("BookTitle"));
        app.Invoke("Play");
        var title = app.WaitForText("BookTitle", t => t == "Dune 02", 15000);
        Assert.Equal("Dune 02", title);
        app.Invoke("Play");
    }

    // These press real keys and click, so they need this app in the foreground of an unlocked desktop that nobody is
    // using; they run only when asked for, with --filter Category=E2E-Keys.
    [Trait("Category", "E2E-Keys")]
    public class Keys
    {
        // The wake prompt holds focus on Rewind while it shows, also once the window is back from the tray, and gives focus
        // back to where it was when it goes.
        [SkippableFact]
        public void TheWakePromptHoldsFocusOnRewindThroughTheTrayAndGivesItBack()
        {
            using var app = OpenSeries(9, extra: new { });
            app.WaitFor("Play");
            app.Activate();
            app.TabTo("QuickBookmark");
            app.Press(Key.Space);   // the play shortcut, which brings up the prompt
            app.WaitFor("DozeRewind", 5000);
            app.WaitForFocus("DozeRewind");

            ((WindowPattern)app.Root.GetCurrentPattern(WindowPattern.Pattern)).Close();   // to the tray
            Thread.Sleep(1000);
            app.ShowFromTray("Dune 01");
            app.Activate();
            app.WaitForFocus("DozeRewind");

            app.Press(Key.Escape);   // keep going
            app.WaitForFocus("QuickBookmark");
            app.Invoke("Play");
        }
    }
}
