using System.Xml.Linq;

namespace TramaRamo.Core;

/// <summary>
/// A stored click's Change state action (<c>changeShapeState</c>): the target is the object whose id is
/// <c>shape/@setStateG</c>, and the new state is the state of that object named <c>shape/@setStateName</c> (round 81: all
/// 199 corpus Change state actions; round 52 had read setStateG as a state element's id).
/// </summary>
public sealed record StoryPreviewObjectStateChange(string TargetObjectId, string TargetName, string StateName, string TriggerId, int Order);

/// <summary>One object state change in the preview: built in (Visited, Selected) or from a stored Change state action.</summary>
public sealed record StoryPreviewStateChange(string ObjectId, string ObjectName, string PreviousState, string State, bool BuiltIn);

public sealed partial class StoryProject
{
    private static readonly HashSet<string> StateShapeAttributes = new(StringComparer.Ordinal)
    {
        "setStateG", "setStateName", "stateInclude", "statesNot", "stateName"
    };

    // The closed Change state click action: enabled, unconditional OnClick changeShapeState in the native spelling, whose
    // setStateG names an object on the same slide (base or layer) and setStateName exactly one of that object's states.
    private bool TryClosedStateChange(StoredOwnerTrigger item, out StoryPreviewObjectStateChange change) =>
        TryClosedStateChangeTrigger(item.Slide, item.Trigger, item.Namespace, item.TriggerIds, item.Order, "OnClick", allowConditions: false, out change, out _);

    // The closed Change state trigger for a given event. Round 85: a slide's own "when the timeline starts" Change state
    // (the battleship board sets its cells to Hit, Misfire or Normal by Number and True/False conditions) may carry
    // conditions; the caller maps them (TryMapPreviewConditions) from the returned condition list.
    private bool TryClosedStateChangeTrigger(StorySlide slide, XElement trigger, XNamespace ns, IReadOnlyList<string> triggerIds, int order,
        string expectedEvent, bool allowConditions, out StoryPreviewObjectStateChange change, out XElement conditionList)
    {
        change = null!; conditionList = null!;
        if (trigger.Name != ns + "trig" || !IsClosedNumberActionTriggerElement(trigger)
            || trigger.Descendants().Any(element => element.Name.LocalName is "trig" or "elseTrigger")) return false;
        var id = A(trigger, "g");
        if (triggerIds.Count(other => other.Equals(id, StringComparison.OrdinalIgnoreCase)) != 1) return false;
        var children = trigger.Elements().ToArray();
        if (children.Length != 2 || children[0].Name != ns + "data" || children[1].Name != ns + "condLst" || !allowConditions && children[1].HasElements) return false;
        conditionList = children[1];
        var data = children[0];
        if (data.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration
                && (attribute.Name.Namespace != XNamespace.None || !NavigationDataAttributes.Contains(attribute.Name.LocalName)))
            || A(data, "enabled") != "true" || A(data, "event") != expectedEvent || A(data, "action") != "changeShapeState" || A(data, "actSubType") != "next"
            || data.Attribute("NavigationIntent") is { Value: not "Unspecified" } || data.Attribute("NavigationState") is { Value: not "None" }) return false;
        var dataChildren = data.Elements().ToArray();
        // Round 81: Storyline 3.130's own save (r81cap, all 40 multiple_dots actions after its upgrade) adds the round 80
        // extras (navigation attributes, a no-op SeekTimeline, positiveCompletion and the random trio at their defaults on the
        // operand) and setstateop="ass" on the shape; IsNativeDataSequence, IsInertClickDataChild and IsInertClickOperand
        // accept exactly those.
        if (!IsNativeDataSequence(dataChildren.Select(element => element.Name.LocalName)) || dataChildren.Any(element => element.Name.Namespace != ns)) return false;
        foreach (var child in dataChildren.Where(element => element.Name.LocalName is not ("shape" or "other")))
            if (!IsInertClickDataChild(child, ns)) return false;
        var operand = dataChildren.Single(element => element.Name.LocalName == "other"); var inert = NativeTriggerDataDefault(ns, "other");
        // Round 89: a "when variable changes" trigger names its watched variable in varChangeG (a non-zero GUID); the rest of
        // its operand is the inert default (all 50 on the dice game's Board).
        if (expectedEvent == VariableChangeEvent)
        {
            if (!Guid.TryParseExact(A(operand, "varChangeG"), "D", out var watched) || watched == Guid.Empty) return false;
            operand = new XElement(operand); operand.Attribute("varChangeG")!.Remove();
        }
        var operandBare = new XElement(operand); operandBare.RemoveNodes();
        var nativeOperand = !(operand.HasElements && (operand.Elements().Count() != 1 || !SameElement(operand.Elements().Single(), DefaultBrowserOptions(ns))))
            && (SameElement(operandBare, inert) || SameElement(operandBare, new XElement(inert).WithAttribute("boolVal", "")));
        if (!nativeOperand && !IsInertClickOperand(operand, ns, allowBrowserOptions: true)) return false;

        var shape = dataChildren.Single(element => element.Name.LocalName == "shape");
        var shapeCheck = new XElement(shape);
        if (shapeCheck.Attribute("setstateop") is { Value: "ass" } setStateOp) setStateOp.Remove();
        if (!HasExactUnqualifiedAttributes(shapeCheck, StateShapeAttributes) || A(shape, "stateInclude") != "all" || A(shape, "statesNot") != "are"
            || A(shape, "stateName") != "" || shape.Elements().Any(element => element.HasElements || element.HasAttributes
                || element.Name.LocalName is not ("stateLst" or "dropLst" or "intersectLst" or "stopIntersectLst" or "hoverLst"))) return false;
        var targetId = A(shape, "setStateG"); var stateName = A(shape, "setStateName");
        if (!Guid.TryParseExact(targetId, "D", out var parsed) || parsed == Guid.Empty || stateName.Length == 0) return false;
        // Round 81: an object with no stored states still has the built-in Normal state (multiple_dots shows its Hidden
        // pictures this way); only Normal is accepted there, the one built-in name the corpus sets.
        var builtInNormal = stateName == "Normal" && IsStatelessStateTarget(trigger.Document?.Root, targetId);
        if (!builtInNormal && FindStateTarget(trigger.Document?.Root, targetId, stateName) == null) return false;
        var model = slide.Objects.Concat(slide.Layers.SelectMany(layer => layer.Objects))
            .FirstOrDefault(candidate => !candidate.IsInherited && candidate.Id.Equals(targetId, StringComparison.OrdinalIgnoreCase));
        if (model == null || (builtInNormal ? model.StateNames.Count != 0 : !model.StateNames.Contains(stateName, StringComparer.Ordinal))) return false;
        change = new StoryPreviewObjectStateChange(model.Id, model.Name, stateName, id, order);
        return true;
    }

    // Round 81: the one element with this id that has exactly one state list, in which exactly one state has this name.
    // Returns that state element, else null.
    // Round 81: the one element with this id has no stored state (no state list, or one empty state list).
    private static bool IsStatelessStateTarget(XElement? root, string objectId)
    {
        var owners = root?.Descendants().Where(element => A(element, "g").Equals(objectId, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray() ?? [];
        if (owners.Length != 1) return false;
        var lists = owners[0].Elements().Where(element => element.Name.LocalName == "stateLst").ToArray();
        return lists.Length == 0 || lists.Length == 1 && !lists[0].HasElements;
    }

    private static XElement? FindStateTarget(XElement? root, string objectId, string stateName)
    {
        var owners = root?.Descendants().Where(element => A(element, "g").Equals(objectId, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray() ?? [];
        if (owners.Length != 1) return null;
        var lists = owners[0].Elements().Where(element => element.Name.LocalName == "stateLst").ToArray();
        if (lists.Length != 1) return null;
        var states = lists[0].Elements().Where(state => A(state, "name") == stateName).Take(2).ToArray();
        return states.Length == 1 ? states[0] : null;
    }
}

public sealed partial class StoryPreviewSession
{
    // Current state of every object with states, by slide part and object id; reset on every visit.
    private readonly Dictionary<string, string> _objectStates = new(StringComparer.Ordinal);
    private Dictionary<string, StoryObject> _statefulObjects = new(StringComparer.Ordinal);
    private IReadOnlyList<(string SlidePartName, string ObjectId, StoryPreviewObjectStateChange Change)> _storedStateChanges = [];

    /// <summary>The stored Change state click actions the preview runs.</summary>
    public int StoredObjectStateChangeCount => _storedStateChanges.Count;

    /// <summary>The current state of each object with states on the current slide, by object name order.</summary>
    public IReadOnlyList<(string ObjectId, string ObjectName, string State)> ObjectStates =>
        _statefulObjects.Where(pair => pair.Key.StartsWith(_slides[_current].PartName + "\0", StringComparison.Ordinal))
            .Select(pair => (pair.Value.Id, pair.Value.Name, CurrentState(pair.Value))).OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();

    private void InitializeObjectStates(StoryProject project, IReadOnlyList<StoryPreviewObjectClickOwner> owners)
    {
        // Round 81: an object without stored states counts too when a stored Change state action targets it (built-in Normal).
        // Round 85: also the slide-start Change state actions the preview runs.
        var startChanges = project.GetPreviewSlideStartStateChanges();
        _slideStartStateChanges = startChanges.Count > 512 ? [] : startChanges;
        var startJumps = project.GetPreviewSlideStartJumps();
        _slideStartJumps = startJumps.Count > 512 ? [] : startJumps;
        // Round 89: the "when variable changes" Change state actions the preview runs.
        var variableChanges = project.GetPreviewVariableChangeStateChanges();
        _variableChangeStateChanges = variableChanges.Count > 512 ? [] : variableChanges;
        var targeted = owners.SelectMany(owner => (owner.StateChanges ?? []).Select(change => owner.SlidePartName + "\0" + change.TargetObjectId.ToLowerInvariant()))
            .Concat(_slideStartStateChanges.Select(rule => rule.SlidePartName + "\0" + rule.Change.TargetObjectId.ToLowerInvariant()))
            .Concat(_variableChangeStateChanges.Select(rule => rule.SlidePartName + "\0" + rule.Change.TargetObjectId.ToLowerInvariant()))
            .ToHashSet(StringComparer.Ordinal);
        _statefulObjects = project.Slides.SelectMany(slide => slide.Objects.Concat(slide.Layers.SelectMany(layer => layer.Objects)))
            .Where(item => !item.IsInherited && (item.StateNames.Count > 0 || targeted.Contains(item.PartName + "\0" + item.Id.ToLowerInvariant())))
            .GroupBy(item => item.PartName + "\0" + item.Id.ToLowerInvariant(), StringComparer.Ordinal)
            .Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);
        var changes = owners.SelectMany(owner => (owner.StateChanges ?? []).Select(change => (owner.SlidePartName, owner.ObjectId, change))).ToArray();
        _storedStateChanges = changes.Length > 512 ? [] : changes;
    }

    private string CurrentState(StoryObject item) =>
        _objectStates.TryGetValue(item.PartName + "\0" + item.Id.ToLowerInvariant(), out var state) ? state
            : item.InitialState.Length > 0 ? item.InitialState : "Normal";

    // A click on an object in the Disabled or Hidden state does nothing in Storyline.
    private bool IsStateClickable(StoryObject target) => CurrentState(target) is not ("Disabled" or "Hidden");

    // Built-in click states, then the owner's stored Change state actions in source order, on a copy.
    private void ApplyStateChanges(StoryPreviewObjectActivation activation, Dictionary<string, string> states, List<StoryPreviewStateChange> changes)
    {
        var key = activation.SlidePartName + "\0" + activation.ObjectId.ToLowerInvariant();
        string Current(string objectKey, StoryObject item) => states.TryGetValue(objectKey, out var state) ? state : CurrentState(item);
        if (_statefulObjects.TryGetValue(key, out var owner))
        {
            var before = Current(key, owner);
            var after = owner.StateNames.Contains("Selected") ? (before == "Selected" ? "Normal" : "Selected")
                : owner.StateNames.Contains("Visited") ? "Visited" : before;
            if (after != before) { states[key] = after; changes.Add(new StoryPreviewStateChange(owner.Id, owner.Name, before, after, true)); }
        }
        foreach (var (_, _, change) in _storedStateChanges.Where(item => item.SlidePartName == activation.SlidePartName
            && item.ObjectId.Equals(activation.ObjectId, StringComparison.OrdinalIgnoreCase)).OrderBy(item => item.Change.Order))
        {
            var targetKey = activation.SlidePartName + "\0" + change.TargetObjectId.ToLowerInvariant();
            if (!_statefulObjects.TryGetValue(targetKey, out var target)) throw new InvalidOperationException("A Change state action names an object outside the preview's state model.");
            var before = Current(targetKey, target);
            states[targetKey] = change.StateName;
            changes.Add(new StoryPreviewStateChange(target.Id, target.Name, before, change.StateName, false));
        }
    }
}
