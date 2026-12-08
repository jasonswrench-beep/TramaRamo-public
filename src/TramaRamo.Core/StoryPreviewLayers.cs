using System.Collections.ObjectModel;
using System.Globalization;
using System.Xml.Linq;

namespace TramaRamo.Core;

public enum StoryPreviewLayerActionKind { Show, Hide }

/// <summary>
/// A stored click's Show layer (<c>showSubSlide</c>, the layer in <c>sldLayer/@showG</c>) or Hide this layer
/// (<c>hideSubSlide</c>, <c>actSubType="me"</c>, on an object of that layer). In the readable corpus the unconditional
/// object click shows are 28 on top-level base objects, 72 inside groups and 12 on layers; the hides are 352, almost all
/// on quiz feedback layers.
/// </summary>
/// <para>Round 95: <c>LeftoverTarget</c> marks a Hide this layer whose <c>hideG</c> is a leftover naming another layer or nothing
/// on the slide (Storyline copies it with the trigger); the preview runs it only when the same click then leaves the slide.</para>
public sealed record StoryPreviewObjectLayerAction(StoryPreviewLayerActionKind Kind, string LayerId, string LayerName, string TriggerId, int Order,
    bool LeftoverTarget = false);

/// <summary>One closed variable action a layer runs when it appears (its own <c>OnStart</c> trigger).</summary>
public sealed record StoryPreviewLayerStartAction(
    string TriggerId,
    int Order,
    string VariableName,
    StoryNumberOperation? NumberOperation = null,
    double NumberLiteral = 0,
    bool? BooleanValue = null,
    string? CopySourceVariableName = null);

/// <summary>
/// A regular slide layer (<c>sldLayer</c>) the preview can show: its "Hide other slide layers" (<c>stop</c>), "Prevent
/// the user from clicking on the base layer" (<c>modal</c>; missing counts as true) and "Hide objects on base layer"
/// (<c>hideAllInheritable</c>) flags, the closed variable actions it runs when it appears, and its triggers the preview
/// does not run. Round 83: its own timeline length and the closed actions it runs when that timeline ends
/// (<see cref="StoryPreviewLayerEndAction"/>). Since round 32 quiz feedback layers (<c>feedBackLayer</c>,
/// <see cref="IsQuizFeedback"/>) are included too: Storyline shows them only after a question is submitted and graded,
/// which the preview does not do, so it shows one only on an explicit "Show feedback" request
/// (<see cref="StoryPreviewSession.TryShowQuizFeedback"/>). Result layers are never shown.
/// </summary>
public sealed record StoryPreviewLayer(
    string SlidePartName,
    string LayerId,
    string LayerName,
    bool HidesOtherLayers,
    bool BlocksBase,
    bool HidesBaseObjects,
    IReadOnlyList<StoryPreviewLayerStartAction> StartActions,
    IReadOnlyList<string> NotRunActions,
    bool IsQuizFeedback = false,
    double DurationMilliseconds = 5000,
    IReadOnlyList<StoryPreviewLayerEndAction>? EndActions = null);

/// <summary>One layer shown or hidden by a click, with the values its start actions changed, as "Score: 3 to 4".</summary>
public sealed record StoryPreviewLayerChange(long Sequence, string LayerId, string LayerName, bool Shown,
    IReadOnlyList<string> AlsoHidden, IReadOnlyList<string> StartChanges);

public sealed partial class StoryProject
{
    // Unclosed layer start actions that could change values the preview shows or move the learner: a layer with one of
    // these is not shown by the preview at all.
    private static readonly HashSet<string> LayerStartBlockingActions = new(StringComparer.Ordinal)
    {
        "adjustVar", "executeJavaScript", "jumpToSlide", "jumpToScene", "showSubSlide", "hideSubSlide", "submitInteraction",
        "ResetQuizSL", "SubmitQuizSL", "exitPlayer"
    };

    /// <summary>
    /// The regular layers the preview can show, per slide in source order. A layer whose own start triggers include an
    /// unclosed variable, script, navigation or layer action is left out. Nothing in the project changes.
    /// </summary>
    public IReadOnlyList<StoryPreviewLayer> GetPreviewLayers()
    {
        var result = new List<StoryPreviewLayer>();
        var numbers = ClosedStoredVariables(IsNumberVariableType);
        var booleans = ClosedStoredVariables(IsBooleanVariableType);
        var texts = ClosedStoredVariables(IsTextVariableType);
        // Round 83: the condition variables a layer's timeline-end actions may test.
        var (conditionNumbers, conditionBooleans, conditionTexts) = LayerEndConditionVariables();
        foreach (var slide in Slides)
        {
            try
            {
                var root = GetPart(slide.PartName).Current(_edits).Root;
                if (root == null || root.Name.LocalName != "sld" || !A(root, "g").Equals(slide.Id, StringComparison.OrdinalIgnoreCase)) continue;
                var ns = root.Name.Namespace;
                foreach (var layer in root.Elements().Where(element => element.Name.LocalName == "sldLayerLst").SelectMany(list => list.Elements())
                    .Where(element => element.Name == ns + "sldLayer" || element.Name == ns + "feedBackLayer"))
                {
                    var layerId = A(layer, "g");
                    var models = slide.Layers.Where(item => item.Id.Equals(layerId, StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (models.Length != 1 || !Guid.TryParseExact(layerId, "D", out var parsed) || parsed == Guid.Empty) continue;
                    var lists = layer.Elements().Where(element => element.Name.LocalName == "trigLst").ToArray();
                    if (lists.Length > 1) continue;
                    var starts = new List<StoryPreviewLayerStartAction>(); var notRun = new List<string>(); var blocked = false;
                    var ends = new List<StoryPreviewLayerEndAction>();
                    var triggers = lists.Length == 0 ? [] : lists[0].Elements().ToArray();
                    // Storyline keeps trigger ids when a layer is copied (the dice game's layers share them), so uniqueness is
                    // checked within the layer: its start actions run by position, never looked up by id.
                    var layerTriggerIds = triggers.Select(trigger => A(trigger, "g")).Where(id => id.Length > 0).ToArray();
                    for (var order = 0; order < triggers.Length; order++)
                    {
                        var trigger = triggers[order];
                        if (TryClosedStoredNumberAction(trigger, ns, layerTriggerIds, numbers, "OnStart", out var number))
                            starts.Add(new StoryPreviewLayerStartAction(number.TriggerId, order, number.VariableName, number.Operation, number.Literal));
                        else if (TryClosedStoredBooleanAction(trigger, ns, layerTriggerIds, booleans, "OnStart", out var value))
                            starts.Add(new StoryPreviewLayerStartAction(value.TriggerId, order, value.VariableName, BooleanValue: value.Value));
                        else if (TryClosedStoredTextCopy(trigger, ns, layerTriggerIds, texts, "OnStart", out var copy))
                            starts.Add(new StoryPreviewLayerStartAction(copy.TriggerId, order, copy.TargetName, CopySourceVariableName: copy.SourceName));
                        else if (TryClosedLayerEndAction(slide, layerId, trigger, ns, layerTriggerIds, order, conditionNumbers, conditionBooleans, conditionTexts, out var end))
                            ends.Add(end);
                        else
                        {
                            var data = trigger.Elements().Where(element => element.Name.LocalName == "data").ToArray();
                            if (data.Length != 1) { blocked = true; break; }
                            var eventName = A(data[0], "event"); var action = A(data[0], "action");
                            if (eventName == "OnStart" && (action.Length == 0 || LayerStartBlockingActions.Contains(action))) { blocked = true; break; }
                            notRun.Add(eventName == "OnStart" ? action : $"{action} ({eventName})");
                        }
                    }
                    if (blocked) continue;
                    // Feedback layers are usually stored with an empty name and their label in defaultName ("Correct").
                    var name = models[0].Name.Trim().Length > 0 ? models[0].Name : A(layer, "defaultName").Trim();
                    result.Add(new StoryPreviewLayer(slide.PartName, models[0].Id, name.Length > 0 ? name : "Feedback", A(layer, "stop") == "true",
                        A(layer, "modal") != "false", A(layer, "hideAllInheritable") == "true", starts.AsReadOnly(),
                        notRun.Distinct(StringComparer.Ordinal).ToArray(), layer.Name.LocalName == "feedBackLayer",
                        LayerTimelineMilliseconds(layer, models[0]), ends.AsReadOnly()));
                }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException)
            {
                // An unclosed slide contributes no layer.
            }
        }
        return result.AsReadOnly();
    }

    /// <summary>
    /// The closed Show layer or Hide this layer action on a click owner: enabled, unconditional, in the reduced
    /// (<c>slide</c>/<c>scene</c>/<c>sldLayer</c>) or native spelling. A show names a layer of the same slide that
    /// <see cref="GetPreviewLayers"/> can show; a hide (<c>actSubType="me"</c>) is on an object of a regular layer and
    /// names no layer or its own.
    /// </summary>
    private static bool TryClosedLayerAction(StoredOwnerTrigger item, IReadOnlyDictionary<string, StoryPreviewLayer> layers,
        out StoryPreviewObjectLayerAction layerAction)
    {
        layerAction = null!;
        var trigger = item.Trigger; var ns = item.Namespace;
        if (trigger.Name != ns + "trig" || !IsClosedNumberActionTriggerElement(trigger)) return false;
        var id = A(trigger, "g");
        if (item.TriggerIds.Count(other => other.Equals(id, StringComparison.OrdinalIgnoreCase)) != 1) return false;
        var children = trigger.Elements().ToArray();
        if (children.Length != 2 || children[0].Name != ns + "data" || children[1].Name != ns + "condLst" || children[1].HasElements
            || children[1].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration)) return false;
        var data = children[0];
        if (data.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration
                && (attribute.Name.Namespace != XNamespace.None || !NavigationDataAttributes.Contains(attribute.Name.LocalName)))
            || A(data, "enabled") != "true" || A(data, "event") != "OnClick"
            || data.Attribute("NavigationIntent") is { Value: not "Unspecified" } || data.Attribute("NavigationState") is { Value: not "None" }) return false;
        var kind = (A(data, "action"), A(data, "actSubType")) switch
        {
            ("showSubSlide", "next" or "spec") => StoryPreviewLayerActionKind.Show,
            ("hideSubSlide", "me" or "spec") => StoryPreviewLayerActionKind.Hide,
            _ => (StoryPreviewLayerActionKind?)null
        };
        if (kind == null) return false;

        var dataChildren = data.Elements().ToArray();
        if (dataChildren.Any(element => element.Name.Namespace != ns)) return false;
        var names = dataChildren.Select(element => element.Name.LocalName).ToArray();
        // Round 80: also Storyline 3.130's own save of it (IsNativeDataSequence, IsInertClickDataChild, IsInertClickOperand).
        if (IsNativeDataSequence(names))
        {
            foreach (var child in dataChildren.Where(element => element.Name.LocalName is not ("sldLayer" or "other")))
                if (!IsInertClickDataChild(child, ns)) return false;
            if (!IsInertClickOperand(dataChildren.Single(element => element.Name.LocalName == "other"), ns, allowBrowserOptions: true)) return false;
        }
        else if (!names.SequenceEqual(["slide", "scene", "sldLayer"]) || dataChildren[0].HasElements || dataChildren[1].HasElements
            || dataChildren[0].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration)
            || dataChildren[1].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration)) return false;

        var target = dataChildren.Single(element => element.Name.LocalName == "sldLayer");
        var attributes = target.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).ToArray();
        if (target.HasElements || attributes.Any(attribute => attribute.Name.Namespace != XNamespace.None)) return false;
        StoryPreviewLayer? layer; var leftover = false;
        if (kind == StoryPreviewLayerActionKind.Show)
        {
            if (attributes.Length != 1 || attributes[0].Name.LocalName != "showG") return false;
            layers.TryGetValue(item.Slide.PartName + "\0" + attributes[0].Value.ToLowerInvariant(), out layer);
            if (layer is { IsQuizFeedback: true }) return false;
        }
        else if (A(data, "actSubType") == "spec")
        {
            // Round 72: hiding a named layer of the slide (Storyline writes actSubType="spec" with hideG), from a base
            // object or a layer object.
            if (attributes.Length != 1 || attributes[0].Name.LocalName != "hideG") return false;
            layers.TryGetValue(item.Slide.PartName + "\0" + attributes[0].Value.ToLowerInvariant(), out layer);
            if (layer is { IsQuizFeedback: true }) return false;
        }
        else
        {
            if (item.Owner.LayerId.Length == 0 || attributes.Length > 1
                || attributes.Length == 1 && (attributes[0].Name.LocalName != "hideG" || !Guid.TryParseExact(attributes[0].Value, "D", out _))) return false;
            // Round 95: a hideG that is not the owner's own layer is a leftover (actSubType "me" names this layer). The Jeopardy
            // game's and Sample Quiz Module 2's 20 Incorrect layers name their Correct layer, copied with the trigger; the
            // battleship game's 14 name nothing on the slide. Which layer Storyline hides then is not known here, so the
            // click runs only when it then leaves the slide (ClosedObjectClickOwners), where either reading ends the same.
            leftover = attributes.Length == 1 && !attributes[0].Value.Equals(item.Owner.LayerId, StringComparison.OrdinalIgnoreCase);
            layers.TryGetValue(item.Slide.PartName + "\0" + item.Owner.LayerId.ToLowerInvariant(), out layer);
        }
        if (layer == null) return false;
        layerAction = new StoryPreviewObjectLayerAction(kind.Value, layer.LayerId, layer.LayerName, id, item.Order, leftover);
        return true;
    }

    private Dictionary<string, StoryPreviewLayer> PreviewLayerMap() =>
        GetPreviewLayers().ToDictionary(layer => layer.SlidePartName + "\0" + layer.LayerId.ToLowerInvariant(), StringComparer.Ordinal);
}

public sealed partial class StoryPreviewSession
{
    private Dictionary<string, StoryPreviewLayer> _previewLayers = new(StringComparer.Ordinal);
    private IReadOnlyList<(string SlidePartName, string ObjectId, StoryPreviewObjectLayerAction Action)> _storedObjectLayerActions = [];
    private readonly List<string> _visibleLayers = [];
    // The stored click owners, by slide part and object id. An owner with a stale parentG is not marked editable in the
    // editor (CanEditBounds), yet it is a top-level object whose click the preview runs.
    private HashSet<string> _storedClickOwnerIds = new(StringComparer.Ordinal);
    // Layer objects' windows on their layer's timeline, and when each visible layer was shown (preview clock).
    private Dictionary<string, (double Start, double End)> _layerWindows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _layerShownAt = new(StringComparer.Ordinal);
    private long _layerChangeSequence;

    /// <summary>The layers the preview can show on any slide.</summary>
    public int PreviewLayerCount => _previewLayers.Count;

    /// <summary>The stored click Show layer and Hide this layer actions the preview runs.</summary>
    public int StoredObjectLayerActionCount => _storedObjectLayerActions.Count;

    /// <summary>The layers visible on the current slide, bottom to top. Every visit starts with none.</summary>
    public IReadOnlyList<StoryPreviewLayer> VisibleLayers =>
        _visibleLayers.Select(id => _previewLayers[_slides[_current].PartName + "\0" + id]).ToArray();

    private void InitializeLayers(StoryProject project, IReadOnlyList<StoryPreviewObjectClickOwner> owners)
    {
        _storedClickOwnerIds = owners.Select(owner => owner.SlidePartName + "\0" + owner.ObjectId.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        _layerWindows = owners.Where(owner => owner.LayerId.Length > 0).ToDictionary(owner => owner.SlidePartName + "\0" + owner.ObjectId.ToLowerInvariant(),
            owner => (owner.LayerWindowStartMs, owner.LayerWindowEndMs), StringComparer.Ordinal);
        var layers = project.GetPreviewLayers();
        if (layers.Count > 512) return;
        _previewLayers = layers.ToDictionary(layer => layer.SlidePartName + "\0" + layer.LayerId.ToLowerInvariant(), StringComparer.Ordinal);
        // Round 91: the slide-start Show layer actions the preview runs.
        var startShows = project.GetPreviewSlideStartLayerShows()
            .Where(show => _previewLayers.ContainsKey(show.SlidePartName + "\0" + show.LayerId.ToLowerInvariant())).ToArray();
        _slideStartLayerShows = startShows.Length > 512 ? [] : startShows;
        var actions = owners.SelectMany(owner => (owner.LayerActions ?? []).Select(action => (owner.SlidePartName, owner.ObjectId, action))).ToArray();
        _storedObjectLayerActions = actions.Length > 256 ? [] : actions;
    }

    /// <summary>The preview time since a visible layer was shown on this visit (its own timeline position), or null.</summary>
    public double? LayerElapsedMilliseconds(string layerId) =>
        _layerShownAt.TryGetValue(layerId.ToLowerInvariant(), out var shownAt) ? Math.Max(0, _elapsed - shownAt) : null;

    /// <summary>
    /// Whether a click on this object reaches it now: an object of a layer only while that layer is visible and the
    /// layer's own timeline (preview time since it was shown) is inside the object's window; a base object only while no
    /// visible layer blocks the base or hides its objects.
    /// </summary>
    public bool IsObjectReachable(StoryObject target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var part = _slides[_current].PartName;
        if (!IsStateClickable(target)) return false;
        if (target.LayerId.Length > 0)
        {
            if (!_visibleLayers.Contains(target.LayerId.ToLowerInvariant()) || LayerElapsedMilliseconds(target.LayerId) is not { } local) return false;
            return !_layerWindows.TryGetValue(part + "\0" + target.Id.ToLowerInvariant(), out var window) || local >= window.Start && local <= window.End;
        }
        return !_visibleLayers.Select(id => _previewLayers[part + "\0" + id]).Any(layer => layer.BlocksBase || layer.HidesBaseObjects);
    }

    // Applies one click's layer actions to copies of the visible layers and values, in source order. A show hides the
    // other layers first when the layer says so, then runs the layer's closed start actions.
    private void ApplyLayerActions(StoryPreviewObjectActivation activation, List<string> visible, Dictionary<string, double> numbers,
        Dictionary<string, bool> booleans, Dictionary<string, string> texts, List<StoryPreviewLayerChange> changes, ref long sequence,
        Dictionary<string, double> shownAt)
    {
        foreach (var (_, _, action) in _storedObjectLayerActions.Where(item => item.SlidePartName == activation.SlidePartName
            && item.ObjectId.Equals(activation.ObjectId, StringComparison.OrdinalIgnoreCase)).OrderBy(item => item.Action.Order))
        {
            var key = action.LayerId.ToLowerInvariant();
            var layer = _previewLayers[activation.SlidePartName + "\0" + key];
            if (action.Kind == StoryPreviewLayerActionKind.Hide)
            {
                if (visible.Remove(key)) changes.Add(new StoryPreviewLayerChange(++sequence, layer.LayerId, layer.LayerName, false, [], []));
                continue;
            }
            ShowLayer(activation.SlidePartName, layer, visible, numbers, booleans, texts, changes, ref sequence, shownAt);
        }
    }

    // Shows one layer on copies of the state: hides the others when it says so, then runs its closed start actions.
    private void ShowLayer(string slidePartName, StoryPreviewLayer layer, List<string> visible, Dictionary<string, double> numbers,
        Dictionary<string, bool> booleans, Dictionary<string, string> texts, List<StoryPreviewLayerChange> changes, ref long sequence,
        Dictionary<string, double> shownAt)
    {
        {
            var key = layer.LayerId.ToLowerInvariant();
            var hidden = new List<string>();
            if (layer.HidesOtherLayers)
                foreach (var other in visible.Where(id => id != key).ToArray()) { visible.Remove(other); hidden.Add(_previewLayers[slidePartName + "\0" + other].LayerName); }
            visible.Remove(key); visible.Add(key); shownAt[key] = _elapsed;
            var started = new List<string>();
            foreach (var start in layer.StartActions.OrderBy(item => item.Order))
                started.Add(ApplyStartAction(start, $"Layer {layer.LayerName}'s start action", numbers, booleans, texts));
            changes.Add(new StoryPreviewLayerChange(++sequence, layer.LayerId, layer.LayerName, true, hidden.AsReadOnly(), started.AsReadOnly()));
        }
    }

    private static IReadOnlyDictionary<string, double> ReadOnlyNumbers(Dictionary<string, double> values) => new ReadOnlyDictionary<string, double>(values);

    // Applies one closed variable action to copies of the values and describes it, as "Add 1: Score from 3 to 4".
    private static string ApplyStartAction(StoryPreviewLayerStartAction start, string owner, Dictionary<string, double> numbers,
        Dictionary<string, bool> booleans, Dictionary<string, string> texts)
    {
        static string N(double value) => value.ToString("0.################", CultureInfo.InvariantCulture);
        static string T(bool value) => value ? "True" : "False";
        if (start.NumberOperation is { } operation)
        {
            if (!numbers.TryGetValue(start.VariableName, out var before)) throw new InvalidOperationException("An action names a variable outside the preview's Number state.");
            var after = StoryNumberOperations.Apply(operation, before, start.NumberLiteral);
            if (!double.IsFinite(after)) throw new InvalidOperationException($"{owner} would make {start.VariableName} non-finite.");
            numbers[start.VariableName] = after;
            return $"{StoryNumberOperations.Verb(operation)} {N(start.NumberLiteral)}: {start.VariableName} from {N(before)} to {N(after)}";
        }
        if (start.BooleanValue is { } value)
        {
            if (!booleans.TryGetValue(start.VariableName, out var before)) throw new InvalidOperationException("An action names a variable outside the preview's True/False state.");
            booleans[start.VariableName] = value;
            return $"Set {T(value)}: {start.VariableName} from {T(before)} to {T(value)}";
        }
        if (start.CopySourceVariableName is not { } source || !texts.TryGetValue(start.VariableName, out var previous) || !texts.TryGetValue(source, out var copied))
            throw new InvalidOperationException("An action names a variable outside the preview's Text state.");
        texts[start.VariableName] = copied;
        return $"Copy {source}: {start.VariableName} from \"{previous}\" to \"{copied}\"";
    }

    /// <summary>The quiz feedback layers of the current slide, in source order.</summary>
    public IReadOnlyList<StoryPreviewLayer> QuizFeedbackLayers =>
        _previewLayers.Values.Where(layer => layer.IsQuizFeedback && layer.SlidePartName == _slides[_current].PartName).ToArray();

    /// <summary>
    /// Shows one quiz feedback layer of the current slide, as if the question had been submitted with that result. The
    /// preview does not grade answers, count attempts or record quiz results; the caller chooses the outcome. The layer
    /// hides the others when it says so and runs its closed start actions; its buttons then become reachable. Refused
    /// (null, nothing changes) while another feedback layer is visible or when a start action would be non-finite.
    /// </summary>
    public StoryPreviewLayerChange? TryShowQuizFeedback(string layerId)
    {
        ArgumentNullException.ThrowIfNull(layerId);
        var part = _slides[_current].PartName;
        if (!_previewLayers.TryGetValue(part + "\0" + layerId.ToLowerInvariant(), out var layer) || !layer.IsQuizFeedback
            || _visibleLayers.Any(id => _previewLayers[part + "\0" + id].IsQuizFeedback)) return null;
        return CommitShowLayer(part, layer); // StoryPreviewManualControls.cs, shared with a layer shown by hand (round 84)
    }
}
