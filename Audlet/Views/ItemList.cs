using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Audlet.Views;

// A list whose cards or rows the keyboard focuses one at a time. A screen reader hears it as a list of its ListEntry items.
public sealed class ItemList : ItemsControl
{
    // A plain list: the usual peer would put each entry inside a data item of its own, named by its container.
    protected override AutomationPeer OnCreateAutomationPeer() => new ListPeer(this);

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

        // Counted among all the list's items, so a library larger than the cards made so far still reads as "3 of 200".
        protected override int GetPositionInSetCore() => List() is { } list ? list.ItemContainerGenerator.IndexFromContainer(VisualTreeHelper.GetParent(owner)) + 1 : base.GetPositionInSetCore();
        protected override int GetSizeOfSetCore() => List() is { } list ? list.Items.Count : base.GetSizeOfSetCore();
        private ItemsControl? List() => VisualTreeHelper.GetParent(owner) is { } container ? ItemsControl.ItemsControlFromItemContainer(container) : null;
    }
}
