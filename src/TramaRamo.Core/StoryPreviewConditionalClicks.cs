using System.Xml.Linq;

namespace TramaRamo.Core;

/// <summary>
/// Round 85: a condition on an object's state, "object X is in state S" (<c>trigCond dataType="state"</c> with one
/// <c>shapeState shapeG=X op="eq" name=S</c>). In the readable corpus all 8 conditional object click jumps carry one of
/// these: the battleship board's grid cells jump to their question only while the cell is still Normal
/// (<c>round12-scripts\survey-r85.py</c>).
/// </summary>
public sealed record StoryPreviewStateConditionTerm(string ObjectId, string ObjectName, string StateName);

/// <summary>
/// Round 85: one Change state action on a slide's own "when the timeline starts" trigger, which the preview runs at the
/// start of each visit (with the other stored slide-start actions, when they are switched on), before the slide's variable
/// actions, if its conditions hold.
/// </summary>
public sealed record StoryPreviewSlideStartStateChange(
    string SlidePartName,
    StoryPreviewObjectStateChange Change,
    IReadOnlyList<StoryPreviewNumberConditionTerm>? Conditions = null,
    IReadOnlyList<StoryPreviewStateConditionTerm>? StateConditions = null,
    bool AnyOf = false);

public sealed partial class StoryProject
{
    private static readonly HashSet<string> StateConditionAttributes = new(StringComparer.Ordinal)
    {
        "g", "verG", "lightBox", "op", "strVal1", "strVal2", "floatVal1", "floatVal2", "boolVal", "varG", "varG2", "dataType", "andOr"
    };

    private static readonly HashSet<string> ShapeStateAttributes = new(StringComparer.Ordinal) { "shapeG", "op", "name" };

    // States Storyline changes by itself while a learner points at or clicks an object. When a condition tests an object that
    // has one, what the condition sees at click time is not known from the records, so the preview leaves it out.
    private static readonly string[] InteractiveStateNames = ["Hover", "Down", "Selected", "Visited"];

    /// <summary>
    /// Maps a trigger's condition list for the preview: empty, or at most <see cref="MaxNumberAndConditions"/> conditions in
    /// one AND or one OR group, each a variable condition the condition editor maps (Number, True/False, Text, variable
    /// against variable) or an object state condition (<see cref="MapStateCondition"/>). False for anything else.
    /// </summary>
    private bool TryMapPreviewConditions(StorySlide slide, XElement list, XNamespace ns, out IReadOnlyList<StoryPreviewNumberConditionTerm>? terms,
        out IReadOnlyList<StoryPreviewStateConditionTerm>? states, out bool anyOf)
    {
        terms = null; states = null; anyOf = false;
        if (list.Name != ns + "condLst" || list.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration)
            || list.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value))) return false;
        var conditions = list.Elements().ToArray();
        if (conditions.Length == 0) return true;
        if (conditions.Length > MaxNumberAndConditions) return false;
        try
        {
            anyOf = ConditionGroupJoin(conditions) == StoryConditionJoin.Or;
            var variableTerms = new List<StoryPreviewNumberConditionTerm>(); var stateTerms = new List<StoryPreviewStateConditionTerm>();
            (Dictionary<string, StoryNumberConditionVariable> Numbers, Dictionary<string, StoryTrueFalseConditionVariable> TrueFalse,
                Dictionary<string, StoryTextConditionVariable> Texts)? variables = null;
            foreach (var condition in conditions)
            {
                if (A(condition, "dataType") == "state") { stateTerms.Add(MapStateCondition(slide, condition, ns)); continue; }
                variables ??= LayerEndConditionVariables();
                // An older save leaves boolVal ("True" or "False") on a Number comparison, which compares floatVal1 (all 24
                // Number conditions on the battleship board's start triggers). The preview reads it without that field; the
                // condition editor's own mapping stays exact.
                var read = condition;
                if (variables.Value.Numbers.ContainsKey(A(condition, "varG")) && A(condition, "boolVal") is "True" or "False")
                    read = new XElement(read).WithAttribute("boolVal", "");
                // Round 89: an older save also leaves a text in strVal1 on a Number value comparison ("Blue" on all 44
                // PiecePosition conditions of the dice game's "when variable changes" triggers, "Red" on its start Change state
                // conditions). The comparison is floatVal1's; the preview reads it without that field.
                if (variables.Value.Numbers.ContainsKey(A(condition, "varG")) && A(condition, "dataType") == "value" && A(condition, "strVal1").Length > 0)
                    read = new XElement(read).WithAttribute("strVal1", "");
                // Round 91: an older save leaves a stale variable id in varG2 on a value comparison, alone (a score test on
                // the bananas game's and a sample quiz's results slides) or echoed as the shapeState's object (round 87's
                // leftover state test, the bananas game's WhistleNeeded True/False tests). A value comparison reads its literal,
                // so the preview reads it with both at their empty defaults; the condition editor's own mapping stays exact.
                if (A(condition, "dataType") == "value" && Guid.TryParseExact(A(condition, "varG2"), "D", out var staleOther) && staleOther != Guid.Empty)
                {
                    var leftoverState = IsLeftoverStateTest(condition, ns);
                    read = new XElement(read).WithAttribute("varG2", Guid.Empty.ToString());
                    if (leftoverState) read.Elements().Single().SetAttributeValue("shapeG", Guid.Empty.ToString());
                }
                var mapped = MapVariableCondition(read, ns, variables.Value.Numbers, variables.Value.TrueFalse, variables.Value.Texts);
                variableTerms.Add(new StoryPreviewNumberConditionTerm(mapped.VariableName, mapped.Comparison, mapped.Literal, mapped.TrueFalseValue,
                    mapped.TextOperator, mapped.TextValue, mapped.OtherVariableName));
            }
            terms = variableTerms.Count > 0 ? variableTerms.AsReadOnly() : null;
            states = stateTerms.Count > 0 ? stateTerms.AsReadOnly() : null;
            return true;
        }
        catch (Exception error) when (error is NotSupportedException or InvalidOperationException or ArgumentException)
        {
            terms = null; states = null; anyOf = false;
            return false;
        }
    }

    /// <summary>
    /// An object state condition in Storyline's stored form (all 8 corpus records): the variable fields at their empty
    /// defaults, <c>op="ass"</c>, <c>dataType="state"</c>, and one <c>shapeState</c> with <c>op="eq"</c> naming an object of
    /// the same slide (base or layer) and one of its states, or Normal. An object with an interactive state (Hover, Down,
    /// Selected, Visited) is refused.
    /// </summary>
    private static StoryPreviewStateConditionTerm MapStateCondition(StorySlide slide, XElement condition, XNamespace ns)
    {
        var children = condition.Elements().ToArray();
        var empty = Guid.Empty.ToString();
        if (condition.Name != ns + "trigCond" || !HasExactUnqualifiedAttributes(condition, StateConditionAttributes)
            || condition.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value))
            || A(condition, "lightBox") != "false" || A(condition, "op") != "ass" || A(condition, "strVal1").Length != 0 || A(condition, "strVal2").Length != 0
            || A(condition, "floatVal1") != "0" || A(condition, "floatVal2") != "0" || A(condition, "boolVal").Length != 0
            || A(condition, "varG") != empty || A(condition, "varG2") != empty || A(condition, "dataType") != "state"
            || A(condition, "andOr") is not ("and" or "or")
            || children.Length != 1 || children[0].Name != ns + "shapeState" || children[0].HasElements || !string.IsNullOrWhiteSpace(children[0].Value)
            || !HasExactUnqualifiedAttributes(children[0], ShapeStateAttributes) || A(children[0], "op") != "eq")
            throw new NotSupportedException("This trigger condition is outside the object state form the preview runs.");
        var conditionId = A(condition, "g"); var versionId = A(condition, "verG");
        var targetId = A(children[0], "shapeG"); var stateName = A(children[0], "name");
        if (!Guid.TryParseExact(conditionId, "D", out var parsedCondition) || parsedCondition == Guid.Empty
            || !Guid.TryParseExact(versionId, "D", out var parsedVersion) || parsedVersion == Guid.Empty
            || conditionId.Equals(versionId, StringComparison.OrdinalIgnoreCase)
            || !Guid.TryParseExact(targetId, "D", out var parsedTarget) || parsedTarget == Guid.Empty || stateName.Length == 0)
            throw new NotSupportedException("The state condition's identities or state name are not readable.");
        var models = slide.Objects.Concat(slide.Layers.SelectMany(layer => layer.Objects))
            .Where(item => !item.IsInherited && item.Id.Equals(targetId, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        if (models.Length != 1 || models[0].StateNames.Any(name => InteractiveStateNames.Contains(name, StringComparer.Ordinal))
            || stateName != "Normal" && !models[0].StateNames.Contains(stateName, StringComparer.Ordinal))
            throw new NotSupportedException("The state condition names an object or state the preview does not track.");
        return new StoryPreviewStateConditionTerm(models[0].Id, models[0].Name, stateName);
    }

    /// <summary>
    /// Round 85: the shape fields Storyline leaves on a Jump to slide after an author changed the action from Change state
    /// (7 of the battleship board's 8 cell jumps keep <c>setStateG</c> naming the cell and <c>setStateName="Hit"</c>). A jump
    /// does not use them. Only the state fields at their stored form, with empty child lists, are accepted.
    /// </summary>
    private static bool IsLeftoverJumpShape(XElement shape, XNamespace ns)
    {
        if (shape.Name != ns + "shape" || !string.IsNullOrWhiteSpace(shape.Value)) return false;
        var attributes = shape.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration && !(attribute.Name.LocalName == "setstateop" && attribute.Value == "ass")).ToArray();
        return attributes.All(attribute => attribute.Name.Namespace == XNamespace.None && StateShapeAttributes.Contains(attribute.Name.LocalName))
            && shape.Attribute("setStateName") != null && A(shape, "stateInclude") == "all" && A(shape, "statesNot") == "are"
            && shape.Attribute("stateName") is { Value: "" }
            && (shape.Attribute("setStateG") == null || Guid.TryParseExact(A(shape, "setStateG"), "D", out _))
            && shape.Elements().All(element => element.Name.Namespace == ns && !element.HasElements && !element.HasAttributes
                && element.Name.LocalName is "stateLst" or "dropLst" or "intersectLst" or "stopIntersectLst" or "hoverLst");
    }

    /// <summary>
    /// Round 85: the Change state actions on base slides' own "when the timeline starts" triggers that the preview runs, in
    /// source order. A slide contributes only when every OnStart Change state trigger on it is closed (native spelling, an
    /// object and state of that slide, conditions the preview maps) and every stored slide-start variable action the preview
    /// runs comes after them in source order, since the preview runs the state changes first. Nothing changes.
    /// </summary>
    public IReadOnlyList<StoryPreviewSlideStartStateChange> GetPreviewSlideStartStateChanges()
    {
        var result = new List<StoryPreviewSlideStartStateChange>();
        var triggers = StoredSlideTriggers();
        if (!triggers.Any(item => IsStartStateChangeTrigger(item.Trigger))) return result.AsReadOnly();
        var variableOrders = GetPreviewSlideStartNumberCandidates().Select(candidate => (candidate.SlidePartName, candidate.Order))
            .Concat(GetPreviewSlideStartBooleanCandidates().Select(candidate => (candidate.SlidePartName, candidate.Order)))
            .Concat(GetPreviewSlideStartTextCopyCandidates().Select(candidate => (candidate.SlidePartName, candidate.Order)))
            .ToLookup(item => item.SlidePartName, item => item.Order, StringComparer.Ordinal);
        foreach (var slide in triggers.GroupBy(item => item.Slide.PartName, StringComparer.Ordinal))
        {
            var found = new List<StoryPreviewSlideStartStateChange>(); var blocked = false;
            foreach (var item in slide.Where(item => IsStartStateChangeTrigger(item.Trigger)))
            {
                if (!TryClosedStateChangeTrigger(item.Slide, item.Trigger, item.Namespace, item.TriggerIds, item.Order, "OnStart", allowConditions: true,
                        out var change, out var conditionList)
                    || !TryMapPreviewConditions(item.Slide, conditionList, item.Namespace, out var terms, out var states, out var anyOf)) { blocked = true; break; }
                found.Add(new StoryPreviewSlideStartStateChange(item.Slide.PartName, change, terms, states, anyOf));
            }
            if (blocked || found.Count == 0 || variableOrders[slide.Key].Any(order => order < found[^1].Change.Order)) continue;
            result.AddRange(found);
        }
        return result.AsReadOnly();
    }

    /// <summary>
    /// Round 88: the Jump to slide on base slides' own "when the timeline starts" triggers that the preview runs after the
    /// slide's start actions, when its conditions hold. A slide contributes one only when the jump is its last enabled
    /// OnStart trigger, closed (<see cref="TryClosedJumpTrigger"/>), and every enabled OnStart trigger before it is one the
    /// preview runs (a closed Number, True/False, Text copy or Change state action), a Show layer whose layer has no start
    /// triggers of its own, or, when the jump tests no object state, any Change state action (it changes no variable), so
    /// nothing the preview skips can change what the jump reads. Nothing changes.
    /// </summary>
    public IReadOnlyList<StoryPreviewSlideStartJump> GetPreviewSlideStartJumps()
    {
        var result = new List<StoryPreviewSlideStartJump>();
        var triggers = StoredSlideTriggers();
        if (!triggers.Any(item => IsStartJumpTrigger(item.Trigger))) return result.AsReadOnly();
        var stateIds = GetPreviewSlideStartStateChanges().Select(change => change.Change.TriggerId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var numbers = ClosedStoredVariables(IsNumberVariableType); var booleans = ClosedStoredVariables(IsBooleanVariableType); var texts = ClosedStoredVariables(IsTextVariableType);
        foreach (var slide in triggers.GroupBy(item => item.Slide.PartName, StringComparer.Ordinal))
        {
            var starts = slide.Where(item => item.Trigger.Elements().FirstOrDefault(element => element.Name.LocalName == "data") is { } data
                && A(data, "event") == "OnStart" && A(data, "enabled") == "true").ToArray();
            if (starts.Length == 0 || !IsStartJumpTrigger(starts[^1].Trigger) || starts.Count(item => IsStartJumpTrigger(item.Trigger)) != 1) continue;
            var jump = starts[^1];
            // Round 97: with its Else branch, which runs when the conditions do not hold.
            if (!TrySplitElse(jump.Slide, jump.Trigger, jump.Namespace, jump.TriggerIds, out var parent, out var elseJump)
                || !TryClosedJumpTrigger(jump.Slide, parent, jump.Namespace, jump.TriggerIds, "OnStart", out var kind, out var destination,
                    out var terms, out var states, out var anyOf)) continue;
            if (!starts[..^1].All(item => stateIds.Contains(A(item.Trigger, "g"))
                    || TryClosedStoredNumberAction(item.Trigger, item.Namespace, item.TriggerIds, numbers, "OnStart", out _)
                    || TryClosedStoredBooleanAction(item.Trigger, item.Namespace, item.TriggerIds, booleans, "OnStart", out _)
                    || TryClosedStoredTextCopy(item.Trigger, item.Namespace, item.TriggerIds, texts, "OnStart", out _)
                    || IsQuietStartLayerShow(item.Trigger)
                    || states.Count == 0 && IsStartStateChangeTrigger(item.Trigger))) continue;
            result.Add(new StoryPreviewSlideStartJump(jump.Slide.PartName, kind, destination.PartName, destination.Name, A(jump.Trigger, "g"), jump.Order,
                terms, states, anyOf, elseJump));
        }
        return result.AsReadOnly();
    }

    private static bool IsStartJumpTrigger(XElement trigger) =>
        trigger.Elements().FirstOrDefault(element => element.Name.LocalName == "data") is { } data
        && A(data, "event") == "OnStart" && A(data, "action") is "jumpToSlide" or "jumpToScene";

    // A slide-start Show layer whose layer (one regular layer of the same slide) has no OnStart trigger of its own.
    private static bool IsQuietStartLayerShow(XElement trigger)
    {
        var data = trigger.Elements().FirstOrDefault(element => element.Name.LocalName == "data");
        if (data == null || A(data, "action") != "showSubSlide") return false;
        var targets = data.Elements().Where(element => element.Name.LocalName == "sldLayer").Select(element => A(element, "showG")).ToArray();
        if (targets is not [{ Length: > 0 } layerId] || trigger.Parent?.Parent is not { } root) return false;
        var layers = root.Elements().Where(element => element.Name.LocalName == "sldLayerLst").SelectMany(list => list.Elements())
            .Where(element => element.Name.LocalName == "sldLayer" && A(element, "g").Equals(layerId, StringComparison.OrdinalIgnoreCase)).ToArray();
        return layers is [var layer] && !layer.Elements().Where(element => element.Name.LocalName == "trigLst").SelectMany(list => list.Elements())
            .Any(item => item.Elements().FirstOrDefault(element => element.Name.LocalName == "data") is { } own && A(own, "event") == "OnStart");
    }

    private static bool IsStartStateChangeTrigger(XElement trigger) =>
        trigger.Elements().FirstOrDefault(element => element.Name.LocalName == "data") is { } data
        && A(data, "event") == "OnStart" && A(data, "action") == "changeShapeState";
}

/// <summary>Round 88: a base slide's own "when the timeline starts" Jump to slide that the preview runs after the slide's start actions.</summary>
public sealed record StoryPreviewSlideStartJump(
    string SlidePartName,
    StoryPreviewClickJumpKind Kind,
    string DestinationSlidePartName,
    string DestinationSlideName,
    string TriggerId,
    int Order,
    IReadOnlyList<StoryPreviewNumberConditionTerm>? Conditions = null,
    IReadOnlyList<StoryPreviewStateConditionTerm>? StateConditions = null,
    bool AnyOf = false,
    StoryPreviewElseJump? Else = null)
{
    public bool IsConditional => Conditions is { Count: > 0 } || StateConditions is { Count: > 0 };
}

public sealed partial class StoryPreviewSession
{
    private IReadOnlyList<StoryPreviewSlideStartStateChange> _slideStartStateChanges = [];
    private IReadOnlyList<StoryPreviewSlideStartJump> _slideStartJumps = [];
    private int _startJumpDepth;

    /// <summary>The slide-start jumps the preview runs (round 88).</summary>
    public int StoredSlideStartJumpCount => _slideStartJumps.Count;

    /// <summary>The slide-start Change state actions the preview runs (round 85).</summary>
    public int StoredSlideStartStateChangeCount => _slideStartStateChanges.Count;

    // The state an object is in: the working copy, then the committed state, then its initial state.
    private string PreviewStateOf(string slidePartName, string objectId, IReadOnlyDictionary<string, string> states)
    {
        var key = slidePartName + "\0" + objectId.ToLowerInvariant();
        if (states.TryGetValue(key, out var state)) return state;
        return _statefulObjects.TryGetValue(key, out var item) ? CurrentState(item) : "Normal";
    }

    // Whether one condition group holds: every term (AND) or any term (OR); an empty group holds. A condition on a variable
    // outside the preview's state is false.
    private static bool PreviewConditionsHold(IReadOnlyList<StoryPreviewNumberConditionTerm>? terms, IReadOnlyList<StoryPreviewStateConditionTerm>? stateTerms,
        bool anyOf, IReadOnlyDictionary<string, double> numbers, IReadOnlyDictionary<string, bool> booleans, IReadOnlyDictionary<string, string> texts,
        Func<string, string> stateOf)
    {
        var results = (terms ?? []).Select(term => VariableTermHolds(term, numbers, booleans, texts))
            .Concat((stateTerms ?? []).Select(term => string.Equals(stateOf(term.ObjectId), term.StateName, StringComparison.Ordinal))).ToArray();
        if (results.Length == 0) return true;
        return anyOf ? results.Any(result => result) : results.All(result => result);
    }

    private static bool VariableTermHolds(StoryPreviewNumberConditionTerm term, IReadOnlyDictionary<string, double> numbers,
        IReadOnlyDictionary<string, bool> booleans, IReadOnlyDictionary<string, string> texts)
    {
        if (term.TextOperator is { } text)
            return texts.TryGetValue(term.VariableName, out var value) && (term.OtherVariableName == null
                ? term.TextValue != null && StoryTextComparisons.Evaluate(text, value, term.TextValue)
                : texts.TryGetValue(term.OtherVariableName, out var other) && StoryTextComparisons.Evaluate(text, value, other));
        if (term.TrueFalseValue is { } expected)
            return booleans.TryGetValue(term.VariableName, out var value) && (term.OtherVariableName == null
                ? value == expected : booleans.TryGetValue(term.OtherVariableName, out var other) && value == other);
        return numbers.TryGetValue(term.VariableName, out var number) && (term.OtherVariableName == null
            ? StoryNumberComparisons.Evaluate(term.Operator, number, term.Literal)
            : numbers.TryGetValue(term.OtherVariableName, out var otherNumber) && StoryNumberComparisons.Evaluate(term.Operator, number, otherNumber));
    }

    // Round 85: runs the slide's start Change state actions in source order on a working copy of the states, each when its
    // conditions hold on the values and states as they stand. Only a change to a different state is reported.
    private void ApplySlideStartStateChanges(string slidePartName, Dictionary<string, string> states, List<StoryPreviewStateChange> changes)
    {
        foreach (var rule in _slideStartStateChanges.Where(rule => rule.SlidePartName == slidePartName).OrderBy(rule => rule.Change.Order))
        {
            if (!PreviewConditionsHold(rule.Conditions, rule.StateConditions, rule.AnyOf, _numberValues, _booleanValues, _textValues,
                    id => PreviewStateOf(slidePartName, id, states))) continue;
            var key = slidePartName + "\0" + rule.Change.TargetObjectId.ToLowerInvariant();
            if (!_statefulObjects.TryGetValue(key, out var target))
                throw new InvalidOperationException("A slide-start Change state action names an object outside the preview's state model.");
            var before = PreviewStateOf(slidePartName, target.Id, states);
            states[key] = rule.Change.StateName;
            if (before != rule.Change.StateName) changes.Add(new StoryPreviewStateChange(target.Id, target.Name, before, rule.Change.StateName, false));
        }
    }
}
