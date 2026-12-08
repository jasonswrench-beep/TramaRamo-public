namespace TramaRamo.Core;

public sealed record StoryPreviewObjectNumberDispatchResult(
    int ObservationsDrained,
    int NumberActionsApplied,
    IReadOnlyDictionary<string, double> NumberValues,
    IReadOnlyList<StoryPreviewObjectNumberChange> Changes,
    IReadOnlyList<StoryPreviewBooleanChange>? BooleanChanges = null,
    StoryPreviewObjectClickJump? Jump = null,
    IReadOnlyList<StoryPreviewTextChange>? TextChanges = null,
    IReadOnlyList<StoryPreviewLayerChange>? LayerChanges = null,
    IReadOnlyList<StoryPreviewStateChange>? StateChanges = null,
    StoryPreviewObjectClickJump? JumpNotTaken = null);

public sealed partial class StoryPreviewSession
{
    private IReadOnlyList<StoryPreviewObjectClickJump> _storedObjectClickJumps = [];

    /// <summary>The stored object click jumps the preview runs after a click's variable actions.</summary>
    public int StoredObjectClickJumpCount => _storedObjectClickJumps.Count;

    /// <summary>
    /// Evaluates the activation FIFO only against the closed stored direct
    /// object-owned OnClick Number Add, Subtract or Set Literal candidates captured with this
    /// session. Success drains only that FIFO and atomically replaces detached
    /// Number state. A closed click jump on the last activation then navigates (round 27).
    /// Rejection retains both observations and prior state.
    /// </summary>
    public StoryPreviewObjectNumberDispatchResult DispatchStoredObjectNumberAdds(int actionBudget = 64)
    {
        var observations = _objectActivations.ToArray();
        // A click that jumps leaves the slide, so it must be the last pending activation and belong to the current slide.
        // Checked before anything changes, so a rejection keeps the observations and the prior state.
        StoryPreviewObjectClickJump? jump = null;
        for (var index = 0; index < observations.Length; index++)
        {
            var activation = observations[index];
            var found = _storedObjectClickJumps.FirstOrDefault(item => item.SlidePartName == activation.SlidePartName
                && item.ObjectId.Equals(activation.ObjectId, StringComparison.OrdinalIgnoreCase));
            if (found == null) continue;
            if (index != observations.Length - 1)
                throw new InvalidOperationException("A click that jumps to another slide must be the last pending object activation.");
            if (!StringComparer.Ordinal.Equals(_slides[_current].PartName, activation.SlidePartName))
                throw new InvalidOperationException("A click that jumps to another slide must belong to the current slide.");
            jump = found;
        }
        var destination = jump == null ? null : _projectSlides.SingleOrDefault(slide => slide.PartName == jump.DestinationSlidePartName)
            ?? throw new InvalidOperationException("The click's jump destination is not in this preview.");
        var evaluation = _objectNumberEvaluator.Evaluate(
            observations, _storedObjectNumberRules, _numberValues, actionBudget);
        // True/False Sets on the same activations, in activation then source order. Applied to a copy and committed
        // together with the Number state, so a rejection above leaves both unchanged.
        var booleanChanges = new List<StoryPreviewBooleanChange>();
        var booleans = new Dictionary<string, bool>(_booleanValues, StringComparer.OrdinalIgnoreCase);
        foreach (var activation in observations)
            ApplyBooleanRules(_storedObjectBooleanRules.Where(rule => rule.SlidePartName == activation.SlidePartName
                && rule.ObjectId.Equals(activation.ObjectId, StringComparison.OrdinalIgnoreCase)), activation.Sequence, booleanChanges, booleans);
        var textChanges = new List<StoryPreviewTextChange>();
        var texts = new Dictionary<string, string>(_textValues, StringComparer.OrdinalIgnoreCase);
        foreach (var activation in observations)
            foreach (var copy in _storedObjectTextCopies.Where(rule => rule.SlidePartName == activation.SlidePartName
                && rule.ObjectId.Equals(activation.ObjectId, StringComparison.OrdinalIgnoreCase)))
            {
                if (!texts.TryGetValue(copy.TargetVariableName, out var previous) || !texts.TryGetValue(copy.SourceVariableName, out var value))
                    throw new InvalidOperationException("A stored Text copy names a variable outside the preview's Text state.");
                texts[copy.TargetVariableName] = value;
                textChanges.Add(new StoryPreviewTextChange(activation.Sequence, activation.SlidePartName, activation.ObjectId, copy.TargetVariableName,
                    previous, value, copy.TriggerId, copy.Order, copy.SourceVariableName));
            }
        // Layer shows and hides for the same activations, after their variable actions; a shown layer's start actions
        // change copies of the values, so a rejection here also leaves everything unchanged.
        var visible = new List<string>(_visibleLayers); var numbers = new Dictionary<string, double>(evaluation.Values, StringComparer.OrdinalIgnoreCase);
        var layerChanges = new List<StoryPreviewLayerChange>(); var layerSequence = _layerChangeSequence;
        var shownAt = new Dictionary<string, double>(_layerShownAt, StringComparer.Ordinal);
        foreach (var activation in observations)
        {
            if (_storedObjectLayerActions.Any(item => item.SlidePartName == activation.SlidePartName && item.ObjectId.Equals(activation.ObjectId, StringComparison.OrdinalIgnoreCase))
                && !StringComparer.Ordinal.Equals(_slides[_current].PartName, activation.SlidePartName))
                throw new InvalidOperationException("A click that shows or hides a layer must belong to the current slide.");
            ApplyLayerActions(activation, visible, numbers, booleans, texts, layerChanges, ref layerSequence, shownAt);
        }
        var states = new Dictionary<string, string>(_objectStates, StringComparer.Ordinal); var stateChanges = new List<StoryPreviewStateChange>();
        foreach (var activation in observations) ApplyStateChanges(activation, states, stateChanges);
        // Round 89: the current slide's "when variable changes" Change state actions, for the values this click changed
        // (its layers' start actions included), before a conditional jump reads the states.
        var variableChange = ApplyVariableChangeStateChanges(_slides[_current].PartName, _numberValues, _booleanValues, _textValues,
            numbers, booleans, texts, states);
        // Round 85: a conditional jump runs only when its conditions hold on the values and states after the click's other
        // actions (it is the owner's last trigger); otherwise the click stays on the slide.
        StoryPreviewObjectClickJump? notTaken = null;
        if (jump is { IsConditional: true } && !PreviewConditionsHold(jump.Conditions, jump.StateConditions, jump.AnyOf, numbers, booleans, texts,
                id => PreviewStateOf(jump.SlidePartName, id, states)))
        {
            notTaken = jump; jump = null; destination = null;
        }
        _objectActivations.Clear();
        _objectStates.Clear(); foreach (var pair in states) _objectStates[pair.Key] = pair.Value;
        _numberValues = layerChanges.Count == 0 ? evaluation.Values : ReadOnlyNumbers(numbers); _booleanValues = ReadOnly(booleans);
        _textValues = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(texts);
        _visibleLayers.Clear(); _visibleLayers.AddRange(visible); _layerChangeSequence = layerSequence;
        _layerShownAt.Clear(); foreach (var id in visible) _layerShownAt[id] = shownAt[id];
        AfterLayersChanged(layerChanges);
        RecordVariableChange(variableChange);
        // The jump runs last, after the variable values are committed, so the destination's slide-start actions see them.
        if (destination != null) NavigateTo(destination);
        return new StoryPreviewObjectNumberDispatchResult(observations.Length, evaluation.Changes.Count,
            _numberValues, evaluation.Changes, booleanChanges.AsReadOnly(), jump, textChanges.AsReadOnly(), layerChanges.AsReadOnly(), stateChanges.AsReadOnly(), notTaken);
    }
}
