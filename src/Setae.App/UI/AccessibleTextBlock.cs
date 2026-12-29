using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Setae.App.UI;

public sealed class AccessibleTextBlock : TextBlock
{
    protected override AutomationPeer OnCreateAutomationPeer()
    {
        return new AccessibleTextBlockAutomationPeer(this);
    }

    public void Announce()
    {
        var peer = UIElementAutomationPeer.FromElement(this)
            ?? UIElementAutomationPeer.CreatePeerForElement(this);

        if (peer is AccessibleTextBlockAutomationPeer accessiblePeer)
        {
            accessiblePeer.RaiseLiveRegionChanged();
        }
    }

    private sealed class AccessibleTextBlockAutomationPeer : TextBlockAutomationPeer
    {
        public AccessibleTextBlockAutomationPeer(TextBlock owner)
            : base(owner)
        {
        }

        public void RaiseLiveRegionChanged()
        {
            RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }
}
