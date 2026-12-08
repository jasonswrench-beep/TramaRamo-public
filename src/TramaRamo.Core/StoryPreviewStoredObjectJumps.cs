using System.Xml.Linq;

namespace TramaRamo.Core;

public enum StoryPreviewClickJumpKind { Next, Previous, Slide }

/// <summary>
/// A stored object click's Jump to slide that the preview runs after the object's variable actions: Next or Previous
/// within the owner's regular scene, or a named slide (<c>actSubType="spec"</c>, <c>jumpG</c>) in a regular scene. In the
/// readable corpus, unconditional object click jumps on top-level base-slide objects are named 47, Next 15 and Previous 6.
/// </summary>
public sealed record StoryPreviewObjectClickJump(
    string SlidePartName,
    string ObjectId,
    StoryPreviewClickJumpKind Kind,
    string DestinationSlidePartName,
    string DestinationSlideName,
    string TriggerId,
    int Order,
    IReadOnlyList<StoryPreviewNumberConditionTerm>? Conditions = null,
    IReadOnlyList<StoryPreviewStateConditionTerm>? StateConditions = null,
    bool AnyOf = false)
{
    /// <summary>Whether the jump runs only when its conditions hold (round 85).</summary>
    public bool IsConditional => Conditions is { Count: > 0 } || StateConditions is { Count: > 0 };
}

/// <summary>
/// Round 97: the Else branch of a conditional slide trigger (round 72): the jump that runs when the trigger's conditions do
/// not hold. The corpus holds none; TramaRamo writes them (SetTriggerElse) in Storyline's own form.
/// </summary>
public sealed record StoryPreviewElseJump(string TriggerId, StoryPreviewClickJumpKind Kind, string DestinationSlidePartName, string DestinationSlideName);

public sealed partial class StoryProject
{
    private static readonly HashSet<string> NavigationDataAttributes = new(StringComparer.Ordinal)
    {
        "enabled", "event", "action", "actSubType", "NavigationIntent", "NavigationState"
    };

    /// <summary>
    /// The closed stored Jump to slide on a click owner: an enabled OnClick <c>jumpToSlide</c> in the reduced spelling
    /// (<c>slide</c>/<c>scene</c> only) or Storyline's native one (all 11 inert <c>data</c> children, the jump's own inert
    /// <c>other</c>), whose destination resolves in a regular scene and is not the owner's slide. Round 85: the jump may
    /// carry conditions the preview maps (<see cref="TryMapPreviewConditions"/>: object states, variables), and in the
    /// native spelling the leftover state fields of an earlier Change state action and the default browser options.
    /// </summary>
    private bool TryClosedClickJump(StoredOwnerTrigger item, out StoryPreviewObjectClickJump jump)
    {
        jump = null!;
        if (!TryClosedJumpTrigger(item.Slide, item.Trigger, item.Namespace, item.TriggerIds, "OnClick", out var kind, out var destination,
                out var terms, out var states, out var anyOf)) return false;
        jump = new StoryPreviewObjectClickJump(item.Slide.PartName, item.Owner.Id, kind, destination.PartName, destination.Name, A(item.Trigger, "g"), item.Order,
            terms, states, anyOf);
        return true;
    }

    // Round 88: one closed stored Jump to slide on the given event, for an object's click (above) or a slide's own start.
    private bool TryClosedJumpTrigger(StorySlide owner, XElement trigger, XNamespace ns, IReadOnlyList<string> triggerIds, string expectedEvent,
        out StoryPreviewClickJumpKind jumpKind, out StorySlide destination, out IReadOnlyList<StoryPreviewNumberConditionTerm> terms,
        out IReadOnlyList<StoryPreviewStateConditionTerm> states, out bool anyOf)
    {
        jumpKind = default; destination = null!; terms = []; states = []; anyOf = false;
        if (trigger.Name.Namespace != ns || trigger.Name.LocalName != "trig" || !IsClosedNumberActionTriggerElement(trigger)
            || trigger.Descendants().Any(element => element.Name.LocalName is "trig" or "elseTrigger")) return false;
        var id = A(trigger, "g");
        if (triggerIds.Count(other => other.Equals(id, StringComparison.OrdinalIgnoreCase)) != 1) return false;
        var children = trigger.Elements().ToArray();
        if (children.Length != 2 || children[0].Name != ns + "data" || children[1].Name != ns + "condLst") return false;

        var data = children[0];
        if (data.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value))
            || data.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration
                && (attribute.Name.Namespace != XNamespace.None || !NavigationDataAttributes.Contains(attribute.Name.LocalName)))
            || A(data, "enabled") != "true" || A(data, "event") != expectedEvent || A(data, "action") != "jumpToSlide"
            || data.Attribute("NavigationIntent") is { Value: not "Unspecified" } || data.Attribute("NavigationState") is { Value: not "None" }) return false;
        var kind = A(data, "actSubType") switch
        {
            "next" => StoryPreviewClickJumpKind.Next,
            "prev" => StoryPreviewClickJumpKind.Previous,
            "spec" => StoryPreviewClickJumpKind.Slide,
            _ => (StoryPreviewClickJumpKind?)null
        };
        if (kind == null) return false;

        var dataChildren = data.Elements().ToArray();
        if (dataChildren.Any(element => element.Name.Namespace != ns)) return false;
        var names = dataChildren.Select(element => element.Name.LocalName).ToArray();
        // Round 80: also Storyline 3.130's own save of it (IsNativeDataSequence, IsInertClickDataChild, IsInertClickOperand).
        if (IsNativeDataSequence(names))
        {
            foreach (var child in dataChildren.Where(element => element.Name.LocalName is not ("slide" or "other")))
                if (!IsInertClickDataChild(child, ns) && !IsLeftoverJumpShape(child, ns)) return false;
            if (!IsInertClickOperand(dataChildren.Single(element => element.Name.LocalName == "other"), ns, allowBrowserOptions: true)) return false;
        }
        else if (!names.SequenceEqual(["slide", "scene"]) || dataChildren[1].HasElements
            || dataChildren[1].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration)) return false;

        var slide = dataChildren.Single(element => element.Name.LocalName == "slide");
        if (slide.HasElements || !string.IsNullOrWhiteSpace(slide.Value)
            || slide.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration
                && (attribute.Name.Namespace != XNamespace.None || attribute.Name.LocalName is not ("jumpG" or "showNav")))
            || slide.Attribute("showNav") is { Value: not "false" }
            || (kind == StoryPreviewClickJumpKind.Slide) != (slide.Attribute("jumpG") != null)) return false;

        // Round 83: shared with the layer timeline-end jumps (ResolvePreviewJumpDestination).
        var resolved = ResolvePreviewJumpDestination(owner, kind.Value, A(slide, "jumpG"));
        if (resolved == null || !TryMapPreviewConditions(owner, children[1], ns, out var mappedTerms, out var mappedStates, out var mappedAnyOf)) return false;
        jumpKind = kind.Value; destination = resolved; terms = mappedTerms ?? []; states = mappedStates ?? []; anyOf = mappedAnyOf;
        return true;
    }
}

public sealed partial class StoryProject
{
    // Round 97: splits a base-slide trigger's Else branch off for the closed jump readers. Without one, the trigger is returned
    // as it is. With one, it must be in the form round 72 writes and Storyline's own save wrote (ValidateNavigationTrigger,
    // checked on a copy without the player-trigger edit list, group and copiedG, which play no part in it), the branch must be
    // a closed unconditional Jump to slide (its operand's boolVal="True" from Storyline's save is set aside), and parent is
    // the trigger without the branch and without the frame actionG the branch adds. False: an Else the preview does not run.
    private bool TrySplitElse(StorySlide owner, XElement trigger, XNamespace ns, IReadOnlyList<string> triggerIds, out XElement parent, out StoryPreviewElseJump? elseJump)
    {
        parent = trigger; elseJump = null;
        var branch = FindElseBranch(trigger);
        if (branch == null) return !trigger.Descendants().Any(element => element.Name.LocalName == "elseTrigger");
        var check = new XElement(trigger);
        check.SetAttributeValue("edit", "all"); check.SetAttributeValue("group", "none"); check.SetAttributeValue("copiedG", null);
        try { if (ValidateNavigationTrigger(check, ns, allowElse: true) == null) return false; }
        catch (NotSupportedException) { return false; }
        parent = new XElement(trigger);
        var data = parent.Elements().First(element => element.Name.LocalName == "data");
        data.Elements().Single(element => element.Name.LocalName == "elseTrigger").Remove();
        data.Elements().Last().Attribute("actionG")?.Remove();
        var copy = new XElement(ns + "trig", branch.Attributes(), branch.Elements().Select(element => new XElement(element)));
        foreach (var other in copy.Descendants().Where(element => element.Name.LocalName == "other" && A(element, "boolVal") == "True")) other.SetAttributeValue("boolVal", "False");
        if (!TryClosedJumpTrigger(owner, copy, ns, triggerIds, "OnStart", out var kind, out var destination, out var terms, out var states, out _)
            || terms.Count > 0 || states.Count > 0) return false;
        elseJump = new StoryPreviewElseJump(A(branch, "g"), kind, destination.PartName, destination.Name);
        return true;
    }
}

internal static class XElementCopyExtensions
{
    public static XElement WithAttribute(this XElement element, string name, string value)
    {
        element.SetAttributeValue(name, value);
        return element;
    }
}
