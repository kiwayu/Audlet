using System.Windows.Automation;

namespace Audlet.Tests.E2E;

// The mini player takes the window's place, the window waiting minimised on the taskbar, and gives it back as it was:
// from its own button, from the taskbar, and on being closed while closing does not go to the tray.
[Trait("Category", "E2E")]
public class MiniPlayerE2E
{
    private static AutomationElement? Mini(AppSession app) => AutomationElement.RootElement.FindFirst(TreeScope.Children, new AndCondition(
        new PropertyCondition(AutomationElement.ProcessIdProperty, app.Process.Id), new PropertyCondition(AutomationElement.NameProperty, "Audlet mini player")));

    private static WindowPattern Window(AutomationElement window) => (WindowPattern)window.GetCurrentPattern(WindowPattern.Pattern);

    private static AutomationElement Open(AppSession app)
    {
        app.Invoke("MiniPlayerButton");
        AutomationElement? mini = null;
        AppSession.WaitUntil(() => (mini = Mini(app)) is not null && Window(app.Root).Current.WindowVisualState == WindowVisualState.Minimized, "the mini player up and the window minimised");
        Assert.True(Window(mini!).Current.IsTopmost);
        return mini!;
    }

    private static void AssertBack(AppSession app) =>
        AppSession.WaitUntil(() => Mini(app) is null && Window(app.Root).Current.WindowVisualState == WindowVisualState.Normal, "the window back and the mini player gone");

    [Fact]
    public void TheMiniPlayerTakesTheWindowsPlaceAndGivesItBack()
    {
        using var app = PlayerTests.OpenDune();
        app.WaitFor("Play");
        var mini = Open(app);
        Assert.Equal("Dune", mini.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "MiniTitle")).Current.Name);
        ((InvokePattern)mini.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "MiniFull")).GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        AssertBack(app);

        Open(app);
        Window(app.Root).SetWindowVisualState(WindowVisualState.Normal);   // as a click on the taskbar button does
        AssertBack(app);

        Window(Open(app)).Close();
        AssertBack(app);
    }
}
