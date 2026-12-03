using System.Windows.Automation;
using System.Windows.Input;

namespace Audlet.Tests.E2E;

[Trait("Category", "E2E")]
public class LibraryTests
{
    // A screen reader meets each card as an item of one list, named by its book and state, and can open it from there.
    [Fact]
    public void EachCardIsAListItemNamedByItsBookThatOpensIt()
    {
        using var app = new AppSession();
        app.WriteSettings(new { rootFolders = new[] { app.LibraryDir } });
        app.Launch();
        var card = app.WaitForName("Dune, New");

        Assert.Equal(ControlType.ListItem, card.Current.ControlType);
        Assert.Equal(ControlType.List, TreeWalker.ControlViewWalker.GetParent(card).Current.ControlType);
        ((InvokePattern)card.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        Assert.Equal("Dune", app.WaitForText("BookTitle", t => t == "Dune"));
        app.WaitForText("Play", t => t == "Pause");
        app.Invoke("Play");
    }

    [Fact]
    public void FirstRunAsksForAFolder()
    {
        using var app = new AppSession();
        app.Launch();
        Assert.NotNull(app.WaitForName("Browse..."));
    }

    [Fact]
    public void ScansRootFolderIntoThreeBooks()
    {
        using var app = new AppSession();
        app.WriteSettings(new { rootFolders = new[] { app.LibraryDir } });
        app.Launch();
        app.WaitForName("Dune");
        app.WaitForName("Project Hail Mary");
        app.WaitForName("Piranesi");
        Assert.Equal(3, app.CountByAutomationId("CardTitle"));
    }

    [Fact]
    public void SidebarNavigatesBetweenSections()
    {
        using var app = new AppSession();
        app.WriteSettings(new { rootFolders = new[] { app.LibraryDir } });
        app.Launch();
        app.WaitForName("Dune");
        app.SelectNav("New");
        Assert.Equal("New", app.WaitForText("Heading", t => t == "New"));
        app.SelectNav("Finished");
        Assert.Equal("Finished", app.WaitForText("Heading", t => t == "Finished"));
        Assert.Equal(0, app.CountByAutomationId("CardTitle"));
        app.SelectNav("All books");
        Assert.Equal("Library", app.WaitForText("Heading", t => t == "Library"));
    }

    // These press real keys and click, so they need this app in the foreground of an unlocked desktop that nobody is
    // using; they run only when asked for, with --filter Category=E2E-Keys.
    [Trait("Category", "E2E-Keys")]
    public class Keys
    {
        // Sixty books after the three on disk, so the cards run several screens down. Their files are not there, so they
        // show as missing, which changes nothing here. The three on disk come first, by title, once the scan has found them.
        private static AppSession OpenLongLibrary()
        {
            var app = new AppSession();
            try
            {
                var books = Enumerable.Range(1, 60).Select(i => new
                {
                    id = Path.Combine(app.LibraryDir, $"Zeta {i:00}"), title = $"Zeta {i:00}", author = "", breadcrumb = "",
                    files = new[] { new { path = Path.Combine(app.LibraryDir, $"Zeta {i:00}", "01.wav"), durationSec = 10.0, title = "01" } },
                    chapters = new[] { new { title = "01", fileIndex = 0, startSec = 0.0, endSec = 10.0 } },
                    state = "New", addedUtc = "2026-09-20T00:00:00Z",
                });
                File.WriteAllText(Path.Combine(app.DataDir, "library.json"), System.Text.Json.JsonSerializer.Serialize(new { books }));
                app.WriteSettings(new { rootFolders = new[] { app.LibraryDir } });
                app.Launch();
                app.WaitForName("Piranesi, New");   // the scan has finished
                return app;
            }
            catch { app.Dispose(); throw; }
        }

        // The page of cards and how far down it is scrolled.
        private static (AutomationElement Element, ScrollPattern Scroll) Page(AppSession app) =>
            app.Root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ClassNameProperty, "ScrollViewer")).Cast<AutomationElement>()
                .Select(e => (Element: e, Scroll: (ScrollPattern)e.GetCurrentPattern(ScrollPattern.Pattern))).First(p => p.Scroll.Current.VerticallyScrollable);

        // A card the keyboard focused keeps focus while the page scrolls it far out of sight, so the arrows walk on from it.
        [Fact]
        public void TheFocusedCardKeepsFocusWhileThePageScrollsAwayFromIt()
        {
            using var app = OpenLongLibrary();
            var page = Page(app);
            app.Activate();
            app.TabTo("Dune, New");

            for (var i = 0; i < 4; i++)
            {
                var at = page.Scroll.Current.VerticalScrollPercent;
                app.Press(Key.PageDown);
                AppSession.WaitUntil(() => page.Scroll.Current.VerticalScrollPercent is var now && (now > at || now >= 100), "Page Down scrolling the page");
            }
            Assert.Equal("Dune, New", app.Focused().Current.Name);

            var next = app.Move(Key.Right);
            Assert.Equal(ControlType.ListItem, next.Current.ControlType);
        }

        // Tab into the cards lands on one in sight, and the page stays where it was; back into them, on the card last focused.
        [Fact]
        public void TabIntoTheCardsLandsInSightAndBackOnTheLastOne()
        {
            using var app = OpenLongLibrary();
            var page = Page(app);
            page.Scroll.SetScrollPercent(ScrollPattern.NoScroll, 50);
            app.Activate();
            app.TabTo("Rescan");

            var card = app.Move(Key.Tab);
            Assert.Equal(ControlType.ListItem, card.Current.ControlType);
            AppSession.Holds(() => Math.Abs(page.Scroll.Current.VerticalScrollPercent - 50) <= 0.5, "the page scrolled half way down");
            Assert.InRange(card.Current.BoundingRectangle.Top, page.Element.Current.BoundingRectangle.Top, page.Element.Current.BoundingRectangle.Bottom);

            var last = app.Move(Key.Right).Current.Name;
            app.Move(Key.Tab, ModifierKeys.Shift);
            Assert.Equal(last, app.Move(Key.Tab).Current.Name);
        }

        // A book opened from the keyboard puts focus on Play, and the Enter that opened it, still held, presses nothing
        // more, so the book plays on; one opened with a click leaves focus where the click left it.
        [Fact]
        public void ABookOpenedFromTheKeyboardPutsFocusOnPlay()
        {
            using var app = new AppSession();
            app.WriteSettings(new { rootFolders = new[] { app.LibraryDir } });
            app.Launch();
            app.WaitForName("Project Hail Mary, New");
            app.Activate();
            app.TabTo("Dune, New");

            app.Hold(Key.Enter, () =>
            {
                Assert.Equal("Dune", app.WaitForText("BookTitle", t => t == "Dune"));
                app.WaitForFocus("Play");
                app.WaitForText("Play", t => t == "Pause");   // playing
            });
            AppSession.Holds(() => app.Text("Play") == "Pause", "Dune playing on through the repeats of a held Enter");
            app.Invoke("Play");   // pause

            app.Press(Key.Escape);
            app.WaitForText("Heading", t => t == "Library");
            app.Click(app.WaitForName("Piranesi, New"));
            Assert.Equal("Piranesi", app.WaitForText("BookTitle", t => t == "Piranesi"));
            Assert.NotEqual("Play", app.Focused().Current.AutomationId);
            app.Invoke("Play");
        }

        // A command from a card's menu rebuilds the cards; keyboard focus comes back to the same book's card.
        [Fact]
        public void KeyboardFocusComesBackToTheCardWhoseMenuMarkedIt()
        {
            using var app = new AppSession();
            app.WriteSettings(new { rootFolders = new[] { app.LibraryDir } });
            app.Launch();
            app.WaitForName("Project Hail Mary, New");
            app.Activate();
            app.TabTo("Dune, New");
            Assert.Equal("Piranesi, New", app.Move(Key.Right).Current.Name);

            app.Move(Key.F10, ModifierKeys.Shift);   // the card's menu
            for (var i = 0; i < 12 && app.Focused().Current.Name != "Mark as Finished"; i++) app.Move(Key.Down);
            Assert.Equal("Mark as Finished", app.Focused().Current.Name);
            app.Press(Key.Enter);

            app.WaitForFocus("Piranesi, Finished");
        }
    }
}
