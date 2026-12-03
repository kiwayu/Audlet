using System.Windows.Automation;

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
}
