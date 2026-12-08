using System.Xml.Linq;

namespace TramaRamo.Core;

/// <summary>The Else branch of one conditional slide trigger (round 72): the jump that runs when the conditions are false.</summary>
public sealed record StoryTriggerElseItem(string TriggerId, string ElseTriggerId, StoryObjectJumpChoice Jump)
{
    public string Display => "Else: " + Jump.Display;
    public override string ToString() => Display;
}

public sealed partial class StoryProject
{
    // Round 72: Storyline's own save (round 72 capture) stores an Else branch as an <elseTrigger> inside the parent's
    // <data>, just before its <frame>, and gives that frame an actionG. The branch is written here in exactly that form
    // (without the copiedG identities Storyline adds to every trigger on its own save). Only base-slide navigation triggers
    // whose conditions are all in the mapped Number form take one, and the branch is a Jump to slide.
    private (TriggerOrderingTarget Target, XElement Trigger, XElement? Else) ResolveTriggerElseTarget(StorySlide slide, string triggerId)
    {
        ArgumentNullException.ThrowIfNull(triggerId);
        var target = ResolveSlideTriggerOrdering(slide, triggerId, allowConditionLists: true, allowPassengers: true);
        var trigger = target.Trigger!;
        // Compare by identity: the two resolvers may read separately parsed copies of the slide XML.
        if (!ResolveNumberEqualsConditions(slide).Any(item => item.Item.TriggerId.Equals(A(trigger, "g"), StringComparison.OrdinalIgnoreCase)))
            throw new NotSupportedException("An Else branch needs a trigger whose conditions are all in the mapped Number form.");
        if (A(Child(trigger, "data"), "action") != "jumpToSlide")
            throw new NotSupportedException("Only a Jump to slide trigger takes an Else branch here.");
        var branch = FindElseBranch(trigger);
        if (branch == null && !IsNativeDataSequence(Child(trigger, "data")!.Elements().Select(element => element.Name.LocalName)))
            throw new NotSupportedException("Only a trigger in Storyline's full data form takes an Else branch.");
        return (target, trigger, branch);
    }

    /// <summary>The Else branch of the trigger, or null when it has none or cannot take one.</summary>
    public StoryTriggerElseItem? GetTriggerElse(StorySlide? slide, string? triggerId)
    {
        if (slide == null || triggerId == null) return null;
        try
        {
            var (_, trigger, branch) = ResolveTriggerElseTarget(slide, triggerId);
            if (branch == null) return null;
            var data = Child(branch, "data")!; var subtype = A(data, "actSubType");
            var choices = SlideJumpChoices(slide.PartName);
            var jump = subtype switch
            {
                "next" => choices.FirstOrDefault(choice => choice.Kind == StoryPreviewClickJumpKind.Next),
                "prev" => choices.FirstOrDefault(choice => choice.Kind == StoryPreviewClickJumpKind.Previous),
                _ => Slides.SingleOrDefault(item => item.Id.Equals(A(Child(data, "slide"), "jumpG"), StringComparison.OrdinalIgnoreCase)) is { } destination
                    ? new StoryObjectJumpChoice(StoryPreviewClickJumpKind.Slide, destination.PartName, destination.Name) : null
            };
            jump ??= new StoryObjectJumpChoice(subtype == "next" ? StoryPreviewClickJumpKind.Next : subtype == "prev" ? StoryPreviewClickJumpKind.Previous
                : StoryPreviewClickJumpKind.Slide, "", "(no slide)");
            return new StoryTriggerElseItem(A(trigger, "g"), A(branch, "g"), jump);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return null; }
    }

    /// <summary>The destinations an Else branch of this trigger can jump to; empty when the trigger cannot take one.</summary>
    public IReadOnlyList<StoryObjectJumpChoice> GetTriggerElseChoices(StorySlide? slide, string? triggerId)
    {
        if (slide == null || triggerId == null) return [];
        try { _ = ResolveTriggerElseTarget(slide, triggerId); return SlideJumpChoices(slide.PartName); }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return []; }
    }

    public bool CanSetTriggerElse(StorySlide? slide, string? triggerId) => GetTriggerElseChoices(slide, triggerId).Count > 0;

    /// <summary>
    /// Adds an Else jump to the trigger, or changes the one it has, as one undoable change. A new branch goes just before
    /// the parent's frame, which gains Storyline's actionG; a changed branch keeps its identities.
    /// </summary>
    public StoryTriggerElseItem SetTriggerElse(StorySlide slide, string triggerId, StoryObjectJumpChoice choice)
    {
        ArgumentNullException.ThrowIfNull(slide); ArgumentNullException.ThrowIfNull(choice);
        var (target, trigger, branch) = ResolveTriggerElseTarget(slide, triggerId);
        if (!SlideJumpChoices(slide.PartName).Contains(choice)) throw new InvalidOperationException("Choose one of this slide's jump destinations.");
        var destination = Slides.Single(item => item.PartName == choice.DestinationSlidePartName);
        var subtype = choice.Kind switch { StoryPreviewClickJumpKind.Next => "next", StoryPreviewClickJumpKind.Previous => "prev", _ => "spec" };
        var xml = target.Xml; var ns = target.List.Name.Namespace;
        string elseId, elseVersion; var patches = new List<TextPatch>();
        if (branch != null)
        {
            elseId = A(branch, "g"); elseVersion = A(branch, "verG");
            var span = xml.Spans[xml.Index(branch)];
            patches.Add(new TextPatch(span.Start, span.End - span.Start, ElseBranchXml(ns, elseId, elseVersion, subtype, choice.Kind == StoryPreviewClickJumpKind.Slide ? destination.Id : null)));
        }
        else
        {
            var ids = NewReservedIdentities(3); elseId = ids[0]; elseVersion = ids[1];
            var frame = Child(trigger, "data")!.Elements().Last();
            if (frame.Name.LocalName != "frame" || !xml.RawElement(frame).StartsWith("<frame", StringComparison.Ordinal))
                throw new NotSupportedException("The trigger's frame cannot be rewritten safely.");
            // Round 76: a frame Storyline has saved may already carry its actionG; that identity is kept.
            var actionId = A(frame, "actionG") is { Length: > 0 } existing ? existing : ids[2];
            var span = xml.Spans[xml.Index(frame)];
            patches.Add(new TextPatch(span.Start, span.End - span.Start,
                ElseBranchXml(ns, elseId, elseVersion, subtype, choice.Kind == StoryPreviewClickJumpKind.Slide ? destination.Id : null)
                + $"<frame actionG=\"{actionId}\" restore=\"true\" />"));
        }
        var text = LexicalXml.Apply(xml.Text, patches);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
        return GetTriggerElse(Slides.Single(item => item.PartName == target.Part.Name), triggerId)
            ?? throw new InvalidOperationException("The Else branch could not be read back.");
    }

    public bool CanDeleteTriggerElse(StorySlide? slide, string? triggerId) => GetTriggerElse(slide, triggerId) != null;

    /// <summary>Removes the trigger's Else branch and the frame's actionG, as one undoable change.</summary>
    public void DeleteTriggerElse(StorySlide slide, string triggerId)
    {
        ArgumentNullException.ThrowIfNull(slide);
        var (target, trigger, branch) = ResolveTriggerElseTarget(slide, triggerId);
        if (branch == null) throw new InvalidOperationException("This trigger has no Else branch.");
        var xml = target.Xml; var frame = Child(trigger, "data")!.Elements().Last();
        var start = xml.Spans[xml.Index(branch)].Start; var end = xml.Spans[xml.Index(frame)].End;
        var text = LexicalXml.Apply(xml.Text, [new TextPatch(start, end - start, "<frame restore=\"true\" />")]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }

    private static string ElseBranchXml(XNamespace ns, string id, string versionId, string subtype, string? jumpG)
    {
        XElement E(string localName, params object?[] content) => new(ns + localName, content);
        var children = NativeTriggerDataChildren.Select(child => child switch
        {
            "slide" => jumpG == null ? E("slide", new XAttribute("showNav", "false")) : E("slide", new XAttribute("jumpG", jumpG), new XAttribute("showNav", "false")),
            "scene" => E("scene"),
            "other" => SetAttribute(NativeTriggerDataDefault(ns, child), "boolVal", "True"),
            _ => NativeTriggerDataDefault(ns, child)
        }).ToArray();
        var node = E("elseTrigger", new XAttribute("g", id), new XAttribute("verG", versionId), new XAttribute("name", ""), new XAttribute("type", "user"),
            new XAttribute("edit", "all"), new XAttribute("group", "none"),
            E("data", new XAttribute("enabled", "true"), new XAttribute("event", "OnStart"), new XAttribute("action", "jumpToSlide"),
                new XAttribute("actSubType", subtype), children), E("condLst"));
        // The parent already declares the namespace; the fragment must not repeat it.
        var text = node.ToString(SaveOptions.DisableFormatting);
        return ns == XNamespace.None ? text : text.Replace($" xmlns=\"{ns.NamespaceName}\"", "", StringComparison.Ordinal);

        static XElement SetAttribute(XElement element, string name, string value) { element.SetAttributeValue(name, value); return element; }
    }

    // Fresh identities that occur nowhere in the package's XML.
    private string[] NewReservedIdentities(int count)
    {
        var reserved = _entrySizes.Keys.Where(IsXmlPart).SelectMany(name =>
        {
            var root = StructuralXmlFor(GetPart(name)).Document.Root!;
            return root.DescendantsAndSelf().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).Select(attribute => attribute.Value)
                .Concat(root.DescendantNodes().OfType<XText>().Select(text => text.Value));
        }).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = new string[count];
        for (var index = 0; index < count; index++) { string id; do { id = Guid.NewGuid().ToString(); } while (!reserved.Add(id)); result[index] = id; }
        return result;
    }
}
