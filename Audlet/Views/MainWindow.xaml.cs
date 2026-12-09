using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using Audlet.Library;
using Audlet.Models;
using Audlet.ViewModels;

namespace Audlet.Views;

public partial class MainWindow : Window
{
    private MainViewModel Vm => (MainViewModel)DataContext;
    private TrayIcon? _tray;
    private GlobalHotkeys? _hotkeys;
    private bool _exiting;
    private bool _focusByKeyboard;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Closing += OnClosing;
        PreviewKeyDown += OnKeyDown;
        // A click on the control that already has focus moves no focus, so it counts here.
        PreviewMouseDown += (o, a) => { Vm.Controller.ResetSleep(); _focusByKeyboard = false; };
        // Focus given back when the window is activated again has no old focus, and keeps how it last arrived.
        PreviewGotKeyboardFocus += (o, a) => { if (a.OldFocus is not null) _focusByKeyboard = InputManager.Current.MostRecentInputDevice is KeyboardDevice; };
        PreviewKeyUp += (o, a) => { if (a.Key == _opener) _opener = Key.None; };
    }

    // The key that opened a book from the keyboard, while it is still held: its repeats would press Play, which now has
    // focus, or play and pause as Space does, so they are dropped until the key is let go.
    private Key _opener;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var s = Vm.Store.Settings;
        if (!double.IsNaN(s.WindowLeft)) { Left = s.WindowLeft; Top = s.WindowTop; }
        Width = s.WindowWidth; Height = s.WindowHeight;
        if (s.WindowMaximized) WindowState = WindowState.Maximized;
        SidebarCol.Width = new GridLength(s.SidebarWidth);
        _hotkeys = new GlobalHotkeys(this, Vm.Controller);
        _hotkeys.Enable(s.GlobalHotkeys);
        Vm.HotkeysToggled += on => _hotkeys.Enable(on);
        Vm.HotkeysChanged += () => _hotkeys.Reload();
        _ = new TaskbarButtons(this, Vm.Controller);
        _tray = new TrayIcon(Vm.Controller);
        _tray.ShowRequested += Restore;
        _tray.MiniPlayerRequested += () => Vm.MiniPlayer = true;
        _tray.ExitRequested += ForceClose;
        Vm.PropertyChanged += (o, a) => { if (a.PropertyName == nameof(MainViewModel.MiniPlayer)) ShowMiniPlayer(Vm.MiniPlayer); };
        Vm.PropertyChanged += (o, a) => { if (a.PropertyName is nameof(MainViewModel.Section) or nameof(MainViewModel.FirstRun)) ShowSection(); };
        Vm.Controller.PropertyChanged += (o, a) => { if (a.PropertyName == nameof(Player.PlaybackController.CurrentBook)) UpdatePlayerBar(); };
        ShowSection();
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        var s = Vm.Store.Settings;
        if (s.CloseToTray && !_exiting)
        {
            // Keep playing from the tray; Exit in the tray menu quits for real.
            e.Cancel = true;
            Hide();
            return;
        }
        if (_mini is { } mini) { _mini = null; mini.Close(); }   // quitting from the mini player, which keeps its place
        _tray?.Dispose();
        _hotkeys?.Dispose();
        // Minimised, it keeps the state and the place it comes back to, as when it started minimised at sign-in and never opened.
        var state = WindowState == WindowState.Minimized ? _shownState : WindowState;
        s.WindowMaximized = state == WindowState.Maximized;
        if (state == WindowState.Normal && RestoreBounds is { IsEmpty: false } r) { s.WindowLeft = r.Left; s.WindowTop = r.Top; s.WindowWidth = r.Width; s.WindowHeight = r.Height; }
        if (SidebarCol.ActualWidth > 0) s.SidebarWidth = SidebarCol.ActualWidth;   // none while a window started in the tray has never been shown
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        Vm.Controller.ResetSleep();
        if (e.IsRepeat && e.Key == _opener) { e.Handled = true; return; }
        // Text boxes keep their keys but Escape, which none of them uses, and a shortcut button in Settings keeps every key while it waits for a key press.
        if (Keyboard.FocusedElement is Button { Tag: "key" } || Keyboard.FocusedElement is TextBox && e.Key != Key.Escape) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape) { if (Escape(Vm, Keyboard.FocusedElement is TextBox, () => Content.Content is NowPlayingView v && v.ClosePopups())) e.Handled = true; return; }
        if (Perform(Vm, ActionFor(Vm.Store.Settings, key, Keyboard.Modifiers, Keyboard.FocusedElement, _focusByKeyboard))) e.Handled = true;
    }

    // The action a key runs: a media key's own, or the shortcut it is bound to. Static so every window maps keys alike.
    public static string? ActionFor(Settings s, Key key, ModifierKeys mods, object? focused, bool focusByKeyboard) => key switch
    {
        Key.MediaPlayPause => "PlayPause",
        Key.MediaNextTrack => "NextChapter",
        Key.MediaPreviousTrack => "PrevChapter",
        _ when KeyGestures.IsModifier(key) => null,
        _ => ShortcutFor(s, key, mods, focused, focusByKeyboard),
    };

    // Runs an action of Keybindings; false for none. Static so every window runs the same actions.
    public static bool Perform(MainViewModel vm, string? action)
    {
        var c = vm.Controller; var s = vm.Store.Settings;
        switch (action)
        {
            case "PlayPause": c.TogglePlay(); break;
            case "Rewind": c.Jump(-s.SmallRewindSec); break;
            case "Forward": c.Jump(s.SmallRewindSec); break;
            case "BigRewind": c.Jump(-s.BigRewindSec); break;
            case "BigForward": c.Jump(s.BigRewindSec); break;
            case "PrevChapter": c.PrevChapter(); break;
            case "NextChapter": c.NextChapter(); break;
            case "SpeedUp": c.AdjustSpeed(0.05); break;
            case "SpeedDown": c.AdjustSpeed(-0.05); break;
            case "Bookmark": c.AddBookmark(""); break;
            case "Lock": c.Locked = !c.Locked; break;
            case "MiniPlayer": vm.MiniPlayer = !vm.MiniPlayer; break;
            default: return false;
        }
        return true;
    }

    // Null when the focused control acts on the key itself; static so a test needs no window.
    // Only focus the keyboard brought keeps keys: a click leaves focus where a mouse user expects the shortcuts to work.
    public static string? ShortcutFor(Settings s, Key key, ModifierKeys mods, object? focused, bool focusByKeyboard)
    {
        var kept = focusByKeyboard && mods == ModifierKeys.None && focused switch
        {
            ListBoxItem or ListBox or ComboBox => key is Key.Up or Key.Down,
            ToggleButton => key == Key.Space,   // a check box, radio button or toggle
            Slider { Name: "Seek" } => false,   // its arrows seek by the rewind step as shortcuts; its own step is 0.1 s
            Slider { Orientation: Orientation.Vertical } => key is Key.Up or Key.Down,
            Slider or GridSplitter => key is Key.Left or Key.Right,   // both splitters here resize columns; a row splitter would keep Up and Down instead
            Border { DataContext: Book or GroupHeading } => key is Key.Enter or Key.Space or Key.Left or Key.Right or Key.Up or Key.Down,   // a library card or a group's heading
            Border { DataContext: Bookmark or BookmarkRow } => key is Key.Enter or Key.Up or Key.Down or Key.Delete,   // a bookmark row: Delete removes it
            Border => key is Key.Enter or Key.Up or Key.Down,   // a Chapters or History row
            ScrollViewer { ScrollableHeight: > 0 } => key is Key.Up or Key.Down,   // a pane with nothing to scroll leaves them speed keys
            _ => false,
        };
        return kept ? null : Keybindings.ActionFor(s, KeyGestures.Format(key, mods));
    }

    // What sits on top answers first: the doze prompt keeps going, then an open pop-up closes; static so a test needs no window.
    public static bool Escape(MainViewModel vm, bool typing, Func<bool> closePopup)
    {
        if (vm.Controller.DozePromptVisible) { vm.Controller.ClearDoze(); return true; }
        if (closePopup()) return true;
        if (typing || vm.Section != Section.NowPlaying) return false;   // leaving would drop a bookmark note being typed
        vm.Section = Section.Library;
        return true;
    }

    private void ShowSection()
    {
        ((Content.Content as FrameworkElement)?.DataContext as IDisposable)?.Dispose();
        if (Vm.FirstRun && Vm.Section != Section.Settings) { Content.Content = new FirstRunView { DataContext = Vm }; return; }
        Content.Content = Vm.Section switch
        {
            Section.NowPlaying => new NowPlayingView { DataContext = new NowPlayingViewModel(Vm) },
            Section.Bookmarks => new BookmarksView { DataContext = new BookmarksViewModel(Vm) },
            Section.Statistics => new StatisticsView { DataContext = new StatisticsViewModel(Vm) },
            Section.Settings => new SettingsView { DataContext = new SettingsViewModel(Vm) },
            _ => new LibraryView { DataContext = new LibraryViewModel(Vm, Vm.Section) },
        };
        var tag = Vm.Section == Section.NowPlaying ? null : Vm.Section.ToString();
        foreach (ListBoxItem item in Nav.Items) item.IsSelected = (string)item.Tag == tag;
        UpdatePlayerBar();
        // Only a book opened from the keyboard (a card, a Bookmarks page row) comes here by key: Play takes focus, after
        // the doze prompt if the book brought one up. A click leaves focus alone.
        if (Content.Content is NowPlayingView view && InputManager.Current.MostRecentInputDevice is KeyboardDevice)
        {
            view.Loaded += FocusPlay;
            _opener = new[] { Key.Enter, Key.Space }.FirstOrDefault(Keyboard.IsKeyDown);
        }
        void FocusPlay(object s, RoutedEventArgs e)
        {
            var np = (NowPlayingView)s;
            np.Loaded -= FocusPlay;
            if (Vm.Controller.DozePromptVisible) _beforeDoze = np.PlayButton; else np.PlayButton.Focus();
        }
    }

    private void UpdatePlayerBar() =>
        PlayerBar.Visibility = Vm.Controller.CurrentBook is not null && Vm.Section != Section.NowPlaying ? Visibility.Visible : Visibility.Collapsed;

    private void Nav_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedItem is ListBoxItem { Tag: string tag } && Enum.TryParse<Section>(tag, out var s) && s != Vm.Section) Vm.Section = s;
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths) await Vm.AddDroppedAsync(paths);
    }

    public void Restore()
    {
        if (Vm.MiniPlayer) { Vm.MiniPlayer = false; return; }   // the mini player closes and comes back here
        Show();
        if (WindowState == WindowState.Minimized) WindowState = _shownState;
        Activate();
    }

    private WindowState _shownState = WindowState.Normal;   // what it was before it was minimised

    // The mini player shows in place of this window, which waits minimised with its taskbar button and thumbnail buttons, or
    // stays in the tray when it was there; the mini player takes its Alt+Tab entry. Back, the mini player closes and this
    // window is as it was.
    private MiniPlayerWindow? _mini;
    private void ShowMiniPlayer(bool on)
    {
        if (on == (_mini is not null)) return;
        if (on)
        {
            _mini = new MiniPlayerWindow { DataContext = Vm };
            _mini.Closed += MiniPlayer_Closed;
            _mini.Show();
            // Minimised as WindowState would do it, that activates the window under this one and takes the focus from the mini player.
            if (IsVisible) ShowWindow(new WindowInteropHelper(this).Handle, ShowMinNoActive);
            return;
        }
        var mini = _mini!;
        _mini = null;
        mini.Close();
        Restore();
    }

    // Closed with its close button or Alt+F4: back to this window, or to the tray where closing leads there. It plays on.
    private void MiniPlayer_Closed(object? sender, EventArgs e)
    {
        if (sender != _mini) return;   // closed on the way back, or on quitting
        _mini = null;
        Vm.MiniPlayer = false;
        if (Vm.Store.Settings.CloseToTray) Hide(); else Restore();
    }

    private void MiniPlayer_Click(object s, RoutedEventArgs e) => Vm.MiniPlayer = true;

    private const int ShowMinNoActive = 7;
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);

    // A start at sign-in. Set up as on showing but not shown, so only the tray icon appears; or minimised on the taskbar
    // when closing quits. Either way the window takes no focus.
    public void ShowQuietly(bool toTray)
    {
        new WindowInteropHelper(this).EnsureHandle();
        Loaded -= OnLoaded;
        OnLoaded(this, new RoutedEventArgs());
        if (toTray) return;
        _shownState = WindowState;   // a window never shown raises no StateChanged, so maximised from the settings was not noted
        ShowActivated = false;
        WindowState = WindowState.Minimized;
        Show();
        // Windows brings a window minimised before it was ever shown back at its normal size from the taskbar; told it
        // was maximised, it brings it back maximised.
        if (_shownState != WindowState.Maximized) return;
        var handle = new WindowInteropHelper(this).Handle;
        var placement = new Placement { Length = System.Runtime.InteropServices.Marshal.SizeOf<Placement>() };
        GetWindowPlacement(handle, ref placement);
        (placement.Flags, placement.ShowCommand) = (placement.Flags | RestoreToMaximized, ShowMinNoActive);
        SetWindowPlacement(handle, ref placement);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct Placement { public int Length, Flags, ShowCommand, MinX, MinY, MaxX, MaxY, Left, Top, Right, Bottom; }
    private const int RestoreToMaximized = 2;
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetWindowPlacement(IntPtr hwnd, ref Placement placement);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetWindowPlacement(IntPtr hwnd, ref Placement placement);

    public void ForceClose() { _exiting = true; Close(); }

    private void Speed_Click(object s, RoutedEventArgs e) { Vm.Controller.CycleSpeed(); e.Handled = true; }
    private void DozeKeep_Click(object s, RoutedEventArgs e) => Vm.Controller.ClearDoze();

    // The doze prompt takes focus while it shows and gives it back when it goes. On the button itself: the prompt
    // becomes visible before its buttons do, and a button not yet visible takes no focus. A window hidden to the tray
    // hides the prompt but does not end it, so the focus to give back waits for the window to come back.
    private IInputElement? _beforeDoze;
    private void DozeRewind_IsVisibleChanged(object s, DependencyPropertyChangedEventArgs e)
    {
        // Only for a prompt that is up: the button also shows for a moment before the prompt's binding hides it, and focus
        // taken then would bring a window started minimised at sign-in to the front.
        if ((bool)e.NewValue && Vm.Controller.DozePromptVisible) { _beforeDoze ??= Keyboard.FocusedElement; ((UIElement)s).Focus(); }
        else if (!Vm.Controller.DozePromptVisible)
        {
            if (_beforeDoze is UIElement { IsVisible: true } back) back.Focus();
            _beforeDoze = null;
        }
    }
    private void DozeRewind_Click(object s, RoutedEventArgs e) => Vm.Controller.RewindToDoze();

    private void Minimize_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object s, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object s, RoutedEventArgs e) => Close();

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        ShowState(MaximizeButton, WindowState);
        if (WindowState != WindowState.Minimized) _shownState = WindowState;
        if (WindowState != WindowState.Minimized && Vm.MiniPlayer) Vm.MiniPlayer = false;   // brought back from the taskbar or Alt+Tab
    }

    // Glyph and tooltip, and through the tooltip the screen reader name, change together; static so a test needs no window.
    public static void ShowState(Button maximize, WindowState state)
    {
        maximize.Content = state == WindowState.Maximized ? "\uE923" : "\uE922";
        maximize.ToolTip = state == WindowState.Maximized ? "Restore" : "Maximize";
    }

    private void Sidebar_DragCompleted(object sender, DragCompletedEventArgs e) => Vm.Store.Settings.SidebarWidth = SidebarCol.ActualWidth;
    private void PlayerBar_Click(object sender, MouseButtonEventArgs e) { if (e.OriginalSource is not Button) Vm.ToggleNowPlaying(); }
    private void Play_Click(object s, RoutedEventArgs e) { Vm.Controller.TogglePlay(); e.Handled = true; }
    private void SmallBack_Click(object s, RoutedEventArgs e) { Vm.Controller.Jump(-Vm.Store.Settings.SmallRewindSec); e.Handled = true; }
    private void SmallFwd_Click(object s, RoutedEventArgs e) { Vm.Controller.Jump(Vm.Store.Settings.SmallRewindSec); e.Handled = true; }
    private void BigBack_Click(object s, RoutedEventArgs e) { Vm.Controller.Jump(-Vm.Store.Settings.BigRewindSec); e.Handled = true; }
    private void BigFwd_Click(object s, RoutedEventArgs e) { Vm.Controller.Jump(Vm.Store.Settings.BigRewindSec); e.Handled = true; }
    private void Sleep_Click(object s, RoutedEventArgs e)
    {
        if (Vm.Controller.SleepActive) Vm.Controller.StopSleep(); else Vm.Controller.StartSleep(Vm.Store.Settings.SleepDefaultMin);
        e.Handled = true;
    }
}
