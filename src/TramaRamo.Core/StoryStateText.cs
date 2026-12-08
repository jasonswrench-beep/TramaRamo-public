using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private (PartDocument Part, XElement Root, StoryObject Current, string Name) StateRootTarget(StoryObject item, string stateName)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(stateName);
        var target = InitialStateTarget([item]);
        var current = ResolveSelection([item])[0];
        var owner = target.Nodes[0];
        if (owner.Name.LocalName != "btn")
            throw new NotSupportedException("State authoring currently supports mapped buttons. Choice-control inheritance remains read-only.");
        var name = current.StatePreviews.Keys.FirstOrDefault(value => value.Equals(stateName.Trim(), StringComparison.OrdinalIgnoreCase));
        if (name == null) throw new NotSupportedException("Choose a stored button state with a closed, source-backed root.");
        var states = Child(owner, "stateLst")!.Elements().Where(state => A(state, "name").Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (states.Length != 1) throw new NotSupportedException("The selected state source is ambiguous.");
        var rootId = A(states[0], "defG");
        var roots = Child(states[0], "shapeLst")!.Elements().Where(shape => A(shape, "g").Equals(rootId, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (roots.Length != 1) throw new NotSupportedException("The selected state's root is ambiguous.");
        // InitialStateTarget validates a separately parsed lexical view. Map
        // its exact source index back to PartDocument's current tree before
        // the existing text and appearance patchers address original spans.
        var root = target.Part.CurrentElements(_edits)[target.Xml.Index(roots[0])];
        return (target.Part, root, current, name);
    }

    private (PartDocument Part, XElement Root, StoryStateText Text, string Name) StateTextTarget(StoryObject item, string stateName)
    {
        var target = StateRootTarget(item, stateName);
        var name = target.Current.StateTexts.Keys.FirstOrDefault(value => value.Equals(target.Name, StringComparison.OrdinalIgnoreCase));
        if (name == null || !target.Current.StateTexts.TryGetValue(name, out var text) || !text.CanEditFullText)
            throw new NotSupportedException("Choose a stored button state with a closed, editable whole-text source.");
        return (target.Part, target.Root, text, name);
    }

    public bool CanEditObjectStateText(StoryObject item, string stateName)
    {
        try { _ = StateTextTarget(item, stateName); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    /// <summary>Edits only the explicitly selected stored state's root label in one Undo action.</summary>
    public void UpdateObjectStateText(StoryObject item, string stateName, string text)
    {
        ValidateText(text);
        var target = StateTextTarget(item, stateName);
        // State-edit mode addresses this exact state. It intentionally does not
        // synchronize equal labels in Normal, sibling states or the owner.
        ApplyEdit(BuildTextPatches(target.Part, target.Root, text, null));
    }

    /// <summary>Formats only the explicitly selected stored state's mapped text runs in one Undo action.</summary>
    public void UpdateObjectStateTextStyle(StoryObject item, string stateName, int runIndex, StoryTextStyle style)
    {
        ValidateTextStyle(style);
        var target = StateTextTarget(item, stateName);
        if (!target.Text.CanFormatText) throw new NotSupportedException("The selected state does not have a mapped rich-text formatting source.");
        ApplyEdit(BuildTextStylePatches(target.Part, target.Root, target.Text.TextRuns, runIndex, style));
    }
}
