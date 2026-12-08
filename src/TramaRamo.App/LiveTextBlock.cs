using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace TramaRamo.App;

/// <summary>
/// A text block that tells screen readers when its text changes. In WPF, setting
/// <see cref="AutomationProperties.LiveSettingProperty"/> alone never announces anything: the element must also raise
/// the UI Automation LiveRegionChanged event. This raises it once, after layout settles, whenever the text changes to
/// something nonempty while the element and its containers are visible, so the final text and visibility are what is read.
/// </summary>
public class LiveTextBlock : TextBlock
{
    /// <summary>Raised after each announcement; a test seam observed by reflection.</summary>
    internal static event Action<LiveTextBlock>? Announced;
    private bool _pending;
    private bool _quiet;

    public LiveTextBlock() : this(AutomationLiveSetting.Polite) { }
    public LiveTextBlock(AutomationLiveSetting setting) => AutomationProperties.SetLiveSetting(this, setting);

    /// <summary>Sets the text without announcing it (for routine background updates such as timed snapshots).</summary>
    public void SetTextQuietly(string text)
    {
        _quiet = true;
        try { Text = text; } finally { _quiet = false; }
    }

    // TextBlock.OnPropertyChanged is sealed; a metadata override adds this callback alongside TextBlock's own. The
    // announcement is deferred, so text set just before the element (or its banner) is made visible is still read.
    static LiveTextBlock() => TextProperty.OverrideMetadata(typeof(LiveTextBlock),
        new FrameworkPropertyMetadata(string.Empty, (sender, _) => { if (sender is LiveTextBlock block && !block._quiet) block.Schedule(); }));

    private void Schedule()
    {
        if (_pending) return;
        _pending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { _pending = false; AnnounceNow(); }));
    }

    /// <summary>Raises LiveRegionChanged now if the element has text and nothing hides it. Returns whether it did.</summary>
    internal bool AnnounceNow()
    {
        if (AutomationProperties.GetLiveSetting(this) == AutomationLiveSetting.Off || string.IsNullOrWhiteSpace(Text) || !ShownInTree()) return false;
        var peer = UIElementAutomationPeer.FromElement(this) ?? UIElementAutomationPeer.CreatePeerForElement(this);
        peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        Announced?.Invoke(this);
        return true;
    }

    // Visibility of this element and its ancestors up to its window, so a collapsed banner or panel stays quiet. The
    // window itself is not consulted: screen readers already ignore windows that are not shown.
    private bool ShownInTree()
    {
        for (DependencyObject? node = this; node != null && node is not Window; node = (node is Visual ? VisualTreeHelper.GetParent(node) : null) ?? LogicalTreeHelper.GetParent(node))
            if (node is UIElement element && element.Visibility != Visibility.Visible) return false;
        return true;
    }
}
