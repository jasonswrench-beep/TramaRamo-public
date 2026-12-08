using System.Globalization;
using System.Xml.Linq;

namespace TramaRamo.Core;

/// <summary>
/// A read-only source-backed candidate for one independently observed native
/// object-owned Number Add, Subtract or Set Literal action. Candidates are not
/// themselves executable; the preview session turns them into explicit
/// accessible activation rules.
/// </summary>
public sealed record StoryPreviewStoredNumberAddCandidate(
    string SlidePartName,
    string SlideId,
    string ObjectId,
    string ObjectName,
    string ObjectKind,
    string Event,
    string VariableId,
    string VariableName,
    double Literal,
    string TriggerId,
    int Order,
    StoryNumberOperation Operation = StoryNumberOperation.Add);

public sealed partial class StoryProject
{
    private static readonly HashSet<string> StoredNumberDataAttributes = new(StringComparer.Ordinal)
    {
        "enabled", "event", "action", "actSubType", "NavigationIntent", "NavigationState"
    };

    private static readonly HashSet<string> StoredNumberOtherAttributes = new(StringComparer.Ordinal)
    {
        "open", "email", "js", "varG", "op", "varVal1", "useVar", "dblVal", "boolVal",
        "positiveCompletion", "time", "cuePoint", "useRandom", "randomMin", "randomMax"
    };

    // WindowStart/WindowEnd: for an object on a layer, when it is on the layer's own timeline (end is infinite for
    // "until end"); unused for base objects, which follow the slide playhead.
    private sealed record StoredOwnerTrigger(StorySlide Slide, StoryObject Owner, XElement Trigger, int Order, XNamespace Namespace, string[] TriggerIds,
        double WindowStart = 0, double WindowEnd = double.PositiveInfinity);

    /// <summary>
    /// Discovers only direct base-slide object actions matching the retained
    /// native OnClick/adjustVar/(add|minus|ass)/literal representation, on owners
    /// whose click the preview can run as a whole (<see cref="ClosedObjectClickOwners"/>).
    /// Unsupported owners, fields, operands and conditions contribute no candidate. No package,
    /// history, transient value or preview event is changed.
    /// </summary>
    public IReadOnlyList<StoryPreviewStoredNumberAddCandidate> GetPreviewObjectNumberAddCandidates() =>
        ClosedObjectClickOwners().SelectMany(owner => owner.Actions).Where(action => action.Number != null).Select(action =>
        {
            var item = action.Item; var number = action.Number!.Value;
            return new StoryPreviewStoredNumberAddCandidate(item.Slide.PartName, item.Slide.Id, item.Owner.Id, item.Owner.Name,
                item.Owner.Kind, "OnClick", number.VariableId, number.VariableName, number.Literal, number.TriggerId, item.Order, number.Operation);
        }).ToList().AsReadOnly();

    // Every trigger on a uniquely owned, non-container top-level object of a base slide, or (round 30) of a regular layer
    // (sldLayer), in source order. Owners may have states (round 26) when they start in Normal and no trigger refers to
    // them, so nothing the preview does not track can disable or hide them. A layer object must be on its layer's timeline
    // from start to end, since the preview keeps no separate layer clock. Since round 31 an owner may carry a parentG that
    // names no element of the slide: Storyline leaves such stale references on copied content (battleship's grid cells
    // name the same missing parent on nine slides), and the object sits directly in the slide or layer list, so it has no
    // parent. A parentG that names a real element (a quiz choice interaction, a group) still leaves the owner out, except
    // (round 70) a member of a supported group (IsClickableGroupMember).
    private List<StoredOwnerTrigger> StoredObjectOwnerTriggers()
    {
        var result = new List<StoredOwnerTrigger>();
        IReadOnlySet<string> startStateTriggerIds = GetPreviewSlideStartStateChanges().Select(change => change.Change.TriggerId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var slide in Slides)
        {
            try
            {
                var root = GetPart(slide.PartName).Current(_edits).Root;
                if (root == null || root.Name.LocalName != "sld" || !A(root, "g").Equals(slide.Id, StringComparison.OrdinalIgnoreCase)) continue;
                var shapeLists = root.Elements().Where(element => element.Name.LocalName == "shapeLst").ToArray();
                if (shapeLists.Length != 1 || shapeLists[0].Name.Namespace != root.Name.Namespace) continue;

                if (!SlideAllowsBaseObjectClicks(root)) continue;
                var ownerLists = new List<(XElement List, string LayerId)> { (shapeLists[0], "") };
                foreach (var layerElement in root.Elements().Where(element => element.Name.LocalName == "sldLayerLst").SelectMany(list => list.Elements())
                    .Where(element => element.Name == root.Name.Namespace + "sldLayer" || element.Name == root.Name.Namespace + "feedBackLayer"))
                {
                    var layerShapes = layerElement.Elements().Where(element => element.Name.LocalName == "shapeLst").ToArray();
                    if (layerShapes.Length == 1 && layerShapes[0].Name.Namespace == root.Name.Namespace) ownerLists.Add((layerShapes[0], A(layerElement, "g")));
                }
                var directOwners = ownerLists.SelectMany(list => list.List.Elements().Where(element => element.Name.LocalName != "g")
                    .Select(element => (Element: element, list.LayerId))).ToArray();
                var ownerIds = root.Descendants().Where(element => element.Parent?.Name.LocalName == "shapeLst").Select(owner => A(owner, "g")).Where(id => id.Length > 0).ToArray();
                var elementIds = root.DescendantsAndSelf().Select(element => A(element, "g")).Where(id => id.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
                // Storyline stores a copy of an object's shapes, with the same triggers and ids, inside each of its states
                // (the shootout start button's Show layer trigger appears five times). Those copies are not separate
                // triggers, so ids are counted outside stateLst only.
                var triggerIds = root.Descendants().Where(element => element.Name.LocalName is "trig" or "elseTrigger"
                        && !element.Ancestors().Any(ancestor => ancestor.Name.LocalName == "stateLst"))
                    .Select(element => A(element, "g")).Where(id => id.Length > 0).ToArray();
                var found = new List<StoredOwnerTrigger>();

                foreach (var (owner, layerId) in directOwners)
                {
                    var ownerId = A(owner, "g");
                    if (!Guid.TryParseExact(ownerId, "D", out var parsedOwner) || parsedOwner == Guid.Empty
                        || ownerIds.Count(id => id.Equals(ownerId, StringComparison.OrdinalIgnoreCase)) != 1
                        || owner.Name.Namespace != root.Name.Namespace) continue;
                    var layerModel = layerId.Length == 0 ? null : slide.Layers.SingleOrDefault(item => item.Id.Equals(layerId, StringComparison.OrdinalIgnoreCase));
                    if (layerId.Length > 0 && layerModel == null) continue;
                    var models = (layerModel?.Objects ?? slide.Objects).Where(item => item.LayerId.Equals(layerId, StringComparison.OrdinalIgnoreCase) && !item.IsInherited
                        && item.PartName == slide.PartName && item.Id.Equals(ownerId, StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (models.Length != 1 || models[0].Kind != owner.Name.LocalName || models[0].IsVisualContainer
                        || A(owner, "initState") is not ("" or "Normal")) continue;
                    // Round 70: a parentG naming a real element still leaves the owner out, unless it is a member of a group
                    // the editor supports and nothing about the groups above it changes what a click on it does.
                    if (A(owner, "parentG").Length > 0 && elementIds.Contains(A(owner, "parentG")) && !IsClickableGroupMember(models[0], owner)) continue;
                    // A layer object's window on its layer's timeline (round 31: a layer clock replaces the full-span rule).
                    // Layers that pause the base slide use the same window (round 32); the preview does not freeze the base
                    // playhead while such a layer shows, so base timeline events can still advance meanwhile.
                    double windowStart = 0, windowEnd = double.PositiveInfinity;
                    if (layerModel != null)
                    {
                        var timing = owner.Elements().FirstOrDefault(element => element.Name.LocalName == "tmCtxLst")?.Elements().FirstOrDefault();
                        windowStart = Math.Max(0, models[0].StartMs);
                        windowEnd = A(timing ?? owner, "untilEnd") == "true" ? double.PositiveInfinity : windowStart + Math.Max(0, models[0].DurationMs);
                        if (!double.IsFinite(windowStart) || double.IsNaN(windowEnd)) continue;
                    }

                    var triggerLists = owner.Elements().Where(element => element.Name.LocalName == "trigLst").ToArray();
                    if (triggerLists.Length != 1 || triggerLists[0].Name.Namespace != root.Name.Namespace
                        || triggerLists[0].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration)
                        || !string.IsNullOrWhiteSpace(triggerLists[0].Value)) continue;
                    var triggers = triggerLists[0].Elements().ToArray();
                    if (IsTriggerTarget(root, ownerId, triggers, startStateTriggerIds)) continue;
                    for (var order = 0; order < triggers.Length; order++)
                        found.Add(new StoredOwnerTrigger(slide, models[0], triggers[order], order, root.Name.Namespace, triggerIds, windowStart, windowEnd));
                }
                result.AddRange(found);
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException)
            {
                // An unclosed slide remains inspectable but contributes no candidate.
            }
        }
        return result;
    }

    // Round 70: whether the preview can run a click on this member of a group. The member must belong to a group the editor
    // supports (StoryGroup.CanMove: explicit child references that agree with parentG, slide-coordinate bounds, no group
    // states or rotation). Every group from its parent up to that top-level group must sit in the same object list, have no
    // click trigger of its own (a group click, such as the corpus groups that submit an interaction, would add actions the
    // preview does not order), be named by no other trigger (nothing may hide it or change its state), start in its Normal
    // state, be visible, and keep the member on screen: start no later than the member and last at least as long. A group's
    // other triggers (OnEnd shows, OnAnimationComplete motion) do not change a click, as for top-level owners.
    private bool IsClickableGroupMember(StoryObject member, XElement owner)
    {
        StoryGroup? group;
        try { group = FindContainingGroup(member); }
        catch (InvalidOperationException) { return false; }
        if (group is not { CanMove: true } || owner.Parent is not { } list) return false;
        var start = Math.Max(0, member.StartMs); var end = start + Math.Max(0, member.DurationMs);
        if (!double.IsFinite(start) || !double.IsFinite(end)) return false;
        var current = owner; var depth = 0;
        while (A(current, "parentG") is { Length: > 0 } parentId)
        {
            var parents = list.Elements().Where(element => A(element, "g").Equals(parentId, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            if (parents.Length != 1 || parents[0].Name != owner.Name.Namespace + "group" || ++depth > 32) return false;
            var node = parents[0];
            var triggerLists = node.Elements().Where(element => element.Name.LocalName == "trigLst").ToArray();
            var triggers = triggerLists.SelectMany(triggerList => triggerList.Elements()).ToArray();
            var props = node.Elements().Where(element => element.Name.LocalName == "tmProps").ToArray();
            if (A(node, "initState") is not ("" or "Normal") || triggerLists.Length > 1 || IsTriggerTarget(owner.AncestorsAndSelf().Last(), A(node, "g"), triggers)
                || triggers.Any(trigger => trigger.Elements().Count(element => element.Name.LocalName == "data") != 1
                    || A(trigger.Elements().Single(element => element.Name.LocalName == "data"), "event") == "OnClick")
                || props.Length > 1 || props.Any(item => A(item, "visible") == "false" || A(item, "hideAll") == "true")) return false;
            var timing = node.Elements().FirstOrDefault(element => element.Name.LocalName == "tmCtxLst")?.Elements().FirstOrDefault();
            var groupStart = Number(timing, "start", 0); var groupDuration = Number(timing, "dur", double.NaN);
            if (!double.IsFinite(groupStart) || groupStart > start + 0.5
                || A(timing, "untilEnd") != "true" && (!double.IsFinite(groupDuration) || groupStart + groupDuration < end - 0.5)) return false;
            current = node;
        }
        return depth > 0 && A(current, "g").Equals(group.Id, StringComparison.OrdinalIgnoreCase);
    }

    // A click on a base-slide object runs only that object's triggers when no layer can block the base (every layer
    // has modal="false") and the slide itself has no click trigger of its own. Storyline's internal placeholder
    // (type="internal", name="fakeTrigger", seen on corpus result slides) is not a user trigger and is ignored, and so
    // are player-button triggers: a slide OnClick jumpToSlide whose NavigationIntent is "Previous" or "Next" and whose
    // NavigationState names "Button" (377 slide-owned Previous triggers in the corpus, "Button, Gesture"). Those fire
    // from the player's Previous/Next button, not from a click on the slide. This is read from the record, not checked
    // in Storyline.
    // Since round 30 a layer that blocks the base (modal) is checked only while the preview shows it
    // (StoryPreviewSession.IsObjectReachable); quiz feedback layers are never shown, as before a question is graded.
    // Round 95: a slide OnClick trigger bound to the player's Submit button (SubmitBinding) fires from Submit, not from a
    // click on the slide, so it no longer blocks the slide's object clicks either.
    private static bool SlideAllowsBaseObjectClicks(XElement root)
    {
        var submit = SubmitBinding(root);
        foreach (var trigger in root.Elements().Where(element => element.Name.LocalName == "trigLst").SelectMany(list => list.Elements()))
        {
            var data = trigger.Elements().FirstOrDefault(element => element.Name.LocalName == "data");
            if (data == null) return false;
            if (A(data, "event") != "OnClick" || A(trigger, "type") == "internal" && A(trigger, "name") == "fakeTrigger") continue;
            if (IsPlayerButtonTrigger(trigger, data)) continue;
            if (submit != null && FrameBinding(data) == submit) continue;
            return false;
        }
        return true;
    }

    // Round 95: the player action the slide's own Submit trigger is bound to: the frame actionG (a non-empty GUID) of its one
    // player Submit trigger (IsPlayerButtonTrigger, submitInteraction), or null when the slide has none or several. Storyline
    // binds each OnClick trigger the player's Submit button runs to that action by giving its frame the same actionG: on the
    // 35 corpus slides whose own OnClick triggers kept their objects from being clicked (the bananas game's 24 question
    // slides, 11 of Sample Quiz Module 1), every such trigger is bound so (survey-r95b.py). Read from the records, not
    // checked in Storyline; the quiz Submit actions (StoryPreviewQuestions) read the same binding.
    private static Guid? SubmitBinding(XElement root)
    {
        var bindings = root.Elements().Where(element => element.Name.LocalName == "trigLst").SelectMany(list => list.Elements())
            .Where(trigger => trigger.Elements().FirstOrDefault(element => element.Name.LocalName == "data") is { } data
                && A(data, "action") == "submitInteraction" && IsPlayerButtonTrigger(trigger, data))
            .Select(trigger => FrameBinding(trigger.Elements().First(element => element.Name.LocalName == "data"))).ToArray();
        return bindings.Length == 1 ? bindings[0] : null;
    }

    private static Guid? FrameBinding(XElement data)
    {
        var frames = data.Elements().Where(element => element.Name.LocalName == "frame").ToArray();
        return frames.Length == 1 && Guid.TryParseExact(A(frames[0], "actionG"), "D", out var id) && id != Guid.Empty ? id : null;
    }

    // The player's own buttons, stored as slide OnClick triggers, which a click on a slide object does not fire (read from
    // the records, not checked in Storyline):
    // - Previous/Next: jumpToSlide with NavigationIntent Previous or Next and a NavigationState naming "Button" (376), or,
    //   in older saves without those fields, named "Previous"/"Next" with the player-trigger edit restriction (50);
    // - Submit (round 32): an unconditional submitInteraction named "SubmitInteraction" (125, type internalEdit or user).
    private const string PlayerTriggerEdit = "variablename, subslides, keypresskeys, actions, operators, variablevalue, variableoperators";

    private static bool IsPlayerButtonTrigger(XElement trigger, XElement data)
    {
        var unconditional = trigger.Elements().Where(element => element.Name.LocalName == "condLst").All(list => !list.HasElements);
        if (!unconditional) return false;
        if (A(data, "action") == "jumpToSlide")
            return A(data, "NavigationIntent") is "Previous" or "Next"
                    && A(data, "NavigationState").Split(',').Select(part => part.Trim()).Contains("Button", StringComparer.Ordinal)
                || data.Attribute("NavigationIntent") == null && A(trigger, "name") is "Previous" or "Next" && A(trigger, "edit") == PlayerTriggerEdit;
        return A(data, "action") == "submitInteraction" && A(trigger, "name") == "SubmitInteraction" && A(trigger, "type") is "internalEdit" or "user";
    }

    // Whether any trigger in the slide part (base, layers or other objects) refers to this object, for example to change
    // its state to Disabled or Hidden or to test its state. The preview does not track object states, so such an owner
    // is left out. The owner's own triggers name it only in copiedG.
    private static bool IsTriggerTarget(XElement root, string ownerId, IReadOnlyCollection<XElement> ownTriggers, IReadOnlySet<string>? startStateTriggerIds = null)
    {
        foreach (var list in root.Descendants().Where(element => element.Name.LocalName == "trigLst"))
            foreach (var element in list.Descendants())
                foreach (var attribute in element.Attributes())
                {
                    if (!attribute.Value.Equals(ownerId, StringComparison.OrdinalIgnoreCase)) continue;
                    // Round 95: copiedG records which trigger Storyline copied a trigger from and plays no part in running it
                    // (IsClosedNumberActionTriggerElement). Storyline leaves such ids naming other objects: on the Jeopardy game's
                    // and Sample Quiz Module 2's 20 question slides, a trigger of the Correct layer's Continue button names the
                    // Incorrect layer's button, which kept that button from being clicked. It never makes an object a target.
                    if (attribute.Name.LocalName == "copiedG" && element.Name.LocalName is "trig" or "elseTrigger") continue;
                    if (attribute.Name.LocalName == "copiedG" && ownTriggers.Contains(element)) continue;
                    // Round 81: a Change state action names its target object in setStateG. The preview tracks states set by
                    // enabled, unconditional click Change state actions (and stops clicks on Disabled or Hidden objects), so
                    // such a reference leaves the target a click owner; any other reference still leaves it out.
                    if (attribute.Name.LocalName == "setStateG" && element.Name.LocalName == "shape" && IsPlainClickStateChange(element)) continue;
                    // Round 85: a setStateG left on an action that is not Change state does nothing; an object state condition
                    // only reads the state, which the preview tracks (and a click on the object runs the same either way); and a
                    // slide's start Change state that the preview runs (GetPreviewSlideStartStateChanges) sets a state it tracks.
                    if (attribute.Name.LocalName == "setStateG" && element.Name.LocalName == "shape"
                        && element.Parent is { } data && data.Name.LocalName == "data" && A(data, "action") != "changeShapeState") continue;
                    if (attribute.Name.LocalName == "shapeG" && element.Name.LocalName == "shapeState"
                        && element.Parent is { } condition && condition.Name.LocalName == "trigCond" && A(condition, "dataType") == "state") continue;
                    if (attribute.Name.LocalName == "setStateG" && element.Name.LocalName == "shape" && startStateTriggerIds != null
                        && element.Ancestors().FirstOrDefault(ancestor => ancestor.Name.LocalName == "trig") is { } owning
                        && owning.Parent?.Parent == root && startStateTriggerIds.Contains(A(owning, "g"))) continue;
                    return true;
                }
        return false;
    }

    private static bool IsPlainClickStateChange(XElement shape)
    {
        if (shape.Parent is not { } data || data.Name.LocalName != "data" || data.Parent is not { } trigger || trigger.Name.LocalName != "trig") return false;
        var conditions = trigger.Elements().Where(element => element.Name.LocalName == "condLst").ToArray();
        return A(data, "action") == "changeShapeState" && A(data, "event") == "OnClick" && A(data, "enabled") == "true"
            && conditions.Length == 1 && !conditions[0].HasElements;
    }

    private sealed record ClosedObjectClick(StoredOwnerTrigger Item, ClosedStoredNumberAction? Number, ClosedStoredBooleanAction? Boolean,
        ClosedStoredTextCopy? Copy = null);

    private sealed record ClosedObjectClickOwner(StorySlide Slide, StoryObject Owner, IReadOnlyList<ClosedObjectClick> Actions, IReadOnlyList<string> NotRun,
        StoryPreviewObjectClickJump? Jump, IReadOnlyList<StoryPreviewObjectLayerAction>? LayerActions = null,
        double WindowStart = 0, double WindowEnd = double.PositiveInfinity, IReadOnlyList<StoryPreviewObjectStateChange>? StateChanges = null);

    // Actions Storyline runs on a click without changing variables or leaving the slide, so they may come before the
    // preview's variable actions. Reset Results clears quiz answers only.
    private static readonly HashSet<string> ClickActionsWithoutVariableEffect = new(StringComparer.Ordinal) { "ResetQuizSL" };

    /// <summary>
    /// The object click owners whose OnClick triggers the preview can run as a whole, in source order. An owner is kept
    /// only if every OnClick trigger it owns is a closed Number or True/False literal action, except triggers the
    /// preview does not run that (a) are not Adjust Variable, since one would change a value the preview shows, and
    /// (b) come after the last closed action, or are in <see cref="ClickActionsWithoutVariableEffect"/>. A closed Jump to
    /// slide (<see cref="TryClosedClickJump"/>, round 27) ends the click: the preview runs it after the variable actions,
    /// and, as in Storyline, nothing listed after it runs. An owner may have only a jump. Any other Jump to slide after
    /// the variable actions is reported in <see cref="ClosedObjectClickOwner.NotRun"/>, never run.
    /// </summary>
    private List<ClosedObjectClickOwner> ClosedObjectClickOwners()
    {
        var result = new List<ClosedObjectClickOwner>();
        var numbers = ClosedStoredVariables(IsNumberVariableType);
        var booleans = ClosedStoredVariables(IsBooleanVariableType);
        var texts = ClosedStoredVariables(IsTextVariableType);
        var layers = PreviewLayerMap();
        foreach (var owner in StoredObjectOwnerTriggers().GroupBy(item => (item.Slide.PartName, item.Owner.Id)))
        {
            var actions = new List<ClosedObjectClick>(); var notRun = new List<(int Order, string Action)>(); var blocked = false;
            StoryPreviewObjectClickJump? jump = null; var layerActions = new List<StoryPreviewObjectLayerAction>(); var stateChanges = new List<StoryPreviewObjectStateChange>();
            foreach (var item in owner)
            {
                if (TryClosedClickJump(item, out var closedJump))
                {
                    // Round 85: when a conditional jump does not hold, Storyline goes on to the triggers listed after it, which
                    // the preview does not order against a jump, so such a jump runs only as the owner's last trigger.
                    if (closedJump.IsConditional && item.Order != owner.Max(other => other.Order)) blocked = true;
                    jump = closedJump; break;
                }
                if (TryClosedLayerAction(item, layers, out var layerAction)) { layerActions.Add(layerAction); continue; }
                // A Change state has no variable effect, so it may come anywhere (round 35).
                if (TryClosedStateChange(item, out var stateChange)) { stateChanges.Add(stateChange); continue; }
                if (TryClosedStoredNumberAction(item.Trigger, item.Namespace, item.TriggerIds, numbers, "OnClick", out var number))
                    actions.Add(new ClosedObjectClick(item, number, null));
                else if (TryClosedStoredBooleanAction(item.Trigger, item.Namespace, item.TriggerIds, booleans, "OnClick", out var value))
                    actions.Add(new ClosedObjectClick(item, null, value));
                else if (TryClosedStoredTextCopy(item.Trigger, item.Namespace, item.TriggerIds, texts, "OnClick", out var textCopy))
                    actions.Add(new ClosedObjectClick(item, null, null, textCopy));
                else
                {
                    var data = item.Trigger.Elements().Where(element => element.Name.LocalName == "data").ToArray();
                    if (data.Length != 1) { blocked = true; continue; }
                    if (A(data[0], "event") != "OnClick") continue;
                    var action = A(data[0], "action");
                    if (action is "" or "adjustVar") blocked = true;
                    notRun.Add((item.Order, action));
                }
            }
            if (blocked || actions.Count == 0 && jump == null && layerActions.Count == 0 && stateChanges.Count == 0) continue;
            var lastVariable = actions.Count == 0 ? -1 : actions.Max(action => action.Item.Order);
            var last = Math.Max(lastVariable, jump?.Order ?? -1);
            if (notRun.Any(item => item.Order < last && !ClickActionsWithoutVariableEffect.Contains(item.Action))) continue;
            // A shown layer runs its own start actions; the preview runs them after the click's variable actions, so a
            // Show layer must come after those (a Hide this layer has no variable effect and may come anywhere).
            if (layerActions.Any(action => action.Kind == StoryPreviewLayerActionKind.Show && action.Order < lastVariable)) continue;
            // Round 95: a Hide this layer with a leftover target runs only when the click then leaves the slide unconditionally.
            if (layerActions.Any(action => action.LeftoverTarget) && (jump == null || jump.IsConditional || blocked)) continue;
            var first = owner.First();
            result.Add(new ClosedObjectClickOwner(first.Slide, first.Owner, actions.AsReadOnly(),
                notRun.Select(item => item.Action).Distinct(StringComparer.Ordinal).ToArray(), jump, layerActions.AsReadOnly(), first.WindowStart, first.WindowEnd,
                stateChanges.AsReadOnly()));
        }
        return result;
    }

    /// <summary>
    /// The objects whose stored click actions the preview runs, with the OnClick actions on each that it does not run
    /// (for example <c>ResetQuizSL</c>), and the Jump to slide it runs last, if any. Nothing in the project changes.
    /// </summary>
    public IReadOnlyList<StoryPreviewObjectClickOwner> GetPreviewObjectClickOwners() =>
        ClosedObjectClickOwners().Select(owner => new StoryPreviewObjectClickOwner(owner.Slide.PartName, owner.Owner.Id, owner.Owner.Name,
            owner.Owner.StateNames.Count, owner.Actions.Count, owner.NotRun, owner.Jump, owner.LayerActions, owner.Owner.LayerId,
            owner.WindowStart, owner.WindowEnd, owner.StateChanges)).ToArray();

    private IReadOnlyDictionary<string, string> ClosedStoredVariables(Func<string?, bool> dataType)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var root = _story.Current(_edits).Root;
        if (root == null) return result;
        var lists = root.Elements().Where(element => element.Name.LocalName == "varLst").ToArray();
        if (lists.Length != 1 || lists[0].Name.Namespace != root.Name.Namespace) return result;
        var variables = lists[0].Elements().ToArray();
        if (variables.Any(element => element.Name.LocalName != "var" || element.Name.Namespace != root.Name.Namespace)) return result;
        var identities = variables.SelectMany(element => new[] { A(element, "g"), A(element, "verG") })
            .Where(identity => identity.Length > 0).ToArray();
        foreach (var variable in variables)
        {
            var id = A(variable, "g"); var name = A(variable, "name");
            if (!Guid.TryParseExact(id, "D", out var parsed) || parsed == Guid.Empty
                || identities.Count(identity => identity.Equals(id, StringComparison.OrdinalIgnoreCase)) != 1
                || !dataType(A(variable, "dataType"))
                || !A(variable, "type").Equals("user", StringComparison.OrdinalIgnoreCase)
                || A(variable, "isRandom") is not ("" or "false") || !CanReadVariableDefault(name)
                || !result.TryAdd(id, name)) continue;
        }
        return result;
    }

    internal static bool IsBooleanVariableType(string? dataType) =>
        dataType is not null && (dataType.Equals("bool", StringComparison.OrdinalIgnoreCase) || dataType.Equals("boolean", StringComparison.OrdinalIgnoreCase));

    private readonly record struct ClosedStoredNumberAction(
        string TriggerId, string VariableId, string VariableName, double Literal, StoryNumberOperation Operation);

    private readonly record struct ClosedStoredBooleanAction(string TriggerId, string VariableId, string VariableName, bool Value);

    private readonly record struct ClosedStoredTextCopy(string TriggerId, string TargetId, string TargetName, string SourceId, string SourceName);

    private static readonly HashSet<string> NativeNumberOtherAttributes = new(StringComparer.Ordinal)
    {
        "open", "email", "js", "varG", "op", "varVal1", "useVar", "dblVal", "boolVal", "time", "cuePoint"
    };

    /// <summary>
    /// The closed stored Number Adjust Variable action for a given event: Add, Subtract or Set with a finite literal
    /// (<see cref="TryClosedAdjustVariableTrigger"/> holds the shared trigger form).
    /// </summary>
    private static bool TryClosedStoredNumberAction(
        XElement trigger,
        XNamespace ownerNamespace,
        IReadOnlyList<string> triggerIds,
        IReadOnlyDictionary<string, string> variables,
        string expectedEvent,
        out ClosedStoredNumberAction action)
    {
        action = default;
        if (!TryClosedAdjustVariableTrigger(trigger, ownerNamespace, triggerIds, expectedEvent, out var triggerId, out var other, out var native)
            || !StoryNumberOperations.TryParse(A(other, "op"), out var operation)
            || native && A(other, "boolVal") is not ("" or "False" or "True")) return false;
        var variableId = A(other, "varG");
        if (!variables.TryGetValue(variableId, out var variableName)
            || !double.TryParse(A(other, "dblVal"), NumberStyles.Float, CultureInfo.InvariantCulture, out var literal)
            || !double.IsFinite(literal)) return false;
        action = new ClosedStoredNumberAction(triggerId, variableId, variableName, literal, operation);
        return true;
    }

    /// <summary>
    /// The closed stored True/False Adjust Variable action for a given event: Set (<c>op="ass"</c>) to the literal in
    /// <c>boolVal</c> ("True" or "False"), with the unused <c>dblVal="0"</c>. In the readable corpus all 58 True/False
    /// actions have this form (OnClick 25, OnStart 33), all in Storyline's native trigger spelling, the only one accepted
    /// here.
    /// </summary>
    private static bool TryClosedStoredBooleanAction(
        XElement trigger,
        XNamespace ownerNamespace,
        IReadOnlyList<string> triggerIds,
        IReadOnlyDictionary<string, string> variables,
        string expectedEvent,
        out ClosedStoredBooleanAction action)
    {
        action = default;
        if (!TryClosedAdjustVariableTrigger(trigger, ownerNamespace, triggerIds, expectedEvent, out var triggerId, out var other, out var native)
            || !native || A(other, "op") != "ass" || A(other, "dblVal") != "0"
            || A(other, "boolVal") is not ("True" or "False")) return false;
        var variableId = A(other, "varG");
        if (!variables.TryGetValue(variableId, out var variableName)) return false;
        action = new ClosedStoredBooleanAction(triggerId, variableId, variableName, A(other, "boolVal") == "True");
        return true;
    }

    /// <summary>
    /// The one closed stored Adjust Variable trigger form, for a given event, with a literal operand. Two spellings are
    /// accepted: the reduced form (data children <c>slide</c>/<c>scene</c>/<c>other</c> only, and the 15-attribute
    /// <c>other</c>), and Storyline 360's native form, seen in every corpus record: trigger <c>verG</c>/<c>edit="all"</c>/
    /// <c>group="none"</c>/<c>copiedG</c>, all 11 <c>data</c> children with their inert defaults, and the 11-attribute
    /// <c>other</c> (with <c>cuePoint="0"</c>, optionally carrying the default <c>browserOptions</c>). Anything else,
    /// including any condition, is rejected. <paramref name="native"/> reports the 11-attribute <c>other</c>. The caller
    /// checks the operator, variable and literal.
    /// </summary>
    private static bool TryClosedAdjustVariableTrigger(
        XElement trigger,
        XNamespace ownerNamespace,
        IReadOnlyList<string> triggerIds,
        string expectedEvent,
        out string triggerId,
        out XElement other,
        out bool native,
        bool copy = false)
    {
        triggerId = ""; other = null!; native = false;
        if (trigger.Name.Namespace != ownerNamespace || trigger.Name.LocalName != "trig"
            || !IsClosedNumberActionTriggerElement(trigger)
            || trigger.Descendants().Any(element => element.Name.LocalName is "trig" or "elseTrigger")) return false;
        var id = A(trigger, "g");
        if (triggerIds.Count(item => item.Equals(id, StringComparison.OrdinalIgnoreCase)) != 1
            || trigger.Attribute("verG") is { } version && triggerIds.Any(item => item.Equals(version.Value, StringComparison.OrdinalIgnoreCase))) return false;

        var children = trigger.Elements().ToArray();
        var data = children.Where(element => element.Name.LocalName == "data").ToArray();
        var conditions = children.Where(element => element.Name.LocalName == "condLst").ToArray();
        if (data.Length != 1 || conditions.Length != 1 || children.Length != 2
            || data[0].Name.Namespace != ownerNamespace || conditions[0].Name.Namespace != ownerNamespace
            || conditions[0].HasElements || conditions[0].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration)
            || !string.IsNullOrWhiteSpace(conditions[0].Value)) return false;

        var navigationFields = data[0].Attribute("NavigationIntent") != null || data[0].Attribute("NavigationState") != null;
        var dataNames = navigationFields ? StoredNumberDataAttributes : NativeNumberDataAttributes;
        if (data[0].Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value)) || !HasExactUnqualifiedAttributes(data[0], dataNames)
            || A(data[0], "enabled") != "true" || A(data[0], "event") != expectedEvent
            || A(data[0], "action") != "adjustVar" || A(data[0], "actSubType") != "next"
            || navigationFields && (A(data[0], "NavigationIntent") != "Unspecified" || A(data[0], "NavigationState") != "None")) return false;

        var dataChildren = data[0].Elements().ToArray();
        if (dataChildren.Any(element => element.Name.Namespace != ownerNamespace)) return false;
        bool nativeData;
        // Round 79: Storyline 3.130's own save adds a no-op SeekTimeline before the frame and setstateop="ass" on the shape
        // (r79rt capture, a layer start action); IsNativeDataSequence and IsInertNavigationDataChild accept exactly those.
        if (IsNativeDataSequence(dataChildren.Select(element => element.Name.LocalName)))
        {
            if (dataChildren.Where(element => element.Name.LocalName != "other")
                .Any(element => !IsInertNativeDataChild(element, ownerNamespace) && !IsInertNavigationDataChild(element, ownerNamespace))) return false;
            nativeData = true;
        }
        else
        {
            if (dataChildren.Any(element => element.Name.LocalName is not ("slide" or "scene" or "other"))
                || dataChildren.Count(element => element.Name.LocalName == "slide") > 1
                || dataChildren.Count(element => element.Name.LocalName == "scene") > 1
                || dataChildren.Count(element => element.Name.LocalName == "other") != 1) return false;
            if (dataChildren.Where(element => element.Name.LocalName is "slide" or "scene").Any(element => element.HasElements
                || element.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration) || !string.IsNullOrWhiteSpace(element.Value))) return false;
            nativeData = false;
        }

        var operand = dataChildren.Single(element => element.Name.LocalName == "other");
        if (!string.IsNullOrWhiteSpace(operand.Value) || A(operand, "open").Length > 0 || A(operand, "email").Length > 0 || A(operand, "js").Length > 0
            || A(operand, "varVal1").Length > 0 || A(operand, "useVar") != (copy ? "true" : "false") || A(operand, "time") != "PT0S") return false;
        // Round 79: Storyline 3.130's save also adds positiveCompletion="true", useRandom="false", randomMin="0" and
        // randomMax="0" to the native operand (cuePoint stays "0"); without those four it is the native operand.
        var saved130 = nativeData && A(operand, "cuePoint") == "0" && A(operand, "positiveCompletion") == "true" && A(operand, "useRandom") == "false"
            && A(operand, "randomMin") == "0" && A(operand, "randomMax") == "0";
        var check = operand;
        if (saved130)
        {
            check = new XElement(operand);
            foreach (var name in new[] { "positiveCompletion", "useRandom", "randomMin", "randomMax" }) check.Attribute(name)!.Remove();
        }
        // A copy (useVar="true", source in var1G) is accepted only in the native spelling, the only one the corpus shows.
        if (!saved130 && !copy && HasExactUnqualifiedAttributes(operand, StoredNumberOtherAttributes))
        {
            if (operand.HasElements || A(operand, "boolVal") != "True" || A(operand, "positiveCompletion") != "true"
                || A(operand, "cuePoint") != "-2147483648" || A(operand, "useRandom") != "false"
                || A(operand, "randomMin") != "0" || A(operand, "randomMax") != "0") return false;
        }
        else if (!nativeData || !HasExactUnqualifiedAttributes(check, copy ? NativeCopyOtherAttributes : NativeNumberOtherAttributes) || A(check, "cuePoint") != "0"
            || check.Elements().Count() > 1
            || check.HasElements && !SameElement(check.Elements().Single(), DefaultBrowserOptions(ownerNamespace))) return false;
        else native = true;

        triggerId = id; other = operand;
        return true;
    }

    private static readonly HashSet<string> NativeCopyOtherAttributes = new(StringComparer.Ordinal)
    {
        "open", "email", "js", "varG", "var1G", "op", "varVal1", "useVar", "dblVal", "boolVal", "time", "cuePoint"
    };

    /// <summary>
    /// The closed stored Text copy for a given event: Set (<c>op="ass"</c>) a user Text variable to another one's value
    /// (<c>useVar="true"</c>, source in <c>var1G</c>), with the unused <c>dblVal="0"</c> and <c>boolVal</c> "False" or "".
    /// In the readable corpus every copy (66) has this form: Text to Text on OnClick, 63 on layer buttons and 3 on
    /// base-slide objects, all in Storyline's native spelling.
    /// </summary>
    private static bool TryClosedStoredTextCopy(
        XElement trigger,
        XNamespace ownerNamespace,
        IReadOnlyList<string> triggerIds,
        IReadOnlyDictionary<string, string> variables,
        string expectedEvent,
        out ClosedStoredTextCopy action)
    {
        action = default;
        if (!TryClosedAdjustVariableTrigger(trigger, ownerNamespace, triggerIds, expectedEvent, out var triggerId, out var other, out var native, copy: true)
            || !native || A(other, "op") != "ass" || A(other, "dblVal") != "0" || A(other, "boolVal") is not ("False" or "")) return false;
        var targetId = A(other, "varG"); var sourceId = A(other, "var1G");
        if (!variables.TryGetValue(targetId, out var targetName) || !variables.TryGetValue(sourceId, out var sourceName)
            || targetId.Equals(sourceId, StringComparison.OrdinalIgnoreCase)) return false;
        action = new ClosedStoredTextCopy(triggerId, targetId, targetName, sourceId, sourceName);
        return true;
    }

    private static readonly HashSet<string> NativeNumberDataAttributes = new(StringComparer.Ordinal)
    {
        "enabled", "event", "action", "actSubType"
    };

    // g, name and type="user", plus optionally Storyline's verG, edit="all", group="none" and copiedG (the identity of
    // the trigger it was copied from, which plays no part in running it).
    private static bool IsClosedNumberActionTriggerElement(XElement trigger)
    {
        if (!Guid.TryParseExact(A(trigger, "g"), "D", out var id) || id == Guid.Empty
            || trigger.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration
                && (attribute.Name.Namespace != XNamespace.None
                    || attribute.Name.LocalName is not ("g" or "verG" or "name" or "type" or "edit" or "group" or "copiedG")))
            || !A(trigger, "type").Equals("user", StringComparison.OrdinalIgnoreCase)) return false;
        if (trigger.Attribute("verG") is { } version
            && (!Guid.TryParseExact(version.Value, "D", out var parsed) || parsed == Guid.Empty || parsed == id)) return false;
        if (trigger.Attribute("copiedG") is { } copied && (!Guid.TryParseExact(copied.Value, "D", out var source) || source == Guid.Empty)) return false;
        if (trigger.Attribute("edit") is { } edit && edit.Value != "all") return false;
        if (trigger.Attribute("group") is { } group && group.Value != "none") return false;
        return true;
    }

    // The corpus writes <slide showNav="false"/> and a <shape> with or without the intersect lists; all are inert here.
    private static bool IsInertNativeDataChild(XElement element, XNamespace ns)
    {
        if (SameElement(element, NativeTriggerDataDefault(ns, element.Name.LocalName))) return true;
        return element.Name.LocalName switch
        {
            "slide" => SameElement(element, new XElement(ns + "slide", new XAttribute("showNav", "false"))),
            "shape" => SameElement(element, new XElement(ns + "shape", new XAttribute("setStateName", ""), new XAttribute("stateInclude", "all"),
                new XAttribute("statesNot", "are"), new XAttribute("stateName", ""), new XElement(ns + "stateLst"), new XElement(ns + "dropLst"),
                new XElement(ns + "intersectLst"), new XElement(ns + "stopIntersectLst"), new XElement(ns + "hoverLst"))),
            _ => false
        };
    }

    /// <summary>
    /// A non-target child of a native click action's data (Jump to slide, Show or Hide layer) in the corpus spelling or
    /// Storyline 3.130's own save of it (round 80, `round12-scripts\survey-r80.py`): the shape may carry setstateop="ass"
    /// and the no-op SeekTimeline may precede the frame. The frame stays exactly restore="true": these actions have no Else.
    /// </summary>
    private static bool IsInertClickDataChild(XElement element, XNamespace ns) =>
        IsInertNativeDataChild(element, ns) || element.Name.LocalName != "frame" && IsInertNavigationDataChild(element, ns);

    /// <summary>
    /// The inert operand of a native click action: the corpus spelling (boolVal "False" or "") or Storyline 3.130's, which
    /// adds positiveCompletion="true" and useRandom/randomMin/randomMax at their defaults; optionally holding only the
    /// default browser options.
    /// </summary>
    private static bool IsInertClickOperand(XElement operand, XNamespace ns, bool allowBrowserOptions)
    {
        if (operand.HasElements && (!allowBrowserOptions || operand.Elements().Count() != 1
            || !SameElement(operand.Elements().Single(), DefaultBrowserOptions(ns)))) return false;
        var bare = new XElement(operand); bare.RemoveNodes();
        return IsInertNavigationDataChild(bare, ns);
    }

    private static XElement DefaultBrowserOptions(XNamespace ns) => new(ns + "browserOptions", new XAttribute("action", "new"),
        new XAttribute("ctrls", "def"), new XAttribute("wndSz", "def"),
        new XElement(ns + "custWndSz", new XAttribute("w", "800"), new XAttribute("h", "600")));

    private static bool HasExactUnqualifiedAttributes(XElement element, IReadOnlySet<string> names)
    {
        var attributes = element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).ToArray();
        return attributes.Length == names.Count && attributes.All(attribute => attribute.Name.Namespace == XNamespace.None
            && names.Contains(attribute.Name.LocalName));
    }
}
