using System.Globalization;
using System.Xml.Linq;

namespace TramaRamo.Core;

public enum StoryPreviewLayerEndKind { HideLayer, Jump }

/// <summary>
/// Round 83: one action a regular layer runs when its own timeline ends (a trigger in the layer's list with
/// <c>event="OnEnd"</c>): Hide this layer (<c>hideSubSlide</c>, <c>actSubType="me"</c>) or Jump to slide (next, previous or a
/// named slide in a regular scene), each optionally with conditions in the forms the condition editor maps (Number, True/False,
/// Text, variable against variable; one AND or one OR group). In the readable corpus all 288 such triggers are on the six
/// "Die-Random Num" layers of one dice game (survey-r83.py): per layer one Hide this layer and 47 jumps, each to the question
/// slide for one value of a Number variable.
/// </summary>
public sealed record StoryPreviewLayerEndAction(
    StoryPreviewLayerEndKind Kind,
    string TriggerId,
    int Order,
    StoryPreviewClickJumpKind? JumpKind = null,
    string DestinationSlidePartName = "",
    string DestinationSlideName = "",
    IReadOnlyList<StoryPreviewNumberConditionTerm>? Conditions = null,
    bool AnyOf = false);

/// <summary>What one layer did when its timeline ended: whether it hid itself, and the jump it took (the first whose conditions held).</summary>
public sealed record StoryPreviewLayerEndResult(long Sequence, string LayerId, string LayerName, bool Hidden, StoryPreviewLayerEndAction? Jump);

public sealed partial class StoryProject
{
    // Fields Storyline leaves on an action's operand when an author changes a trigger's action (the dice game's jumps keep
    // time="PT2S", its hides an old Add). Jump to slide and Hide layer do not use them; open, email and js must stay empty.
    // Accepted only here, where the preview runs a layer's end actions; the editor's readers stay exact.
    private static readonly HashSet<string> LeftoverOperandAttributes = new(StringComparer.Ordinal)
    {
        "open", "email", "js", "varG", "op", "varVal1", "useVar", "dblVal", "boolVal", "time", "cuePoint",
        "useRandom", "randomMin", "randomMax", "positiveCompletion"
    };

    private static bool IsLeftoverEndOperand(XElement operand, XNamespace ns) =>
        operand.Name == ns + "other" && !operand.HasElements && string.IsNullOrWhiteSpace(operand.Value)
        && operand.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration)
            .All(attribute => attribute.Name.Namespace == XNamespace.None && LeftoverOperandAttributes.Contains(attribute.Name.LocalName))
        && A(operand, "open").Length == 0 && A(operand, "email").Length == 0 && A(operand, "js").Length == 0;

    /// <summary>
    /// A layer's own timeline length: its stored timeline (<c>tmCtxLst/tmCtx/@dur</c>, milliseconds), or the layer's minimum
    /// when none is stored, extended to its last object's end.
    /// </summary>
    private static double LayerTimelineMilliseconds(XElement layer, StoryLayer model)
    {
        static double End(StoryObject item) => Math.Max(0, item.StartMs) + Math.Max(0, item.DurationMs);
        var contexts = layer.Elements().Where(element => element.Name.LocalName == "tmCtxLst")
            .SelectMany(list => list.Elements().Where(element => element.Name.LocalName == "tmCtx")).ToArray();
        var stored = contexts.Length == 1 && double.TryParse(A(contexts[0], "dur"), NumberStyles.Float, CultureInfo.InvariantCulture, out var duration)
            && double.IsFinite(duration) && duration is >= 1 and <= 86400000 ? duration : model.MinimumTimelineMilliseconds;
        var result = Math.Max(stored, model.Objects.Select(End).DefaultIfEmpty(0).Max());
        return double.IsFinite(result) && result > 0 ? result : 5000;
    }

    /// <summary>
    /// The destination of a preview jump from <paramref name="from"/>: the next or previous slide of its regular scene, or the
    /// one slide of a regular scene whose id is <paramref name="jumpG"/>. Null when there is none or it is the same slide.
    /// </summary>
    private StorySlide? ResolvePreviewJumpDestination(StorySlide from, StoryPreviewClickJumpKind kind, string jumpG)
    {
        var regular = Scenes.Where(candidate => !candidate.IsQuestionBank && candidate.Id != "unassigned").ToArray();
        StorySlide? destination;
        if (kind == StoryPreviewClickJumpKind.Slide)
        {
            var matches = regular.SelectMany(candidate => candidate.Slides).Where(other => other.Id.Equals(jumpG, StringComparison.OrdinalIgnoreCase)).ToArray();
            destination = matches.Length == 1 && Guid.TryParseExact(jumpG, "D", out var parsed) && parsed != Guid.Empty ? matches[0] : null;
        }
        else
        {
            var scene = regular.SingleOrDefault(candidate => candidate.Slides.Any(other => other.PartName == from.PartName));
            if (scene == null) return null;
            var index = scene.Slides.ToList().FindIndex(other => other.PartName == from.PartName);
            var next = kind == StoryPreviewClickJumpKind.Next ? index + 1 : index - 1;
            destination = next >= 0 && next < scene.Slides.Count ? scene.Slides[next] : null;
        }
        return destination == null || destination.PartName == from.PartName ? null : destination;
    }

    /// <summary>
    /// A closed layer timeline-end action: an enabled user trigger with event OnEnd, Hide this layer or Jump to slide, in the
    /// reduced spelling or Storyline's native one (inert data children; the operand inert or holding only leftover fields), with
    /// no Else branch and conditions the condition editor maps.
    /// </summary>
    private bool TryClosedLayerEndAction(StorySlide slide, string layerId, XElement trigger, XNamespace ns, IReadOnlyList<string> layerTriggerIds, int order,
        IReadOnlyDictionary<string, StoryNumberConditionVariable> numbers, IReadOnlyDictionary<string, StoryTrueFalseConditionVariable> trueFalse,
        IReadOnlyDictionary<string, StoryTextConditionVariable> texts, out StoryPreviewLayerEndAction action)
    {
        action = null!;
        if (trigger.Name != ns + "trig" || !IsClosedNumberActionTriggerElement(trigger)
            || trigger.Descendants().Any(element => element.Name.LocalName is "trig" or "elseTrigger")) return false;
        var id = A(trigger, "g");
        if (layerTriggerIds.Count(other => other.Equals(id, StringComparison.OrdinalIgnoreCase)) != 1) return false;
        var children = trigger.Elements().ToArray();
        if (children.Length != 2 || children[0].Name != ns + "data" || children[1].Name != ns + "condLst"
            || children[1].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration)
            || children[1].Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value))) return false;
        var data = children[0];
        if (data.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value))
            || data.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration
                && (attribute.Name.Namespace != XNamespace.None || !NavigationDataAttributes.Contains(attribute.Name.LocalName)))
            || A(data, "enabled") != "true" || A(data, "event") != "OnEnd"
            || data.Attribute("NavigationIntent") is { Value: not "Unspecified" } || data.Attribute("NavigationState") is { Value: not "None" }) return false;
        var hide = A(data, "action") == "hideSubSlide" && A(data, "actSubType") == "me";
        StoryPreviewClickJumpKind? jumpKind = A(data, "action") != "jumpToSlide" ? null : A(data, "actSubType") switch
        {
            "next" => StoryPreviewClickJumpKind.Next,
            "prev" => StoryPreviewClickJumpKind.Previous,
            "spec" => StoryPreviewClickJumpKind.Slide,
            _ => null
        };
        if (!hide && jumpKind == null) return false;

        var target = hide ? "sldLayer" : "slide";
        var dataChildren = data.Elements().ToArray();
        if (dataChildren.Any(element => element.Name.Namespace != ns)) return false;
        var names = dataChildren.Select(element => element.Name.LocalName).ToArray();
        if (IsNativeDataSequence(names))
        {
            foreach (var child in dataChildren.Where(element => element.Name.LocalName != target && element.Name.LocalName != "other"))
                if (!IsInertClickDataChild(child, ns)) return false;
            var operand = dataChildren.Single(element => element.Name.LocalName == "other");
            if (!IsInertClickOperand(operand, ns, allowBrowserOptions: false) && !IsLeftoverEndOperand(operand, ns)) return false;
        }
        else if (!names.SequenceEqual(hide ? ["slide", "scene", "sldLayer"] : ["slide", "scene"]) || dataChildren[1].HasElements
            || dataChildren[1].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration)
            || hide && (dataChildren[0].HasElements || dataChildren[0].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))) return false;

        var targetElement = dataChildren.Single(element => element.Name.LocalName == target);
        var targetAttributes = targetElement.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).ToArray();
        if (targetElement.HasElements || !string.IsNullOrWhiteSpace(targetElement.Value) || targetAttributes.Any(attribute => attribute.Name.Namespace != XNamespace.None)) return false;
        StorySlide? destination = null;
        if (hide)
        {
            if (targetAttributes.Length > 1 || targetAttributes.Length == 1
                && (targetAttributes[0].Name.LocalName != "hideG" || !targetAttributes[0].Value.Equals(layerId, StringComparison.OrdinalIgnoreCase))) return false;
        }
        else
        {
            if (targetAttributes.Any(attribute => attribute.Name.LocalName is not ("jumpG" or "showNav")) || targetElement.Attribute("showNav") is { Value: not "false" }
                || (jumpKind == StoryPreviewClickJumpKind.Slide) != (targetElement.Attribute("jumpG") != null)) return false;
            destination = ResolvePreviewJumpDestination(slide, jumpKind!.Value, A(targetElement, "jumpG"));
            if (destination == null) return false;
        }

        var conditions = children[1].Elements().ToArray();
        List<StoryPreviewNumberConditionTerm>? terms = null; var anyOf = false;
        if (conditions.Length > 0)
        {
            if (conditions.Length > MaxNumberAndConditions) return false;
            try
            {
                anyOf = ConditionGroupJoin(conditions) == StoryConditionJoin.Or;
                terms = conditions.Select(condition => MapVariableCondition(condition, ns, numbers, trueFalse, texts))
                    .Select(mapped => new StoryPreviewNumberConditionTerm(mapped.VariableName, mapped.Comparison, mapped.Literal, mapped.TrueFalseValue,
                        mapped.TextOperator, mapped.TextValue, mapped.OtherVariableName)).ToList();
            }
            catch (Exception error) when (error is NotSupportedException or InvalidOperationException or ArgumentException) { return false; }
        }
        action = hide
            ? new StoryPreviewLayerEndAction(StoryPreviewLayerEndKind.HideLayer, id, order, Conditions: terms, AnyOf: anyOf)
            : new StoryPreviewLayerEndAction(StoryPreviewLayerEndKind.Jump, id, order, jumpKind, destination!.PartName, destination.Name, terms, anyOf);
        return true;
    }

    // The variables a layer's end actions can test, by id: the ones the preview itself runs on (ClosedStoredVariables, which
    // also reads the older 7-attribute variable records, as in the dice game). The condition editor's stricter set
    // (ClosedConditionVariables) governs what TramaRamo writes; this one only decides what the preview can evaluate. The
    // default values are not used by the condition mappers.
    private (Dictionary<string, StoryNumberConditionVariable> Numbers, Dictionary<string, StoryTrueFalseConditionVariable> TrueFalse,
        Dictionary<string, StoryTextConditionVariable> Texts) LayerEndConditionVariables() =>
        (ClosedStoredVariables(IsNumberVariableType).ToDictionary(pair => pair.Key, pair => new StoryNumberConditionVariable(pair.Key, pair.Value, 0), StringComparer.OrdinalIgnoreCase),
         ClosedStoredVariables(IsBooleanVariableType).ToDictionary(pair => pair.Key, pair => new StoryTrueFalseConditionVariable(pair.Key, pair.Value, false), StringComparer.OrdinalIgnoreCase),
         ClosedStoredVariables(IsTextVariableType).ToDictionary(pair => pair.Key, pair => new StoryTextConditionVariable(pair.Key, pair.Value, ""), StringComparer.OrdinalIgnoreCase));
}

public sealed partial class StoryPreviewSession
{
    private readonly Queue<string> _pendingLayerEnds = new();
    private readonly HashSet<string> _endedLayers = new(StringComparer.Ordinal);
    private bool _stoppedAtEnd;
    private long _layerEndSequence;

    /// <summary>
    /// Round 90: whether Play can start the clock: it is paused before the base timeline's end, or before the end of a
    /// visible layer's own timeline that still plays past it (round 84 left Play disabled there after a pause).
    /// </summary>
    public bool CanPlay => !_playing && _elapsed < ClockHorizon();

    /// <summary>Visible layers whose own timeline has ended and whose end actions have not run yet.</summary>
    public int PendingLayerEndCount => _pendingLayerEnds.Count;

    private double LayerEndsAt(string key) =>
        _layerShownAt[key] + _previewLayers[_slides[_current].PartName + "\0" + key].DurationMilliseconds;

    // How far the preview clock may run: the base timeline's end, or later while a visible layer's own timeline still plays.
    private double ClockHorizon()
    {
        var horizon = _slides[_current].DurationMilliseconds;
        foreach (var key in _visibleLayers)
            if (!_endedLayers.Contains(key) && _layerShownAt.ContainsKey(key)) horizon = Math.Max(horizon, LayerEndsAt(key));
        return horizon;
    }

    // Queues the end of each visible layer whose timeline has reached its length, in bottom-to-top order.
    private void QueueLayerEnds()
    {
        foreach (var key in _visibleLayers)
            if (!_endedLayers.Contains(key) && _layerShownAt.ContainsKey(key) && _elapsed >= LayerEndsAt(key))
            {
                _endedLayers.Add(key); _pendingLayerEnds.Enqueue(key);
            }
    }

    // After a seek: a layer already past its end counts as ended (its end actions do not run, as a seek past the base
    // timeline's end raises no TimelineEnd); one before its end may end again.
    private void SeekLayerEnds()
    {
        _pendingLayerEnds.Clear();
        foreach (var key in _visibleLayers.Where(_layerShownAt.ContainsKey))
            if (_elapsed >= LayerEndsAt(key)) _endedLayers.Add(key); else _endedLayers.Remove(key);
    }

    private void ResetLayerEnds() { _pendingLayerEnds.Clear(); _endedLayers.Clear(); _stoppedAtEnd = false; }

    // After layers were shown or hidden: a layer shown again plays its timeline from the start, and a layer shown after the
    // clock stopped at the end of the timeline starts the clock again, as Storyline plays a layer when it appears.
    private void AfterLayersChanged(IEnumerable<StoryPreviewLayerChange> changes)
    {
        foreach (var change in changes.Where(change => change.Shown)) _endedLayers.Remove(change.LayerId.ToLowerInvariant());
        _endedLayers.RemoveWhere(key => !_visibleLayers.Contains(key));
        if (!_playing && _stoppedAtEnd && _elapsed < ClockHorizon()) { _playing = true; _stoppedAtEnd = false; }
    }

    /// <summary>
    /// Runs the end actions of each visible layer whose timeline has ended, in the order the ends happened and each layer's
    /// actions in source order: Hide this layer hides it; the first Jump to slide whose conditions hold navigates there and
    /// stops (the slide is left, so nothing after it runs). A condition on a variable outside the preview's state is false.
    /// </summary>
    public IReadOnlyList<StoryPreviewLayerEndResult> DispatchLayerTimelineEnds()
    {
        var results = new List<StoryPreviewLayerEndResult>();
        var part = _slides[_current].PartName;
        while (_pendingLayerEnds.Count > 0)
        {
            var key = _pendingLayerEnds.Dequeue();
            if (!_visibleLayers.Contains(key) || !_previewLayers.TryGetValue(part + "\0" + key, out var layer)) continue;
            var hidden = false; StoryPreviewLayerEndAction? jump = null;
            foreach (var action in (layer.EndActions ?? []).OrderBy(item => item.Order))
            {
                if (!ConditionsHold(action)) continue;
                if (action.Kind == StoryPreviewLayerEndKind.HideLayer)
                {
                    if (_visibleLayers.Remove(key)) { _layerShownAt.Remove(key); hidden = true; }
                    continue;
                }
                jump = action; break;
            }
            results.Add(new StoryPreviewLayerEndResult(++_layerEndSequence, layer.LayerId, layer.LayerName, hidden, jump));
            if (jump != null)
            {
                var destination = _projectSlides.SingleOrDefault(slide => slide.PartName == jump.DestinationSlidePartName)
                    ?? throw new InvalidOperationException("The layer's jump destination is not in this preview.");
                NavigateTo(destination);
                break;
            }
        }
        return results.AsReadOnly();
    }

    private bool ConditionsHold(StoryPreviewLayerEndAction action) =>
        PreviewConditionsHold(action.Conditions, null, action.AnyOf, _numberValues, _booleanValues, _textValues, _ => "Normal"); // StoryPreviewConditionalClicks.cs (round 85)
}
