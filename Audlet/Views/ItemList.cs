using System.Collections.Specialized;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Audlet.Views;

// A list whose cards or rows the keyboard focuses one at a time. A screen reader hears it as a list of its ListEntry items.
public sealed class ItemList : ItemsControl
{
    // A plain list: the usual peer would put each entry inside a data item of its own, named by its container.
    protected override AutomationPeer OnCreateAutomationPeer() => new ListPeer(this);

    // Where focus goes when the list it was on is emptied, such as the tab that shows the list.
    public UIElement? Owner { get; set; }

    // Where keyboard focus last was among the items, kept so it outlives the cards or rows a rebuild destroys.
    private ListEntry? _entry;
    private object? _item;
    private int _index = -1;
    private bool _byKeyboard, _restoring;

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        if (e.NewFocus is not ListEntry entry || ContainerFromElement(entry) is not { } container) return;
        (_entry, _item, _index) = (entry, ItemContainerGenerator.ItemFromContainer(container), ItemContainerGenerator.IndexFromContainer(container));
        _byKeyboard = InputManager.Current.MostRecentInputDevice is KeyboardDevice;
    }

    // A list cleared and filled again (after a card's menu command, a rescan, a chapter change) destroys the focused card
    // or row. Focus goes to the same item, else the one now in its place, else the one before it; only when the keyboard
    // brought focus there and acted last, so a search box or a click keeps the focus it has.
    protected override void OnItemsChanged(NotifyCollectionChangedEventArgs e)
    {
        base.OnItemsChanged(e);
        if (_restoring || e.Action == NotifyCollectionChangedAction.Add || !_byKeyboard || !HoldsFocus()) return;
        _restoring = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Restore);
    }

    // Focus on one of its entries, or on the menu of one (Shift+F10, then a command).
    private bool HoldsFocus() => Keyboard.FocusedElement is DependencyObject f && (f == _entry || IsAncestorOf(f)
        || f is MenuItem item && ItemsControlFromItemContainer(item) is ContextMenu { PlacementTarget: { } on } && IsAncestorOf(on));

    private void Restore()
    {
        _restoring = false;
        // A click came between, or focus has a place already: an entry that survived, a box, a button.
        if (InputManager.Current.MostRecentInputDevice is not KeyboardDevice || Keyboard.FocusedElement is UIElement { IsVisible: true } and not Window) return;
        var index = Items.IndexOf(_item);
        if (index < 0) index = Math.Min(_index, Items.Count - 1);
        if (index < 0) { Owner?.Focus(); return; }
        UpdateLayout();
        // A card far out of sight is not made; of those that are, the nearest takes focus.
        var near = Enumerable.Range(0, Items.Count).Where(i => ItemContainerGenerator.ContainerFromIndex(i) is not null).OrderBy(i => Math.Abs(i - index)).Cast<int?>().FirstOrDefault();
        if (near is { } i && ItemContainerGenerator.ContainerFromIndex(i) is DependencyObject c && VisualTreeHelper.GetChildrenCount(c) > 0) (VisualTreeHelper.GetChild(c, 0) as UIElement)?.Focus();
    }

    // Picks the item Tab lands on whatever else, such as the chapter that plays.
    public Func<object, bool>? Current { get; set; }

    // Tab or Shift+Tab from outside lands where the user is, as a roving Tab stop does: on the Current item, else on the
    // card or row last focused while it is in sight, else on the first one in sight; never on one scrolled out of sight,
    // so the list does not jump. Taken over before focus lands, so nothing scrolls to the one WPF would have picked.
    protected override void OnPreviewGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnPreviewGotKeyboardFocus(e);
        if (!Keyboard.IsKeyDown(Key.Tab) || e.OldFocus is DependencyObject old && IsAncestorOf(old) || Landing() is not { } target || target == e.NewFocus) return;
        e.Handled = true;
        target.Focus();
    }

    private ListEntry? Landing()
    {
        var entries = Enumerable.Range(0, Items.Count).Select(ItemContainerGenerator.ContainerFromIndex)
            .OfType<DependencyObject>().Where(c => VisualTreeHelper.GetChildrenCount(c) > 0).Select(c => VisualTreeHelper.GetChild(c, 0)).OfType<ListEntry>().ToList();
        return (Current is { } current ? entries.FirstOrDefault(x => current(x.DataContext)) : null)
            ?? entries.FirstOrDefault(x => x == _entry && InSight(x)) ?? entries.FirstOrDefault(InSight);
    }

    // Its top edge shows in the scroll pane around the list.
    private static bool InSight(FrameworkElement entry)
    {
        DependencyObject? d = entry;
        while (d is not null and not ScrollViewer) d = VisualTreeHelper.GetParent(d);
        if (d is not ScrollViewer pane) return true;
        var top = entry.TransformToAncestor(pane).Transform(new Point()).Y;
        return top >= 0 && top < pane.ViewportHeight;
    }

    // The focused card stays made while the page scrolls far from it, but its neighbours do not; an arrow brings it back
    // into view first, as a list box does, so the arrow has neighbours to move to. Among cards the arrows go by row and
    // column, onto and past a group's heading; WPF's nearest item in the direction would skip the short last row of a group.
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down) || e.OriginalSource is not ListEntry entry) return;
        entry.BringIntoView();
        UpdateLayout();   // the scroll, then the cards it brings into view
        UpdateLayout();
        if (VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(entry)) is not CardPanel) return;
        e.Handled = true;
        Next(entry, e.Key)?.Focus();
    }

    // Among cards, the card or heading an arrow key moves to from an entry; null at an edge.
    public ListEntry? Next(ListEntry from, Key key) =>
        VisualTreeHelper.GetParent(from) is DependencyObject container && VisualTreeHelper.GetParent(container) is CardPanel panel
        && panel.Step(ItemContainerGenerator.IndexFromContainer(container), key) is { } next && ItemContainerGenerator.ContainerFromIndex(next) is DependencyObject target
        && VisualTreeHelper.GetChildrenCount(target) > 0 ? VisualTreeHelper.GetChild(target, 0) as ListEntry : null;

    private sealed class ListPeer(ItemList owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;
    }
}

// The card or row of an ItemList that takes keyboard focus. Without a peer of its own, a screen reader would be told the
// window has focus; with it, it hears a list item by AutomationProperties.Name and its place in the list, and Invoke
// raises Invoked, which the view handles as it does Enter.
public sealed class ListEntry : Border
{
    public static readonly RoutedEvent InvokedEvent = EventManager.RegisterRoutedEvent(nameof(Invoked), RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(ListEntry));
    public event RoutedEventHandler Invoked { add => AddHandler(InvokedEvent, value); remove => RemoveHandler(InvokedEvent, value); }

    // Whether a key acts on the card or row it reached: only its first press does, so a held key opens, jumps or deletes
    // once. Delete removes a bookmark with no undo, so it also wants no modifier: Shift or Ctrl with it removes none.
    // Static so a test needs no view.
    public static bool ActsOn(Key key, ModifierKeys mods, bool repeat) => !repeat && (key != Key.Delete || mods == ModifierKeys.None);

    protected override AutomationPeer OnCreateAutomationPeer() => new EntryPeer(this);

    private sealed class EntryPeer(ListEntry owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;
        public override object GetPattern(PatternInterface pattern) => pattern == PatternInterface.Invoke ? this : base.GetPattern(pattern);

        // Queued, as a button's Invoke is: the screen reader's call returns at once, not after a book has loaded.
        public void Invoke()
        {
            if (!IsEnabled()) throw new ElementNotEnabledException();
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => owner.RaiseEvent(new RoutedEventArgs(InvokedEvent, owner)));
        }

        // Counted among all the list's items of its kind, so a library larger than the cards made so far still reads as
        // "3 of 200", and a group's heading as one of the headings, not of the books.
        protected override int GetPositionInSetCore() => Place()?.Position ?? base.GetPositionInSetCore();
        protected override int GetSizeOfSetCore() => Place()?.Size ?? base.GetSizeOfSetCore();

        private (int Position, int Size)? Place()
        {
            if (VisualTreeHelper.GetParent(owner) is not { } container || ItemsControl.ItemsControlFromItemContainer(container) is not { } list) return null;
            var index = list.ItemContainerGenerator.IndexFromContainer(container);
            if (index < 0) return null;
            var kind = list.Items[index].GetType();
            int position = 0, size = 0;
            for (var i = 0; i < list.Items.Count; i++)
                if (list.Items[i].GetType() == kind) { size++; if (i <= index) position++; }
            return (position, size);
        }
    }
}
