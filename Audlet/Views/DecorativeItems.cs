using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Audlet.Views;

// Items drawn for the eye only, such as the chapter marks on the seek bar, which a screen reader would read out as raw data.
public sealed class DecorativeItems : ItemsControl
{
    public DecorativeItems() => Focusable = false;   // nothing to act on, so no Tab stop either

    // A null peer would make WPF fall back to the usual item list, so the peer is kept out of the control and content views instead.
    protected override AutomationPeer OnCreateAutomationPeer() => new RawViewOnly(this);

    private sealed class RawViewOnly(DecorativeItems owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override List<AutomationPeer>? GetChildrenCore() => null;
        protected override bool IsControlElementCore() => false;
        protected override bool IsContentElementCore() => false;
    }
}
