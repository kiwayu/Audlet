using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Audlet.Models;
using Audlet.ViewModels;

namespace Audlet.Views;

public partial class NowPlayingView : UserControl
{
    private NowPlayingViewModel Vm => (NowPlayingViewModel)DataContext;

    public NowPlayingView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        SeekOnKeys(Seek, (v, record) => Vm.SeekTo(v, record));
        SaveOnKeys(PanelSplitter, LeftCol, RightCol, SaveShare);
        ChapterList.Current = row => row is ChapterRow { IsCurrent: true };   // Tab into Chapters lands on the chapter that plays
    }

    // A keyboard resize raises no DragCompleted; it leaves both widths in stars of one pixel, so they give the share before layout.
    // Up and Down rewrite both widths to the pixels they already had, so a move is a left width that changed and left its laid-out one.
    public static void SaveOnKeys(GridSplitter splitter, ColumnDefinition left, ColumnDefinition right, Action<double> save)
    {
        var before = left.Width;
        splitter.AddHandler(PreviewKeyDownEvent, new KeyEventHandler((_, _) => before = left.Width), handledEventsToo: true);
        splitter.AddHandler(KeyDownEvent, new KeyEventHandler((_, _) =>
        {
            if (left.Width != before && left.Width.Value != left.ActualWidth) save(left.Width.Value / (left.Width.Value + right.Width.Value));
        }), handledEventsToo: true);
    }

    // A key the seek bar acted on (Page Up, Page Down, Home, End) moved only the thumb; static so a test needs no view.
    // The bool says whether to mark History: a held key marks it once, where the hold began.
    public static void SeekOnKeys(Slider seek, Action<double, bool> seekTo) =>
        seek.AddHandler(KeyDownEvent, new KeyEventHandler((_, e) => { if (e.Handled) seekTo(seek.Value, !e.IsRepeat); }), handledEventsToo: true);

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var f = Vm.Settings.ChaptersPanelFraction;
        LeftCol.Width = new GridLength(f, GridUnitType.Star);
        RightCol.Width = new GridLength(1 - f, GridUnitType.Star);
    }

    private void Splitter_DragCompleted(object s, DragCompletedEventArgs e)
    {
        var total = LeftCol.ActualWidth + RightCol.ActualWidth;
        if (total > 0) SaveShare(LeftCol.ActualWidth / total);
    }

    private void SaveShare(double share) { Vm.Settings.ChaptersPanelFraction = share; Vm.Main.Store.SaveSoon(); }

    private void Tab_Checked(object s, RoutedEventArgs e)
    {
        if (s is not RadioButton { Tag: string t } || ChaptersPane is null) return;
        ChaptersPane.Visibility = t == "0" ? Visibility.Visible : Visibility.Collapsed;
        BookmarksPane.Visibility = t == "1" ? Visibility.Visible : Visibility.Collapsed;
        HistoryPane.Visibility = t == "2" ? Visibility.Visible : Visibility.Collapsed;
    }

    // A click on a row's own delete button deletes; anywhere else on the row jumps there.
    private void Row_Click(object s, MouseButtonEventArgs e) { if (e.OriginalSource is not Button) Jump(((FrameworkElement)s).DataContext); }
    private void Row_KeyDown(object s, KeyEventArgs e)
    {
        if (!ListEntry.ActsOn(e.Key, Keyboard.Modifiers, e.IsRepeat)) return;
        var row = ((FrameworkElement)s).DataContext;
        if (e.Key == Key.Enter) Jump(row);
        else if (e.Key == Key.Delete && row is BookmarkRow b) Vm.DeleteBookmarkCommand.Execute(b.Bookmark);   // as its ✕ does
        else return;
        e.Handled = true;
    }
    private void Row_Invoked(object s, RoutedEventArgs e) => Jump(((FrameworkElement)s).DataContext);

    private void Jump(object row)
    {
        switch (row)
        {
            case ChapterRow r: Vm.JumpToChapterCommand.Execute(r); break;
            case BookmarkRow b: Vm.JumpToBookmarkCommand.Execute(b.Bookmark); break;
            case HistoryEntry h: Vm.UndoToCommand.Execute(h); break;
        }
    }

    private void Seek_MouseMove(object s, MouseEventArgs e)
    {
        var x = e.GetPosition(SeekArea).X;
        var width = SeekArea.ActualWidth;
        if (width <= 0) return;
        var fraction = Math.Clamp(x / width, 0, 1);
        HoverLabel.Text = Vm.ChapterAtFraction(fraction);
        HoverLabel.Margin = new Thickness(Math.Clamp(x - 40, 0, Math.Max(0, width - 160)), -22, 0, 0);
        HoverLabel.Visibility = Visibility.Visible;
    }

    private void Seek_MouseLeave(object s, MouseEventArgs e) => HoverLabel.Visibility = Visibility.Collapsed;

    private void Seek_DragCompleted(object s, DragCompletedEventArgs e) => Vm.SeekToCommand.Execute(Seek.Value);
    private void Seek_Click(object s, MouseButtonEventArgs e) => Dispatcher.BeginInvoke(() => Vm.SeekToCommand.Execute(Seek.Value));

    private void Play_Click(object s, RoutedEventArgs e) => Vm.Controller.TogglePlay();
    private void SmallBack_Click(object s, RoutedEventArgs e) => Vm.Controller.Jump(-Vm.Settings.SmallRewindSec);
    private void SmallFwd_Click(object s, RoutedEventArgs e) => Vm.Controller.Jump(Vm.Settings.SmallRewindSec);
    private void BigBack_Click(object s, RoutedEventArgs e) => Vm.Controller.Jump(-Vm.Settings.BigRewindSec);
    private void BigFwd_Click(object s, RoutedEventArgs e) => Vm.Controller.Jump(Vm.Settings.BigRewindSec);
    private void PrevChapter_Click(object s, RoutedEventArgs e) => Vm.Controller.PrevChapter();
    private void NextChapter_Click(object s, RoutedEventArgs e) => Vm.Controller.NextChapter();
    private void QuickBookmark_Click(object s, RoutedEventArgs e) => Vm.AddBookmarkCommand.Execute(null);

    public bool ClosePopups()
    {
        var open = ((Grid)Content).Children.OfType<Popup>().Where(p => p.IsOpen).ToList();
        open.ForEach(p => p.IsOpen = false);
        return open.Count > 0;
    }

    private void Speed_Click(object s, RoutedEventArgs e) => Open(SpeedPopup, s);
    private void Sleep_Click(object s, RoutedEventArgs e) => Open(SleepPopup, s);
    private void Eq_Click(object s, RoutedEventArgs e) => Open(EqPopup, s);
    private void Boost_Click(object s, RoutedEventArgs e) => Open(BoostPopup, s);
    private void Files_Click(object s, RoutedEventArgs e) => Open(FilesPopup, s);
    // On the name box rather than the first character's delete button, so a second Enter deletes nothing.
    private void Characters_Click(object s, RoutedEventArgs e) { CharactersPane.DataContext = new CharactersViewModel(Vm.Main); Open(CharactersPopup, s, CharactersPane.NameBox); }

    // A pop-up opened from the keyboard drops from the button that opened it, as a flyout does (above it when there is no
    // room below, and kept on screen); one opened with a click shows at the pointer. From the keyboard it also takes
    // focus, on its first control unless told which, and gives it back to the button that opened it when it closes.
    private static void Open(Popup popup, object opener, IInputElement? first = null)
    {
        var byKeyboard = InputManager.Current.MostRecentInputDevice is KeyboardDevice;
        popup.PlacementTarget = byKeyboard ? (UIElement)opener : null;
        popup.Placement = byKeyboard ? PlacementMode.Bottom : PlacementMode.Mouse;
        popup.IsOpen = true;
        if (!byKeyboard) return;
        if (first is null) popup.Child.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); else first.Focus();
        popup.Closed += GiveBack;
        void GiveBack(object? o, EventArgs e) { popup.Closed -= GiveBack; ((UIElement)opener).Focus(); }
    }
    private void SpeedSlider_Changed(object s, RoutedPropertyChangedEventArgs<double> e) { if (s is Slider { IsMouseOver: true } or Slider { IsFocused: true }) Vm.Controller.SetSpeed(e.NewValue); }
}
