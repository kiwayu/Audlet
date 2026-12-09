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

    // Once the keyboard has left the mini player, Alt+Tab brings it back: it is listed in the window's place, so the app is
    // listed once, and the window keeps its taskbar button. Back from the mini player, Alt+Tab lists the window again.
    [Fact]
    public void AltTabListsTheMiniPlayerInPlaceOfTheWindowWhichKeepsItsTaskbarButton()
    {
        using var app = PlayerTests.OpenDune();
        app.WaitFor("Play");
        var main = (IntPtr)app.Root.Current.NativeWindowHandle;
        var mini = (IntPtr)Open(app).Current.NativeWindowHandle;

        Assert.Equal((false, true), (InAltTab(main), OnTaskbar(main)));
        Assert.Equal((true, false), (InAltTab(mini), OnTaskbar(mini)));

        ((InvokePattern)Mini(app)!.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "MiniFull")).GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        AssertBack(app);
        Assert.Equal((true, true), (InAltTab(main), OnTaskbar(main)));
    }

    // The shell's rules. Alt+Tab: a visible window, not cloaked, not a tool window unless it is an app window, that is the
    // last active popup of its root owner. Taskbar: a visible app window, or an unowned one that is not a tool window.
    private static bool InAltTab(IntPtr h)
    {
        var ex = GetWindowLong(h, -20);
        if (!IsWindowVisible(h) || DwmGetWindowAttribute(h, 14, out var cloaked, 4) == 0 && cloaked != 0 || (ex & 0x80) != 0 && (ex & 0x40000) == 0) return false;
        var walk = GetAncestor(h, 3);
        for (IntPtr next; (next = GetLastActivePopup(walk)) != walk && !IsWindowVisible(next);) walk = next;
        return walk == h || GetLastActivePopup(walk) == h;
    }

    private static bool OnTaskbar(IntPtr h)
    {
        var ex = GetWindowLong(h, -20);
        return IsWindowVisible(h) && ((ex & 0x40000) != 0 || GetWindow(h, 4) == IntPtr.Zero && (ex & 0x80) == 0);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int index);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr h, uint command);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetLastActivePopup(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int attribute, out int value, int size);
}
