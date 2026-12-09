using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Audlet.Views;

namespace Audlet.Tests.E2E;

// A start at sign-in waits in the tray, or minimised on the taskbar when closing quits, with the window never shown. A
// window that was maximised when Audlet last quit comes back maximised from there: from its taskbar button, from the tray
// or a second launch, and quitting before it was ever opened keeps it maximised. It shows real windows, so it runs with
// the E2E tests.
[Trait("Category", "E2E")]
public class QuietStartE2E
{
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr w, IntPtr l);
    private const int SysCommand = 0x0112, Restore = 0xF120;

    // The window, started as at sign-in, in a library whose settings say it was maximised; on the app thread.
    private static (TestApp App, MainWindow Window, IntPtr Handle) StartQuietly(bool toTray = false)
    {
        (TestApp, MainWindow, IntPtr) started = default;
        AppThread.Run(() =>
        {
            var app = new TestApp();
            var s = app.Store.Settings;
            (s.WindowMaximized, s.CloseToTray, s.GlobalHotkeys, s.WindowLeft, s.WindowTop) = (true, false, false, 100, 100);
            var window = new MainWindow { DataContext = app.Main };
            window.ShowQuietly(toTray);
            started = (app, window, new WindowInteropHelper(window).Handle);
            return Task.CompletedTask;
        });
        return started;
    }

    private static T OnAppThread<T>(Func<T> read) { T value = default!; AppThread.Run(() => { value = read(); return Task.CompletedTask; }); return value; }

    private static void Quit(TestApp app, MainWindow window) => AppThread.Run(() => { window.ForceClose(); app.Dispose(); return Task.CompletedTask; });

    [Fact]
    public void FromItsTaskbarButton()
    {
        var (app, window, handle) = StartQuietly();
        Assert.Equal(WindowState.Minimized, OnAppThread(() => window.WindowState));
        SendMessage(handle, SysCommand, Restore, IntPtr.Zero);   // what a click on the taskbar button sends
        Assert.Equal(WindowState.Maximized, OnAppThread(() => window.WindowState));
        Quit(app, window);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FromTheTrayOrASecondLaunch(bool toTray)
    {
        var (app, window, _) = StartQuietly(toTray);
        Assert.Equal(WindowState.Maximized, OnAppThread(() => { window.Restore(); return window.WindowState; }));
        Quit(app, window);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void QuittingBeforeItWasOpenedKeepsItMaximised(bool toTray)
    {
        var (app, window, _) = StartQuietly(toTray);
        var settings = app.Store.Settings;
        Quit(app, window);
        Assert.True(settings.WindowMaximized);
    }
}
