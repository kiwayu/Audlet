using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Audlet.ViewModels;

namespace Audlet.Views;

// The book's cover, title and progress with rewind, play and forward, in a small window over every other, shown in place
// of the main window. It has no taskbar button, as the minimised main window keeps that with its thumbnail buttons and
// jump list. It is the app's Alt+Tab entry, so the keyboard can come back to it: the main window waits cloaked meanwhile,
// which takes it out of Alt+Tab, where the app would otherwise be listed twice, and leaves its taskbar button.
public partial class MiniPlayerWindow : Window
{
    private MainViewModel Vm => (MainViewModel)DataContext;
    private IntPtr Handle => new WindowInteropHelper(this).Handle;

    public MiniPlayerWindow()
    {
        InitializeComponent();
        SourceInitialized += (o, a) => { Place(); CloakMainWindow(true); };
        Closed += (o, a) => CloakMainWindow(false);   // before the main window comes back, which happens once this has closed
        Loaded += (o, a) => PlayButton.Focus();
        Closing += (o, a) => { GetWindowRect(Handle, out var r); (Vm.Store.Settings.MiniPlayerLeft, Vm.Store.Settings.MiniPlayerTop) = (r.Left, r.Top); };
        PreviewMouseDown += (o, a) => Vm.Controller.ResetSleep();
        PreviewKeyDown += OnKeyDown;
    }

    // The shortcuts of the main window. Escape answers the wake prompt with Keep going, as there.
    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        Vm.Controller.ResetSleep();
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape) { if (Vm.Controller.DozePromptVisible) { Vm.Controller.ClearDoze(); e.Handled = true; } return; }
        if (MainWindow.Perform(Vm, MainWindow.ActionFor(Vm.Store.Settings, key, Keyboard.Modifiers, Keyboard.FocusedElement, focusByKeyboard: false))) e.Handled = true;
    }

    // Placed in device pixels, as a place in DIPs lands elsewhere on a screen of another scale; see MiniPlayerPlace. Moved
    // twice, as arriving on a screen of another scale resizes the window around a place Windows picks.
    private void Place()
    {
        var s = Vm.Store.Settings;
        var saved = s.MiniPlayerLeft is { } x && s.MiniPlayerTop is { } y ? new System.Drawing.Point(x, y) : (System.Drawing.Point?)null;
        var home = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(Application.Current.MainWindow).Handle).WorkingArea;
        var screens = System.Windows.Forms.Screen.AllScreens.Select(screen => new Display(screen.WorkingArea, ScaleOf(screen.Bounds))).ToList();
        var at = MiniPlayerPlace.Fit(saved, new(home.X + home.Width / 2, home.Y + home.Height / 2), new((int)Width, (int)Height), screens);
        for (var i = 0; i < 2; i++) SetWindowPos(Handle, IntPtr.Zero, at.X, at.Y, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
    }

    private static void CloakMainWindow(bool on)
    {
        var cloak = on ? 1 : 0;
        if (Application.Current?.MainWindow is { } main) DwmSetWindowAttribute(new WindowInteropHelper(main).Handle, DwmwaCloak, ref cloak, sizeof(int));
    }

    private static double ScaleOf(System.Drawing.Rectangle bounds) =>
        GetDpiForMonitor(MonitorFromPoint(new(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2), 2), 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1;

    private void Play_Click(object s, RoutedEventArgs e) => Vm.Controller.TogglePlay();
    private void Back_Click(object s, RoutedEventArgs e) => Vm.Controller.Jump(-Vm.Store.Settings.SmallRewindSec);
    private void Forward_Click(object s, RoutedEventArgs e) => Vm.Controller.Jump(Vm.Store.Settings.SmallRewindSec);
    private void Full_Click(object s, RoutedEventArgs e) => Vm.MiniPlayer = false;
    private void Close_Click(object s, RoutedEventArgs e) => Close();
    private void DozeKeep_Click(object s, RoutedEventArgs e) => Vm.Controller.ClearDoze();
    private void DozeRewind_Click(object s, RoutedEventArgs e) => Vm.Controller.RewindToDoze();

    // Focus goes to the wake prompt and back, once the two have swapped places, and only while this window has it: focus
    // taken in a window without it would bring that window to the front, over the game being played.
    private void Doze_IsVisibleChanged(object s, DependencyPropertyChangedEventArgs e)
    {
        if (IsActive) Dispatcher.BeginInvoke(DispatcherPriority.Input, () => (DozeRewind.IsVisible ? DozeRewind : PlayButton).Focus());
    }

    private const uint SwpNoSize = 0x1, SwpNoZOrder = 0x4, SwpNoActivate = 0x10;
    private const int DwmwaCloak = 13;
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(System.Drawing.Point point, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
}
