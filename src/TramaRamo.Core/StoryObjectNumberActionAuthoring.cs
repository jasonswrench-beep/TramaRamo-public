using System.Globalization;
using System.Xml.Linq;

namespace TramaRamo.Core;

/// <summary>One closed Number click action on an object, as the editor lists it (round 39).</summary>
public sealed record StoryObjectNumberActionItem(string TriggerId, string VariableName, StoryNumberOperation Operation, double Literal, int Order,
    bool? BooleanValue = null, string? SourceVariableName = null, StoryPreviewClickJumpKind? JumpKind = null, string? JumpDestination = null, string? LayerName = null, bool HidesLayer = false, string? StateTargetName = null, string? StateName = null, string? LayerId = null)
{
    // Round 41: a True/False Set is listed too (BooleanValue set; Operation is Assign and Literal unused).
    // Round 44: so is a Text copy (SourceVariableName set).
    // Round 45: so is a Jump to slide (JumpKind set; VariableName empty).
    // Round 49: so is a Show layer (LayerName set; VariableName empty).
    public bool IsNumber => BooleanValue == null && SourceVariableName == null && JumpKind == null && LayerName == null && StateName == null;
    // Round 51: Number, True/False and Text copy actions can be edited in place.
    // Round 57: so can a jump, a Show layer and a Change state. Round 72: so can a Hide layer (which layer it hides).
    public bool IsEditable => IsNumber || BooleanValue != null || SourceVariableName != null || JumpKind != null || LayerName != null || StateName != null;
    // Round 50: a Hide layer (HidesLayer) hides the layer its object is on.
    // Round 52: so is a Change state (StateTargetName and StateName set).
    public string Display => StateName is { } state ? $"Change {StateTargetName} to {state}" : LayerName is { } layer ? $"{(HidesLayer ? "Hide" : "Show")} layer {layer}" : JumpKind is { } jump ? StoryObjectJumpChoice.Describe(jump, JumpDestination ?? "") : SourceVariableName is { } source ? $"Set {VariableName} to the value of {source}" : BooleanValue is { } value ? $"Set {VariableName} to {(value ? "True" : "False")}" : Operation switch
    {
        StoryNumberOperation.Add => $"Add {Literal.ToString("R", CultureInfo.InvariantCulture)} to {VariableName}",
        StoryNumberOperation.Subtract => $"Subtract {Literal.ToString("R", CultureInfo.InvariantCulture)} from {VariableName}",
        _ => $"Set {VariableName} to {Literal.ToString("R", CultureInfo.InvariantCulture)}"
    };
    public override string ToString() => Display;
}

/// <summary>
/// One stored state of an object on the same slide that a Change state click action can set (round 52). Round 81:
/// Storyline stores the target's object id (<c>TargetObjectId</c>) and the state's name; <c>StateId</c> is the state
/// element's own id, used only to tell choices apart.
/// </summary>
public sealed record StoryObjectStateChoice(string TargetObjectId, string TargetName, string StateId, string StateName)
{
    public string Display => $"Change {TargetName} to {StateName}";
    public override string ToString() => Display;
}

/// <summary>One regular layer of the object's slide that a Show layer click action can show (round 49).</summary>
/// <summary>One layer a Hide layer click action can hide (round 72): the object's own layer ("this layer") or a named one.</summary>
public sealed record StoryObjectHideLayerChoice(string LayerId, string LayerName, bool IsOwnLayer)
{
    public string Display => IsOwnLayer ? $"Hide this layer ({LayerName})" : $"Hide layer {LayerName}";
    public override string ToString() => Display;
}

public sealed record StoryObjectLayerChoice(string LayerId, string LayerName)
{
    public string Display => $"Show layer {LayerName}";
    public override string ToString() => Display;
}

/// <summary>One destination a Jump to slide click action can take (round 45).</summary>
public sealed record StoryObjectJumpChoice(StoryPreviewClickJumpKind Kind, string DestinationSlidePartName, string DestinationSlideName)
{
    public string Display => Describe(Kind, DestinationSlideName);
    public override string ToString() => Display;
    internal static string Describe(StoryPreviewClickJumpKind kind, string name) => kind switch
    {
        StoryPreviewClickJumpKind.Next => $"Jump to next slide ({name})",
        StoryPreviewClickJumpKind.Previous => $"Jump to previous slide ({name})",
        _ => $"Jump to slide {name}"
    };
}

public sealed partial class StoryProject
{
    /// <summary>
    /// Whether <see cref="CreateObjectNumberAction"/> can add a click action to this object: a uniquely owned, top-level,
    /// non-inherited, non-container object of a base slide with exactly one trigger list, on a project with at least one
    /// user Number variable the preview maps.
    /// </summary>
    public bool CanCreateObjectNumberAction(StoryObject? target)
    {
        if (target == null) return false;
        try { _ = ResolveObjectTriggerTarget(target); return ClosedStoredVariables(IsNumberVariableType).Count > 0; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    /// <summary>The user Number variables a click action can adjust, by name (round 38).</summary>
    public IReadOnlyList<string> GetObjectNumberActionVariables() =>
        ClosedStoredVariables(IsNumberVariableType).Values.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary>
    /// Adds one "Adjust variable when the user clicks" trigger to a top-level base-slide object: Add, Subtract or Set a
    /// user Number variable to a finite literal. It is written in Storyline 360's native spelling, exactly the closed form
    /// the preview runs (<see cref="GetPreviewObjectNumberAddCandidates"/>), appended after the object's existing triggers,
    /// as one undoable change. Returns the new trigger's id. Not yet round-tripped through Storyline (Storyline use is paused).
    /// </summary>
    public string CreateObjectNumberAction(StoryObject target, string variableName, StoryNumberOperation operation, double literal)
    {
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(variableName);
        if (!Enum.IsDefined(operation)) throw new ArgumentOutOfRangeException(nameof(operation));
        if (!double.IsFinite(literal)) throw new ArgumentOutOfRangeException(nameof(literal), "Choose a finite number.");
        var variable = ClosedStoredVariables(IsNumberVariableType).Where(pair => pair.Value.Equals(variableName, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (variable.Length != 1) throw new InvalidOperationException("Choose one user Number variable.");
        return CreateObjectVariableAction(target, variable[0].Key, StoryNumberOperations.Token(operation), literal.ToString("R", CultureInfo.InvariantCulture), "False");
    }

    /// <summary>Whether <see cref="CreateObjectBooleanAction"/> can add a click action to this object (round 41).</summary>
    public bool CanCreateObjectBooleanAction(StoryObject? target)
    {
        if (target == null) return false;
        try { _ = ResolveObjectTriggerTarget(target); return ClosedStoredVariables(IsBooleanVariableType).Count > 0; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    /// <summary>The user True/False variables a click action can set, by name (round 41).</summary>
    public IReadOnlyList<string> GetObjectBooleanActionVariables() =>
        ClosedStoredVariables(IsBooleanVariableType).Values.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary>
    /// Adds one "Set a True/False variable when the user clicks" trigger (round 41), in the form all 58 corpus True/False
    /// actions use (op ass, the value in boolVal, dblVal 0), as one undoable change. Returns the new trigger id.
    /// </summary>
    public string CreateObjectBooleanAction(StoryObject target, string variableName, bool value)
    {
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(variableName);
        var variable = ClosedStoredVariables(IsBooleanVariableType).Where(pair => pair.Value.Equals(variableName, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (variable.Length != 1) throw new InvalidOperationException("Choose one user True/False variable.");
        return CreateObjectVariableAction(target, variable[0].Key, "ass", "0", value ? "True" : "False");
    }

    /// <summary>Whether <see cref="CreateObjectTextCopyAction"/> can add a click action to this object (round 44).</summary>
    public bool CanCreateObjectTextCopyAction(StoryObject? target)
    {
        if (target == null) return false;
        try { _ = ResolveObjectTriggerTarget(target); return ClosedStoredVariables(IsTextVariableType).Count > 1; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    /// <summary>The user Text variables a Text copy click action can set or read, by name (round 44).</summary>
    public IReadOnlyList<string> GetObjectTextActionVariables() =>
        ClosedStoredVariables(IsTextVariableType).Values.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary>
    /// Adds one "Set a Text variable to another Text variable's value when the user clicks" trigger (round 44), in the form
    /// all 66 corpus Text copies use (op ass, useVar true, the source in var1G, dblVal 0, boolVal False), as one undoable
    /// change. Returns the new trigger id. A fixed-text Set is not offered: no corpus record shows its spelling.
    /// </summary>
    public string CreateObjectTextCopyAction(StoryObject target, string variableName, string sourceVariableName)
    {
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(variableName); ArgumentNullException.ThrowIfNull(sourceVariableName);
        var texts = ClosedStoredVariables(IsTextVariableType);
        var variable = texts.Where(pair => pair.Value.Equals(variableName, StringComparison.OrdinalIgnoreCase)).ToArray();
        var source = texts.Where(pair => pair.Value.Equals(sourceVariableName, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (variable.Length != 1 || source.Length != 1) throw new InvalidOperationException("Choose two user Text variables.");
        if (variable[0].Key.Equals(source[0].Key, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Choose a different Text variable to copy from.");
        return CreateObjectVariableAction(target, variable[0].Key, "ass", "0", "False", source[0].Key);
    }

    /// <summary>
    /// Where a Jump to slide click action on this object can go (round 45): the next and previous slides of its regular
    /// scene when they exist, then every other uniquely identified slide of a regular scene. Empty when the object cannot
    /// take click actions or already has a listed jump (Storyline runs nothing after a jump).
    /// </summary>
    public IReadOnlyList<StoryObjectJumpChoice> GetObjectJumpChoices(StoryObject? target) => GetObjectJumpChoices(target, null);

    /// <summary>As <see cref="GetObjectJumpChoices(StoryObject?)"/>, but the given listed jump does not block the list (for editing it).</summary>
    public IReadOnlyList<StoryObjectJumpChoice> GetObjectJumpChoices(StoryObject? target, string? replacingTriggerId)
    {
        if (target == null) return [];
        try { _ = ResolveObjectTriggerTarget(target); }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return []; }
        if (GetObjectNumberActions(target).Any(item => item.JumpKind != null && !item.TriggerId.Equals(replacingTriggerId ?? "", StringComparison.OrdinalIgnoreCase))) return [];
        return SlideJumpChoices(target.PartName);
    }

    // The jump destinations from one slide part: next and previous in its scene, then every other uniquely identified
    // regular slide (round 45; shared with Else branches in round 72).
    private IReadOnlyList<StoryObjectJumpChoice> SlideJumpChoices(string partName)
    {
        var regular = Scenes.Where(scene => !scene.IsQuestionBank && scene.Id != "unassigned").ToArray();
        var slides = regular.SelectMany(scene => scene.Slides).ToArray();
        var result = new List<StoryObjectJumpChoice>();
        var own = regular.Where(scene => scene.Slides.Any(slide => slide.PartName == partName)).ToArray();
        if (own.Length == 1)
        {
            var list = own[0].Slides.ToList(); var index = list.FindIndex(slide => slide.PartName == partName);
            if (index + 1 < list.Count) result.Add(new StoryObjectJumpChoice(StoryPreviewClickJumpKind.Next, list[index + 1].PartName, list[index + 1].Name));
            if (index > 0) result.Add(new StoryObjectJumpChoice(StoryPreviewClickJumpKind.Previous, list[index - 1].PartName, list[index - 1].Name));
        }
        foreach (var slide in slides)
            if (slide.PartName != partName && Guid.TryParseExact(slide.Id, "D", out var parsed) && parsed != Guid.Empty
                && slides.Count(other => other.Id.Equals(slide.Id, StringComparison.OrdinalIgnoreCase)) == 1)
                result.Add(new StoryObjectJumpChoice(StoryPreviewClickJumpKind.Slide, slide.PartName, slide.Name));
        return result.AsReadOnly();
    }

    /// <summary>
    /// The regular (non-feedback) layers of the object's slide that a Show layer click action can show (round 49), in
    /// layer order, leaving out layers this object already shows. Empty when the object cannot take click actions.
    /// </summary>
    public IReadOnlyList<StoryObjectLayerChoice> GetObjectLayerChoices(StoryObject? target) => GetObjectLayerChoices(target, null);

    /// <summary>As <see cref="GetObjectLayerChoices(StoryObject?)"/>, but the layer the given listed action shows stays offered (for editing it).</summary>
    public IReadOnlyList<StoryObjectLayerChoice> GetObjectLayerChoices(StoryObject? target, string? replacingTriggerId)
    {
        if (target == null) return [];
        try { _ = ResolveObjectTriggerTarget(target); }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return []; }
        var shown = GetObjectNumberActions(target).Where(item => item.LayerName != null && !item.TriggerId.Equals(replacingTriggerId ?? "", StringComparison.OrdinalIgnoreCase))
            .Select(item => item.TriggerId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var shownLayers = GetPreviewObjectClickLayerIds(target, shown);
        return GetPreviewLayers().Where(layer => layer.SlidePartName == target.PartName && !layer.IsQuizFeedback && !shownLayers.Contains(layer.LayerId)
                && !layer.LayerId.Equals(target.LayerId, StringComparison.OrdinalIgnoreCase))
            .Select(layer => new StoryObjectLayerChoice(layer.LayerId, layer.LayerName)).ToArray();
    }

    /// <summary>
    /// The stored states a Change state click action on this object can set (round 52): each uniquely named state of a
    /// uniquely identified, non-inherited object on the same slide (base or layer, the object itself included) that the
    /// editor model also lists, in object order, leaving out object-and-state pairs this object's listed actions already
    /// set. Round 81: any state element kind counts (a character's states are charState elements).
    /// </summary>
    public IReadOnlyList<StoryObjectStateChoice> GetObjectStateChoices(StoryObject? target) => GetObjectStateChoices(target, null);

    /// <summary>As <see cref="GetObjectStateChoices(StoryObject?)"/>, but the state the given listed action sets stays offered (for editing it).</summary>
    public IReadOnlyList<StoryObjectStateChoice> GetObjectStateChoices(StoryObject? target, string? replacingTriggerId)
    {
        if (target == null) return [];
        XElement root;
        try { root = ResolveObjectTriggerTarget(target).Xml.Document.Root!; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return []; }
        var slide = Slides.Single(item => item.PartName == target.PartName);
        var models = slide.Objects.Concat(slide.Layers.SelectMany(layer => layer.Objects)).Where(item => !item.IsInherited).ToArray();
        var existing = GetObjectNumberActions(target).Where(item => item.StateName != null && !item.TriggerId.Equals(replacingTriggerId ?? "", StringComparison.OrdinalIgnoreCase))
            .Select(item => item.TriggerId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var (_, _, list) = ResolveObjectTriggerTarget(target);
        var used = list.Elements().Where(trigger => existing.Contains(A(trigger, "g"))).SelectMany(trigger => trigger.Descendants())
            .Where(element => element.Name.LocalName == "shape").Select(element => A(element, "setStateG").ToLowerInvariant() + "\0" + A(element, "setStateName"))
            .ToHashSet(StringComparer.Ordinal);
        var result = new List<StoryObjectStateChoice>();
        foreach (var model in models.Where(item => item.StateNames.Count > 0 || item.InitialState is "Hidden" or "Disabled"))
        {
            if (!Guid.TryParseExact(model.Id, "D", out var parsed) || parsed == Guid.Empty || models.Count(other => other.Id.Equals(model.Id, StringComparison.OrdinalIgnoreCase)) != 1) continue;
            // Round 81: an object without stored states that starts Hidden or Disabled can be set to its built-in Normal state.
            if (model.StateNames.Count == 0)
            {
                if (IsStatelessStateTarget(root, model.Id) && !used.Contains(model.Id.ToLowerInvariant() + "\0Normal"))
                    result.Add(new StoryObjectStateChoice(model.Id, model.Name, "", "Normal"));
                continue;
            }
            foreach (var name in model.StateNames.Where(name => name.Length > 0).Distinct(StringComparer.Ordinal))
            {
                if (used.Contains(model.Id.ToLowerInvariant() + "\0" + name) || !model.StateNames.Contains(name, StringComparer.Ordinal)) continue;
                var state = FindStateTarget(root, model.Id, name);
                if (state == null) continue;
                result.Add(new StoryObjectStateChoice(model.Id, model.Name, A(state, "g"), name));
            }
        }
        return result.AsReadOnly();
    }

    /// <summary>Whether <see cref="CreateObjectStateChangeAction"/> can add a click action to this object (round 52).</summary>
    public bool CanCreateObjectStateChangeAction(StoryObject? target) => GetObjectStateChoices(target).Count > 0;

    /// <summary>
    /// Adds one "Change state when the user clicks" trigger (round 52) in the form all 40 multiple_dots Change state
    /// triggers use (changeShapeState, actSubType next, shape/@setStateG naming the target object and @setStateName the
    /// state; round 81 corrected setStateG, which round 52 set to the state element's id), appended after the object's
    /// triggers, as one undoable change. Returns its id.
    /// </summary>
    public string CreateObjectStateChangeAction(StoryObject target, StoryObjectStateChoice choice)
    {
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(choice);
        if (!GetObjectStateChoices(target).Contains(choice)) throw new InvalidOperationException("Choose one stored state of an object on this slide.");
        return AppendObjectClickTrigger(target, "changeShapeState", "next", null, null, null, null, (choice.TargetObjectId, choice.StateName));
    }

    /// <summary>Whether <see cref="CreateObjectShowLayerAction"/> can add a click action to this object (round 49).</summary>
    public bool CanCreateObjectShowLayerAction(StoryObject? target) => GetObjectLayerChoices(target).Count > 0;

    /// <summary>
    /// Adds one "Show layer when the user clicks" trigger (round 49) in the form 72 corpus click Show layer triggers use
    /// (showSubSlide, actSubType next, the layer's id in sldLayer/@showG), appended after the object's triggers, as one
    /// undoable change. Returns its id. The preview runs a Show after the object's variable actions.
    /// </summary>
    public string CreateObjectShowLayerAction(StoryObject target, StoryObjectLayerChoice choice)
    {
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(choice);
        if (!GetObjectLayerChoices(target).Contains(choice)) throw new InvalidOperationException("Choose one layer of the selected object's slide.");
        return AppendObjectClickTrigger(target, "showSubSlide", "next", null, null, choice.LayerId);
    }

    /// <summary>
    /// The layers a Hide layer click action of this object can hide (round 72): its own layer first ("this layer", when the
    /// object is on a layer), then the slide's other regular layers in layer order, leaving out layers the object's other
    /// listed Hide layer actions already hide. Empty when the object cannot take click actions.
    /// </summary>
    public IReadOnlyList<StoryObjectHideLayerChoice> GetObjectHideLayerChoices(StoryObject? target, string? replacingTriggerId = null)
    {
        if (target == null) return [];
        try { _ = ResolveObjectTriggerTarget(target); }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return []; }
        var hidden = GetObjectNumberActions(target).Where(item => item.HidesLayer && item.LayerId != null
                && !item.TriggerId.Equals(replacingTriggerId ?? "", StringComparison.OrdinalIgnoreCase))
            .Select(item => item.LayerId!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var layers = GetPreviewLayers().Where(layer => layer.SlidePartName == target.PartName && !layer.IsQuizFeedback && !hidden.Contains(layer.LayerId)).ToArray();
        var own = layers.Where(layer => layer.LayerId.Equals(target.LayerId, StringComparison.OrdinalIgnoreCase))
            .Select(layer => new StoryObjectHideLayerChoice(layer.LayerId, layer.LayerName, true));
        var others = layers.Where(layer => !layer.LayerId.Equals(target.LayerId, StringComparison.OrdinalIgnoreCase))
            .Select(layer => new StoryObjectHideLayerChoice(layer.LayerId, layer.LayerName, false));
        return own.Concat(others).ToArray();
    }

    /// <summary>
    /// Whether <see cref="CreateObjectHideLayerAction(StoryObject, StoryObjectHideLayerChoice)"/> can add a click action to
    /// this object: some layer of its slide is not hidden by it yet (round 50 for its own layer; round 72 for named layers).
    /// </summary>
    public bool CanCreateObjectHideLayerAction(StoryObject? target) => GetObjectHideLayerChoices(target).Count > 0;

    /// <summary>
    /// Adds one "Hide this layer when the user clicks" trigger to an object on a regular layer (round 50), in the form 326
    /// corpus click Hide layer triggers use (hideSubSlide, actSubType me, the layer's own id in sldLayer/@hideG), appended
    /// after the object's triggers, as one undoable change. Returns its id.
    /// </summary>
    public string CreateObjectHideLayerAction(StoryObject target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var own = GetObjectHideLayerChoices(target).FirstOrDefault(choice => choice.IsOwnLayer)
            ?? throw new InvalidOperationException("Choose an object on a layer that does not already hide it.");
        return CreateObjectHideLayerAction(target, own);
    }

    /// <summary>
    /// Adds one Hide layer click trigger (round 72): the object's own layer is written as Storyline's "this layer" (actSubType
    /// me), any other layer of the slide as Storyline's named form (actSubType spec, round 72 capture), both with the
    /// layer's id in sldLayer/@hideG, as one undoable change. Returns its id.
    /// </summary>
    public string CreateObjectHideLayerAction(StoryObject target, StoryObjectHideLayerChoice choice)
    {
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(choice);
        if (!GetObjectHideLayerChoices(target).Contains(choice)) throw new InvalidOperationException("Choose one layer of the selected object's slide that it does not already hide.");
        return AppendObjectClickTrigger(target, "hideSubSlide", choice.IsOwnLayer ? "me" : "spec", null, null, null, choice.LayerId);
    }

    /// <summary>Changes which layer one listed Hide layer click action hides (round 72): only actSubType and sldLayer/@hideG.</summary>
    public void UpdateObjectHideLayerAction(StoryObject target, string triggerId, StoryObjectHideLayerChoice choice)
    {
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(triggerId); ArgumentNullException.ThrowIfNull(choice);
        if (GetObjectNumberActions(target).All(item => !item.TriggerId.Equals(triggerId, StringComparison.OrdinalIgnoreCase) || !item.HidesLayer))
            throw new InvalidOperationException("Choose one Hide layer click action of the selected object.");
        if (!GetObjectHideLayerChoices(target, triggerId).Contains(choice)) throw new InvalidOperationException("Choose one layer of the selected object's slide.");
        var (part, xml, list) = ResolveObjectTriggerTarget(target);
        var trigger = list.Elements().Single(element => A(element, "g").Equals(triggerId, StringComparison.OrdinalIgnoreCase));
        var data = trigger.Elements().Single(element => element.Name.LocalName == "data");
        var layer = data.Elements().Single(element => element.Name.LocalName == "sldLayer");
        var patches = new List<TextPatch> { xml.Attribute(data, "actSubType", choice.IsOwnLayer ? "me" : "spec") };
        patches.Add(layer.Attribute("hideG") != null ? xml.Attribute(layer, "hideG", choice.LayerId) : xml.AddUnqualifiedAttribute(layer, "hideG", choice.LayerId));
        var text = LexicalXml.Apply(xml.Text, patches);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [part.Name] = part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }

    /// <summary>
    /// Changes one listed Jump to slide click action's destination in place (round 57): the data's actSubType and the slide
    /// element (jumpG only for a named slide), as one undoable change; its id and position stay.
    /// </summary>
    public void UpdateObjectJumpAction(StoryObject target, string triggerId, StoryObjectJumpChoice choice)
    {
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(triggerId); ArgumentNullException.ThrowIfNull(choice);
        if (GetObjectNumberActions(target).All(item => !item.TriggerId.Equals(triggerId, StringComparison.OrdinalIgnoreCase) || item.JumpKind == null))
            throw new InvalidOperationException("Choose one Jump to slide click action of the selected object.");
        if (!GetObjectJumpChoices(target, triggerId).Contains(choice)) throw new InvalidOperationException("Choose one of the selected object's jump destinations.");
        var destination = Slides.Single(slide => slide.PartName == choice.DestinationSlidePartName);
        var subtype = choice.Kind switch { StoryPreviewClickJumpKind.Next => "next", StoryPreviewClickJumpKind.Previous => "prev", _ => "spec" };
        var (part, xml, list) = ResolveObjectTriggerTarget(target);
        var trigger = list.Elements().Single(element => A(element, "g").Equals(triggerId, StringComparison.OrdinalIgnoreCase));
        var data = trigger.Elements().Single(element => element.Name.LocalName == "data");
        var slide = data.Elements().Single(element => element.Name.LocalName == "slide");
        if (slide.Name.Namespace != list.Name.Namespace || !xml.RawElement(slide).StartsWith("<slide", StringComparison.Ordinal))
            throw new NotSupportedException("The jump's slide element cannot be rewritten safely.");
        var span = xml.Spans[xml.Index(slide)];
        var replacement = choice.Kind == StoryPreviewClickJumpKind.Slide ? $"<slide jumpG=\"{destination.Id}\" showNav=\"false\" />" : "<slide showNav=\"false\" />";
        var text = LexicalXml.Apply(xml.Text, [xml.Attribute(data, "actSubType", subtype), new TextPatch(span.Start, span.End - span.Start, replacement)]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [part.Name] = part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }

    /// <summary>Changes the layer one listed Show layer click action shows (round 57): only sldLayer/@showG.</summary>
    public void UpdateObjectShowLayerAction(StoryObject target, string triggerId, StoryObjectLayerChoice choice)
    {
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(triggerId); ArgumentNullException.ThrowIfNull(choice);
        if (GetObjectNumberActions(target).All(item => !item.TriggerId.Equals(triggerId, StringComparison.OrdinalIgnoreCase) || item.LayerName == null || item.HidesLayer))
            throw new InvalidOperationException("Choose one Show layer click action of the selected object.");
        if (!GetObjectLayerChoices(target, triggerId).Contains(choice)) throw new InvalidOperationException("Choose one layer of the selected object's slide.");
        PatchTriggerElement(target, triggerId, "sldLayer", ("showG", choice.LayerId));
    }

    /// <summary>Changes the object and state one listed Change state click action sets (round 57): only setStateG and setStateName.</summary>
    public void UpdateObjectStateChangeAction(StoryObject target, string triggerId, StoryObjectStateChoice choice)
    {
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(triggerId); ArgumentNullException.ThrowIfNull(choice);
        if (GetObjectNumberActions(target).All(item => !item.TriggerId.Equals(triggerId, StringComparison.OrdinalIgnoreCase) || item.StateName == null))
            throw new InvalidOperationException("Choose one Change state click action of the selected object.");
        if (!GetObjectStateChoices(target, triggerId).Contains(choice)) throw new InvalidOperationException("Choose one stored state of an object on this slide.");
        PatchTriggerElement(target, triggerId, "shape", ("setStateG", choice.TargetObjectId), ("setStateName", choice.StateName));
    }

    private void PatchTriggerElement(StoryObject target, string triggerId, string elementName, params (string Name, string Value)[] values)
    {
        var (part, xml, list) = ResolveObjectTriggerTarget(target);
        var trigger = list.Elements().Single(element => A(element, "g").Equals(triggerId, StringComparison.OrdinalIgnoreCase));
        var element = trigger.Elements().Single(item => item.Name.LocalName == "data").Elements().Single(item => item.Name.LocalName == elementName);
        var text = LexicalXml.Apply(xml.Text, values.Select(value => xml.Attribute(element, value.Name, value.Value)).ToArray());
        ApplyPackageChanges(new Dictionary<string, byte[]> { [part.Name] = part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }

    // The layer ids these listed Show triggers of the object name.
    private HashSet<string> GetPreviewObjectClickLayerIds(StoryObject target, HashSet<string> triggerIds)
    {
        var (_, _, list) = ResolveObjectTriggerTarget(target);
        return list.Elements().Where(trigger => triggerIds.Contains(A(trigger, "g")))
            .SelectMany(trigger => trigger.Descendants().Where(element => element.Name.LocalName == "sldLayer").Select(element => A(element, "showG")))
            .Where(id => id.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Whether <see cref="CreateObjectJumpAction"/> can add a click action to this object (round 45).</summary>
    public bool CanCreateObjectJumpAction(StoryObject? target) => GetObjectJumpChoices(target).Count > 0;

    /// <summary>
    /// Adds one "Jump to slide when the user clicks" trigger (round 45) in Storyline's native trigger shape (the form of
    /// the timeline-end jump factory, on OnClick, with copiedG like the variable actions): actSubType next or prev, or spec
    /// with the destination's id in jumpG. Appended after the object's triggers, as one undoable change. Returns its id.
    /// </summary>
    public string CreateObjectJumpAction(StoryObject target, StoryObjectJumpChoice choice)
    {
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(choice);
        if (!GetObjectJumpChoices(target).Contains(choice)) throw new InvalidOperationException("Choose one of the selected object's jump destinations.");
        var destination = Slides.Single(slide => slide.PartName == choice.DestinationSlidePartName);
        var subtype = choice.Kind switch { StoryPreviewClickJumpKind.Next => "next", StoryPreviewClickJumpKind.Previous => "prev", _ => "spec" };
        return AppendObjectClickTrigger(target, "jumpToSlide", subtype, choice.Kind == StoryPreviewClickJumpKind.Slide ? destination.Id : null, null);
    }

    private string CreateObjectVariableAction(StoryObject target, string variableId, string op, string dblVal, string boolVal, string? sourceId = null) =>
        AppendObjectClickTrigger(target, "adjustVar", "next", null, VariableOperand(variableId, op, dblVal, boolVal, sourceId));

    // The operand as corpus records write it (battleship's replay button), attribute order included.
    private static Func<XNamespace, XElement> VariableOperand(string variableId, string op, string dblVal, string boolVal, string? sourceId = null) =>
        ns => new XElement(ns + "other", new XAttribute("open", ""), new XAttribute("email", ""), new XAttribute("js", ""),
            new XAttribute("varG", variableId), sourceId == null ? null : new XAttribute("var1G", sourceId),
            new XAttribute("op", op), new XAttribute("varVal1", ""), new XAttribute("useVar", sourceId == null ? "false" : "true"),
            new XAttribute("dblVal", dblVal), new XAttribute("boolVal", boolVal),
            new XAttribute("time", "PT0S"), new XAttribute("cuePoint", "0"));

    private string AppendObjectClickTrigger(StoryObject target, string action, string subtype, string? jumpG, Func<XNamespace, XElement>? operand, string? showLayerId = null, string? hideLayerId = null, (string Id, string Name)? setState = null) =>
        AppendNativeTrigger(ResolveObjectTriggerTarget(target), "OnClick", target.Id, action, subtype, jumpG, operand, showLayerId, hideLayerId, setState);

    // Round 53: one native trigger appended to a resolved trigger list, for an object click (copiedG = the object) or a slide event.
    private string AppendNativeTrigger((PartDocument Part, LexicalXml Xml, XElement List) owner, string eventName, string? copiedG, string action, string subtype, string? jumpG,
        Func<XNamespace, XElement>? operand, string? showLayerId = null, string? hideLayerId = null, (string Id, string Name)? setState = null)
    {
        var (part, xml, list) = owner;
        if (list.Elements().Count() >= 64) throw new NotSupportedException("This closed trigger factory is limited to 64 actions per trigger list.");

        var reserved = _entrySizes.Keys.Where(IsXmlPart).SelectMany(name =>
        {
            var root = StructuralXmlFor(GetPart(name)).Document.Root!;
            return root.DescendantsAndSelf().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).Select(attribute => attribute.Value)
                .Concat(root.DescendantNodes().OfType<XText>().Select(text => text.Value));
        }).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string id; do { id = Guid.NewGuid().ToString(); } while (!reserved.Add(id));
        string versionId; do { versionId = Guid.NewGuid().ToString(); } while (!reserved.Add(versionId));

        var ns = list.Name.Namespace;
        XElement E(string localName, params object?[] content) => new(ns + localName, content);
        var dataChildren = NativeTriggerDataChildren.Select(child => child switch
        {
            "slide" => jumpG == null ? E("slide", new XAttribute("showNav", "false")) : E("slide", new XAttribute("jumpG", jumpG), new XAttribute("showNav", "false")),
            "other" => operand?.Invoke(ns) ?? NativeTriggerDataDefault(ns, child),
            "sldLayer" when showLayerId != null => E("sldLayer", new XAttribute("showG", showLayerId)),
            "sldLayer" when hideLayerId != null => E("sldLayer", new XAttribute("hideG", hideLayerId)),
            "shape" when setState is { } state => E("shape", new XAttribute("setStateG", state.Id), new XAttribute("setStateName", state.Name),
                new XAttribute("stateInclude", "all"), new XAttribute("statesNot", "are"), new XAttribute("stateName", ""), E("stateLst"), E("dropLst"), E("hoverLst")),
            _ => NativeTriggerDataDefault(ns, child)
        }).ToArray();
        var node = E("trig", new XAttribute("g", id), new XAttribute("verG", versionId), new XAttribute("name", ""), new XAttribute("type", "user"),
            new XAttribute("edit", "all"), new XAttribute("group", "none"), copiedG == null ? null : new XAttribute("copiedG", copiedG),
            E("data", new XAttribute("enabled", "true"), new XAttribute("event", eventName), new XAttribute("action", action),
                new XAttribute("actSubType", subtype), dataChildren), E("condLst"));
        var text = LexicalXml.Apply(xml.Text, [xml.AppendChild(list, node.ToString(SaveOptions.DisableFormatting))]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [part.Name] = part.Encode(text) }, new Dictionary<string, byte[]>(), []);
        return id;
    }

    /// <summary>
    /// The closed Number click actions stored on this object, in source order (round 39), whether or not the preview can run
    /// the object's whole click. Empty when the object cannot take click actions. Nothing changes.
    /// </summary>
    public IReadOnlyList<StoryObjectNumberActionItem> GetObjectNumberActions(StoryObject? target)
    {
        if (target == null) return [];
        try
        {
            var (_, xml, list) = ResolveObjectTriggerTarget(target);
            var numbers = ClosedStoredVariables(IsNumberVariableType);
            var booleans = ClosedStoredVariables(IsBooleanVariableType);
            var texts = ClosedStoredVariables(IsTextVariableType);
            var slide = Slides.Single(item => item.PartName == target.PartName);
            var layers = PreviewLayerMap();
            var triggerIds = ObjectTriggerIds(xml.Document.Root!);
            var result = new List<StoryObjectNumberActionItem>(); var order = 0;
            foreach (var trigger in list.Elements())
            {
                if (TryClosedStoredNumberAction(trigger, list.Name.Namespace, triggerIds, numbers, "OnClick", out var action))
                    result.Add(new StoryObjectNumberActionItem(action.TriggerId, action.VariableName, action.Operation, action.Literal, order));
                else if (TryClosedStoredBooleanAction(trigger, list.Name.Namespace, triggerIds, booleans, "OnClick", out var flag))
                    result.Add(new StoryObjectNumberActionItem(flag.TriggerId, flag.VariableName, StoryNumberOperation.Assign, 0, order, flag.Value));
                else if (TryClosedStoredTextCopy(trigger, list.Name.Namespace, triggerIds, texts, "OnClick", out var copy))
                    result.Add(new StoryObjectNumberActionItem(copy.TriggerId, copy.TargetName, StoryNumberOperation.Assign, 0, order, null, copy.SourceName));
                else if (TryClosedClickJump(new StoredOwnerTrigger(slide, target, trigger, order, list.Name.Namespace, triggerIds), out var jump))
                    result.Add(new StoryObjectNumberActionItem(jump.TriggerId, "", StoryNumberOperation.Assign, 0, order, null, null, jump.Kind, jump.DestinationSlideName));
                else if (TryClosedLayerAction(new StoredOwnerTrigger(slide, target, trigger, order, list.Name.Namespace, triggerIds), layers, out var layerAction)
                    && !layerAction.LeftoverTarget)
                    result.Add(new StoryObjectNumberActionItem(layerAction.TriggerId, "", StoryNumberOperation.Assign, 0, order, null, null, null, null, layerAction.LayerName,
                        layerAction.Kind == StoryPreviewLayerActionKind.Hide, LayerId: layerAction.LayerId));
                else if (TryClosedStateChange(new StoredOwnerTrigger(slide, target, trigger, order, list.Name.Namespace, triggerIds), out var stateChange))
                    result.Add(new StoryObjectNumberActionItem(stateChange.TriggerId, "", StoryNumberOperation.Assign, 0, order, null, null, null, null, null, false,
                        stateChange.TargetName, stateChange.StateName));
                order++;
            }
            return result.AsReadOnly();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return []; }
    }

    /// <summary>
    /// Deletes one closed Number click action from this object, as one undoable change (round 39). Refused when the trigger
    /// is not one of <see cref="GetObjectNumberActions"/> or anything else in the slide refers to its id.
    /// </summary>
    public void DeleteObjectNumberAction(StoryObject target, string triggerId)
    {
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(triggerId);
        if (GetObjectNumberActions(target).All(item => !item.TriggerId.Equals(triggerId, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Choose one Number click action of the selected object.");
        var (part, xml, list) = ResolveObjectTriggerTarget(target);
        var trigger = list.Elements().Single(element => A(element, "g").Equals(triggerId, StringComparison.OrdinalIgnoreCase));
        var references = xml.Document.Root!.DescendantsAndSelf().SelectMany(element => element.Attributes())
            .Count(attribute => attribute.Value.Equals(triggerId, StringComparison.OrdinalIgnoreCase));
        if (references != 1) throw new NotSupportedException("Something else in the slide refers to this click action, so it is kept.");
        var text = LexicalXml.Apply(xml.Text, [xml.RemoveElement(trigger)]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [part.Name] = part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }

    /// <summary>
    /// Changes one closed Number click action of this object in place (round 40): its variable, operation and literal, by
    /// rewriting only the operand's varG, op and dblVal, as one undoable change. Its id, position and everything else stay.
    /// </summary>
    public void UpdateObjectNumberAction(StoryObject target, string triggerId, string variableName, StoryNumberOperation operation, double literal)
    {
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(triggerId); ArgumentNullException.ThrowIfNull(variableName);
        if (!Enum.IsDefined(operation)) throw new ArgumentOutOfRangeException(nameof(operation));
        if (!double.IsFinite(literal)) throw new ArgumentOutOfRangeException(nameof(literal), "Choose a finite number.");
        if (GetObjectNumberActions(target).All(item => !item.TriggerId.Equals(triggerId, StringComparison.OrdinalIgnoreCase) || !item.IsNumber))
            throw new InvalidOperationException("Choose one Number click action of the selected object.");
        var variable = ClosedStoredVariables(IsNumberVariableType).Where(pair => pair.Value.Equals(variableName, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (variable.Length != 1) throw new InvalidOperationException("Choose one user Number variable.");
        var (part, xml, list) = ResolveObjectTriggerTarget(target);
        var trigger = list.Elements().Single(element => A(element, "g").Equals(triggerId, StringComparison.OrdinalIgnoreCase));
        var operand = trigger.Descendants().Single(element => element.Name.LocalName == "other");
        var patches = new[]
        {
            xml.Attribute(operand, "varG", variable[0].Key),
            xml.Attribute(operand, "op", StoryNumberOperations.Token(operation)),
            xml.Attribute(operand, "dblVal", literal.ToString("R", CultureInfo.InvariantCulture))
        };
        var text = LexicalXml.Apply(xml.Text, patches);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [part.Name] = part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }

    /// <summary>
    /// Moves one listed click action of this object one place earlier or later among the object's listed click actions
    /// (round 43), by swapping the two trigger records' source text, as one undoable change. Nothing else in the trigger
    /// list moves, and both triggers keep their ids. Refused at either end of the list.
    /// </summary>
    public void MoveObjectNumberAction(StoryObject target, string triggerId, bool earlier)
    {
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(triggerId);
        var items = GetObjectNumberActions(target);
        var index = items.ToList().FindIndex(item => item.TriggerId.Equals(triggerId, StringComparison.OrdinalIgnoreCase));
        if (index < 0) throw new InvalidOperationException("Choose one click action of the selected object.");
        var other = earlier ? index - 1 : index + 1;
        if (other < 0 || other >= items.Count) throw new InvalidOperationException(earlier ? "This click action already runs first." : "This click action already runs last.");
        SwapTriggers(ResolveObjectTriggerTarget(target), items[index].TriggerId, items[other].TriggerId);
    }

    // Round 55: exchanges two triggers' source text in one list, as one undoable change (shared by click and start actions).
    private void SwapTriggers((PartDocument Part, LexicalXml Xml, XElement List) owner, string firstId, string secondId)
    {
        var (part, xml, list) = owner;
        XElement Find(string id) => list.Elements().Single(element => A(element, "g").Equals(id, StringComparison.OrdinalIgnoreCase));
        var first = Find(firstId); var second = Find(secondId);
        var a = xml.Spans[xml.Index(first)]; var b = xml.Spans[xml.Index(second)];
        var text = LexicalXml.Apply(xml.Text, [new TextPatch(a.Start, a.End - a.Start, xml.RawElement(second)), new TextPatch(b.Start, b.End - b.Start, xml.RawElement(first))]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [part.Name] = part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }

    /// <summary>
    /// Changes one True/False click action of this object in place (round 51): its variable and value, by rewriting only
    /// the operand's varG and boolVal, as one undoable change. Its id, position and everything else stay.
    /// </summary>
    public void UpdateObjectBooleanAction(StoryObject target, string triggerId, string variableName, bool value)
    {
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(triggerId); ArgumentNullException.ThrowIfNull(variableName);
        if (GetObjectNumberActions(target).All(item => !item.TriggerId.Equals(triggerId, StringComparison.OrdinalIgnoreCase) || item.BooleanValue == null))
            throw new InvalidOperationException("Choose one True/False click action of the selected object.");
        var variable = ClosedStoredVariables(IsBooleanVariableType).Where(pair => pair.Value.Equals(variableName, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (variable.Length != 1) throw new InvalidOperationException("Choose one user True/False variable.");
        PatchObjectActionOperand(target, triggerId, ("varG", variable[0].Key), ("boolVal", value ? "True" : "False"));
    }

    /// <summary>
    /// Changes one Text copy click action of this object in place (round 51): the variable it sets and the one it copies,
    /// by rewriting only the operand's varG and var1G, as one undoable change.
    /// </summary>
    public void UpdateObjectTextCopyAction(StoryObject target, string triggerId, string variableName, string sourceVariableName)
    {
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(triggerId); ArgumentNullException.ThrowIfNull(variableName); ArgumentNullException.ThrowIfNull(sourceVariableName);
        if (GetObjectNumberActions(target).All(item => !item.TriggerId.Equals(triggerId, StringComparison.OrdinalIgnoreCase) || item.SourceVariableName == null))
            throw new InvalidOperationException("Choose one Text copy click action of the selected object.");
        var texts = ClosedStoredVariables(IsTextVariableType);
        var variable = texts.Where(pair => pair.Value.Equals(variableName, StringComparison.OrdinalIgnoreCase)).ToArray();
        var source = texts.Where(pair => pair.Value.Equals(sourceVariableName, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (variable.Length != 1 || source.Length != 1) throw new InvalidOperationException("Choose two user Text variables.");
        if (variable[0].Key.Equals(source[0].Key, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Choose a different Text variable to copy from.");
        PatchObjectActionOperand(target, triggerId, ("varG", variable[0].Key), ("var1G", source[0].Key));
    }

    private void PatchObjectActionOperand(StoryObject target, string triggerId, params (string Name, string Value)[] values) =>
        PatchTriggerOperand(ResolveObjectTriggerTarget(target), triggerId, values);

    // Round 55: shared by object click and slide-start actions.
    private void PatchTriggerOperand((PartDocument Part, LexicalXml Xml, XElement List) owner, string triggerId, (string Name, string Value)[] values)
    {
        var (part, xml, list) = owner;
        var trigger = list.Elements().Single(element => A(element, "g").Equals(triggerId, StringComparison.OrdinalIgnoreCase));
        var operand = trigger.Descendants().Single(element => element.Name.LocalName == "other");
        var text = LexicalXml.Apply(xml.Text, values.Select(value => xml.Attribute(operand, value.Name, value.Value)).ToArray());
        ApplyPackageChanges(new Dictionary<string, byte[]> { [part.Name] = part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }

    // Trigger ids counted outside stateLst (state copies repeat an object's triggers; see round 31).
    private static string[] ObjectTriggerIds(XElement root) => root.Descendants()
        .Where(element => element.Name.LocalName is "trig" or "elseTrigger" && !element.Ancestors().Any(ancestor => ancestor.Name.LocalName == "stateLst"))
        .Select(element => A(element, "g")).Where(id => id.Length > 0).ToArray();

    // The object's single trigger list in the current structural XML of its base slide.
    private (PartDocument Part, LexicalXml Xml, XElement List) ResolveObjectTriggerTarget(StoryObject target)
    {
        var slide = Slides.SingleOrDefault(item => item.PartName == target.PartName) ?? throw new ArgumentException("The object is not on a slide of this project.");
        if (target.ProjectIdentity != _identity || target.IsInherited || target.IsVisualContainer
            || !Guid.TryParseExact(target.Id, "D", out var parsed) || parsed == Guid.Empty)
            throw new NotSupportedException("Click actions can be added only to a top-level object of the base slide or of a regular layer.");
        var part = GetPart(slide.PartName); var xml = StructuralXmlFor(part); var root = xml.Document.Root!;
        // Round 50: an object on a regular layer (sldLayerLst/sldLayer, not a quiz feedback layer) is owned by that layer's list.
        var owner = root;
        if (target.LayerId.Length != 0)
        {
            var layerLists = root.Elements().Where(element => element.Name.LocalName == "sldLayerLst").ToArray();
            var layers = layerLists.Length == 1 ? layerLists[0].Elements().Where(element => element.Name.LocalName == "sldLayer"
                && A(element, "g").Equals(target.LayerId, StringComparison.OrdinalIgnoreCase)).ToArray() : [];
            if (layers.Length != 1) throw new NotSupportedException("The object's layer is not one regular layer of its slide.");
            owner = layers[0];
        }
        var shapeLists = owner.Elements().Where(element => element.Name.LocalName == "shapeLst").ToArray();
        if (shapeLists.Length != 1) throw new NotSupportedException("The slide does not have one object list.");
        var owners = shapeLists[0].Elements().Where(element => A(element, "g").Equals(target.Id, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (owners.Length != 1 || owners[0].Name.LocalName != target.Kind || owners[0].Name.LocalName is "group" or "g"
            || root.Descendants().Count(element => A(element, "g").Equals(target.Id, StringComparison.OrdinalIgnoreCase)) != 1)
            throw new NotSupportedException("The object is not uniquely owned by the slide's object list.");
        var lists = owners[0].Elements().Where(element => element.Name.LocalName == "trigLst").ToArray();
        if (lists.Length != 1 || lists[0].Name.Namespace != root.Name.Namespace || lists[0].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
            throw new NotSupportedException("The object does not have one trigger list.");
        return (part, xml, lists[0]);
    }
}
