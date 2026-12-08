using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using TramaRamo.Core;

namespace TramaRamo.App;

// Round 73: the stage and its object frames are keyboard focusable. Without their own automation peers, UI Automation
// reported each focus stop as the main window, with no name. These peers give screen readers the stage and object names.
public sealed class StageCanvas : Canvas
{
    protected override AutomationPeer OnCreateAutomationPeer() => new NamedStageAutomationPeer(this, AutomationControlType.Pane, "slide stage");
}

public sealed class StageObjectFrame : Border
{
    public static string NameFor(StoryObject item) =>
        $"{(string.IsNullOrWhiteSpace(item.Name) ? item.Kind : item.Name)}, {item.Kind}{(item.IsInherited ? ", inherited, read-only" : "")}";

    protected override AutomationPeer OnCreateAutomationPeer() => new NamedStageAutomationPeer(this, AutomationControlType.Custom, "slide object");
}

internal sealed class NamedStageAutomationPeer(FrameworkElement owner, AutomationControlType type, string localizedType) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => type;
    protected override string GetLocalizedControlTypeCore() => localizedType;
    protected override string GetClassNameCore() => Owner.GetType().Name;
    protected override bool IsControlElementCore() => true;
    protected override bool IsContentElementCore() => true;
}
