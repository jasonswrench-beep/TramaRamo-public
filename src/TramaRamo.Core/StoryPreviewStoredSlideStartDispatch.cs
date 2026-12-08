using System.Collections.ObjectModel;

namespace TramaRamo.Core;

/// <summary>One transient True/False Set applied by a stored action.</summary>
public sealed record StoryPreviewBooleanChange(
    long EventSequence,
    string SlidePartName,
    string ObjectId,
    string VariableName,
    bool PreviousValue,
    bool Value,
    string RuleId,
    int RuleOrder);

/// <summary>
/// What the stored slide-start actions did on one slide visit: the Number and True/False changes, each in source order,
/// or the reason they were blocked (then no value of either kind changed).
/// </summary>
public sealed record StoryPreviewSlideStartResult(
    long EventSequence,
    string SlidePartName,
    string SlideName,
    IReadOnlyList<StoryPreviewNumberChange> Changes,
    string? BlockedReason,
    IReadOnlyList<StoryPreviewBooleanChange> BooleanChanges,
    IReadOnlyList<StoryPreviewTextChange>? TextChanges = null,
    IReadOnlyList<StoryPreviewStateChange>? StateChanges = null,
    StoryPreviewSlideStartJump? StartJump = null,
    bool StartJumpTaken = false,
    string? StartJumpNote = null,
    IReadOnlyList<StoryPreviewLayerChange>? LayerChanges = null,
    bool ElseTaken = false);

public sealed partial class StoryPreviewSession
{
    private readonly StoryPreviewSyntheticNumberAddEvaluator _slideStartNumberEvaluator;
    private readonly IReadOnlyList<StoryPreviewNumberAddRule> _storedSlideStartNumberRules;
    private readonly IReadOnlyList<StoryPreviewStoredBooleanCandidate> _storedSlideStartBooleanRules;
    private readonly IReadOnlyList<StoryPreviewStoredBooleanCandidate> _storedObjectBooleanRules;
    private readonly Queue<StoryPreviewSlideStartResult> _slideStartResults = [];
    private IReadOnlyDictionary<string, bool> _booleanValues;

    /// <summary>Transient True/False values of the mapped user True/False variables; stored defaults never change.</summary>
    public IReadOnlyDictionary<string, bool> BooleanValues => _booleanValues;

    /// <summary>The closed stored slide-owned OnStart Number Add, Subtract and Set Literal actions captured with this session.</summary>
    public int StoredSlideStartNumberActionCount => _storedSlideStartNumberRules.Count;

    /// <summary>The closed stored slide-owned OnStart True/False Set Literal actions captured with this session.</summary>
    public int StoredSlideStartBooleanActionCount => _storedSlideStartBooleanRules.Count;

    /// <summary>The closed stored object OnClick True/False Set Literal actions captured with this session.</summary>
    public int StoredObjectBooleanActionCount => _storedObjectBooleanRules.Count;

    /// <summary>
    /// Explicit opt-in, off by default. While on, every later slide visit (navigation, Back, or a dispatched route)
    /// runs that slide's stored slide-start Number and True/False actions when its timeline starts, before any
    /// timeline-end action can read the values. Switching it on does not re-run the current visit. The TimelineStart
    /// observation stays queued for the other dispatchers.
    /// </summary>
    public bool RunStoredSlideStartActions { get; set; }

    public int PendingSlideStartResults => _slideStartResults.Count;

    public IReadOnlyList<StoryPreviewSlideStartResult> DrainSlideStartResults()
    {
        var result = _slideStartResults.ToArray(); _slideStartResults.Clear(); return result;
    }

    private static IReadOnlyDictionary<string, bool> InitialBooleanValues(StoryProject project)
    {
        var values = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var variable in project.Variables)
        {
            if (!StoryProject.IsBooleanVariableType(variable.DataType) || !variable.Kind.Equals("user", StringComparison.OrdinalIgnoreCase)
                || !project.CanReadVariableDefault(variable.Name)) continue;
            var value = variable.Value.Trim();
            if (!(value.Equals("true", StringComparison.OrdinalIgnoreCase) || value.Equals("false", StringComparison.OrdinalIgnoreCase))
                || !values.TryAdd(variable.Name, value.Equals("true", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Mapped preview True/False variables must have distinct names and true or false defaults.");
        }
        return ReadOnly(values);
    }

    private static IReadOnlyDictionary<string, bool> ReadOnly(Dictionary<string, bool> values) =>
        new ReadOnlyDictionary<string, bool>(new Dictionary<string, bool>(values, StringComparer.OrdinalIgnoreCase));

    // Applies True/False Sets in order to a working copy, which the caller commits.
    private Dictionary<string, bool> ApplyBooleanRules(IEnumerable<StoryPreviewStoredBooleanCandidate> rules, long sequence,
        List<StoryPreviewBooleanChange> changes, Dictionary<string, bool>? values = null)
    {
        values ??= new Dictionary<string, bool>(_booleanValues, StringComparer.OrdinalIgnoreCase);
        foreach (var rule in rules)
        {
            if (!values.TryGetValue(rule.VariableName, out var before))
                throw new InvalidOperationException("A stored True/False action names a variable outside the mapped preview state.");
            values[rule.VariableName] = rule.Value;
            changes.Add(new StoryPreviewBooleanChange(sequence, rule.SlidePartName, rule.ObjectId, rule.VariableName, before, rule.Value,
                rule.TriggerId, rule.Order));
        }
        return values;
    }

    private void ApplyStoredSlideStartActions(StoryPreviewEvent start)
    {
        if (!RunStoredSlideStartActions || start.Kind != StoryPreviewEventKind.TimelineStart) return;
        var rules = _storedSlideStartNumberRules.Where(rule => rule.SlidePartName == start.SlidePartName).ToArray();
        var booleanRules = _storedSlideStartBooleanRules.Where(rule => rule.SlidePartName == start.SlidePartName).ToArray();
        var textRules = _storedSlideStartTextCopies.Where(rule => rule.SlidePartName == start.SlidePartName).ToArray();
        var hasStates = _slideStartStateChanges.Any(rule => rule.SlidePartName == start.SlidePartName);
        var startJump = _slideStartJumps.FirstOrDefault(rule => rule.SlidePartName == start.SlidePartName);
        var hasShows = _slideStartLayerShows.Any(show => show.SlidePartName == start.SlidePartName);
        if (rules.Length == 0 && booleanRules.Length == 0 && textRules.Length == 0 && !hasStates && startJump == null && !hasShows) return;
        var slideName = _slides[_current].Name;
        StoryPreviewSlideStartResult result;
        try
        {
            // Round 85: the slide's start Change state actions first (they come before its variable actions in source order).
            var states = new Dictionary<string, string>(_objectStates, StringComparer.Ordinal); var stateChanges = new List<StoryPreviewStateChange>();
            ApplySlideStartStateChanges(start.SlidePartName, states, stateChanges);
            // Round 91: the slide's start Show layer actions, after its start Change state actions and before its variable
            // actions, reading the values as the visit began.
            var visible = new List<string>(_visibleLayers); var shownAt = new Dictionary<string, double>(_layerShownAt, StringComparer.Ordinal);
            var layerChanges = new List<StoryPreviewLayerChange>(); var layerSequence = _layerChangeSequence;
            ApplySlideStartLayerShows(start.SlidePartName, states, visible, shownAt, layerChanges, ref layerSequence);
            var evaluation = rules.Length == 0 ? new StoryPreviewNumberEvaluation(_numberValues, [])
                : _slideStartNumberEvaluator.Evaluate([start], rules, _numberValues);
            var booleanChanges = new List<StoryPreviewBooleanChange>();
            var booleans = ApplyBooleanRules(booleanRules, start.Sequence, booleanChanges);
            // Round 58: Text copies, in source order, read the values as each copy runs.
            var texts = new Dictionary<string, string>(_textValues, StringComparer.OrdinalIgnoreCase); var textChanges = new List<StoryPreviewTextChange>();
            foreach (var copy in textRules)
            {
                if (!texts.TryGetValue(copy.TargetVariableName, out var previous) || !texts.TryGetValue(copy.SourceVariableName, out var value))
                    throw new InvalidOperationException("A stored Text copy names a variable outside the preview's Text state.");
                texts[copy.TargetVariableName] = value;
                textChanges.Add(new StoryPreviewTextChange(start.Sequence, start.SlidePartName, "", copy.TargetVariableName, previous, value, copy.TriggerId, copy.Order, copy.SourceVariableName));
            }
            // Round 89: the slide's "when variable changes" Change state actions, for the values its start actions changed;
            // they are reported with the start's own state changes.
            _ = ApplyVariableChangeStateChanges(start.SlidePartName, _numberValues, _booleanValues, _textValues, evaluation.Values, booleans, texts,
                states, stateChanges);
            _numberValues = evaluation.Values; _booleanValues = ReadOnly(booleans); _textValues = new ReadOnlyDictionary<string, string>(texts);
            _objectStates.Clear(); foreach (var pair in states) _objectStates[pair.Key] = pair.Value;
            if (layerChanges.Count > 0)
            {
                _visibleLayers.Clear(); _visibleLayers.AddRange(visible); _layerChangeSequence = layerSequence;
                _layerShownAt.Clear(); foreach (var id in visible) _layerShownAt[id] = shownAt[id];
                AfterLayersChanged(layerChanges);
            }
            // Round 88: the slide's own start jump comes last in its list; its conditions read the values just committed.
            // Round 97: when they do not hold, its Else branch runs instead.
            var taken = false; var elseTaken = false; string? note = null;
            if (startJump != null)
            {
                taken = PreviewConditionsHold(startJump.Conditions, startJump.StateConditions, startJump.AnyOf, _numberValues, _booleanValues, _textValues,
                    objectId => PreviewStateOf(start.SlidePartName, objectId, _objectStates));
                elseTaken = !taken && startJump.Else != null;
                if ((taken || elseTaken) && _startJumpDepth >= 16) { taken = false; elseTaken = false; note = "stopped after 16 slide-start jumps in a row"; }
            }
            result = new(start.Sequence, start.SlidePartName, slideName, evaluation.Changes, null, booleanChanges.AsReadOnly(), textChanges.AsReadOnly(),
                stateChanges.AsReadOnly(), startJump, taken, note, layerChanges.AsReadOnly(), elseTaken);
        }
        catch (InvalidOperationException error)
        {
            result = new(start.Sequence, start.SlidePartName, slideName, [], error.Message, []);
        }
        if (_slideStartResults.Count == 100) _slideStartResults.Dequeue();
        _slideStartResults.Enqueue(result);
        var destination = result.StartJumpTaken ? result.StartJump?.DestinationSlidePartName : result.ElseTaken ? result.StartJump?.Else?.DestinationSlidePartName : null;
        if (destination != null)
        {
            _startJumpDepth++;
            try { NavigateTo(_projectSlides.Single(slide => slide.PartName == destination)); }
            finally { _startJumpDepth--; }
        }
    }
}
