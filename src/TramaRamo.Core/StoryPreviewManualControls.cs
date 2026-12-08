using System.Collections.ObjectModel;
using System.Globalization;

namespace TramaRamo.Core;

public enum StoryPreviewManualVariableKind { Number, TrueFalse, Text }

/// <summary>One variable the preview tracks, which the person can set by hand.</summary>
public sealed record StoryPreviewManualVariable(string Name, StoryPreviewManualVariableKind Kind, string Value);

/// <summary>A value set by hand, as "RandomNumber from 0 to 4"; the values are shown as the preview lists them.</summary>
public sealed record StoryPreviewManualValueChange(string VariableName, StoryPreviewManualVariableKind Kind, string PreviousValue, string Value);

/// <summary>
/// Round 84: controls a person drives by hand, for what the preview does not run itself. A course can set a variable from
/// JavaScript (the dice game's die roll, <c>Math.random</c> into <c>SetVar("RandomNumber")</c>) or show a layer from a
/// trigger the preview does not run (its OnMediaComplete show). Setting the value or showing the layer by hand lets the
/// rest of the chain run: the layer's start actions, its timeline, and its timeline-end actions. Everything stays in
/// transient preview state; the project is unchanged. Setting a value runs the slide's "when variable changes" Change
/// state actions (round 89) and no other trigger.
/// </summary>
public sealed partial class StoryPreviewSession
{
    private const int ManualTextLimit = 4096;

    /// <summary>Every variable the preview tracks: Number, then True/False, then Text, each by name.</summary>
    public IReadOnlyList<StoryPreviewManualVariable> ManualVariables =>
        _numberValues.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
            .Select(item => new StoryPreviewManualVariable(item.Key, StoryPreviewManualVariableKind.Number, FormatNumber(item.Value)))
            .Concat(_booleanValues.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
                .Select(item => new StoryPreviewManualVariable(item.Key, StoryPreviewManualVariableKind.TrueFalse, item.Value ? "True" : "False")))
            .Concat(_textValues.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
                .Select(item => new StoryPreviewManualVariable(item.Key, StoryPreviewManualVariableKind.Text, item.Value)))
            .ToArray();

    /// <summary>The regular (not quiz feedback) layers of the current slide the preview can show, in source order.</summary>
    public IReadOnlyList<StoryPreviewLayer> ManualLayers =>
        _previewLayers.Values.Where(layer => !layer.IsQuizFeedback && layer.SlidePartName == _slides[_current].PartName).ToArray();

    /// <summary>
    /// Sets a tracked variable by hand. A Number takes a finite number in invariant form ("4", "-2.5"); a True/False takes
    /// "True" or "False" (any case); a Text takes any text up to 4,096 characters. Null (nothing changes) for a variable
    /// the preview does not track or a value of the wrong form.
    /// </summary>
    public StoryPreviewManualValueChange? TrySetVariableByHand(string variableName, string value)
    {
        ArgumentNullException.ThrowIfNull(variableName); ArgumentNullException.ThrowIfNull(value);
        if (Key(_numberValues.Keys, variableName) is { } number)
        {
            if (!double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) || !double.IsFinite(parsed)) return null;
            var values = new Dictionary<string, double>(_numberValues, StringComparer.OrdinalIgnoreCase);
            var before = values[number]; values[number] = parsed; var prior = _numberValues; _numberValues = ReadOnlyNumbers(values);
            RunVariableChangeStateChanges(prior, _booleanValues, _textValues);
            return new(number, StoryPreviewManualVariableKind.Number, FormatNumber(before), FormatNumber(parsed));
        }
        if (Key(_booleanValues.Keys, variableName) is { } truth)
        {
            bool parsed;
            if (value.Trim().Equals("True", StringComparison.OrdinalIgnoreCase)) parsed = true;
            else if (value.Trim().Equals("False", StringComparison.OrdinalIgnoreCase)) parsed = false;
            else return null;
            var values = new Dictionary<string, bool>(_booleanValues, StringComparer.OrdinalIgnoreCase);
            var before = values[truth]; values[truth] = parsed; var prior = _booleanValues; _booleanValues = new ReadOnlyDictionary<string, bool>(values);
            RunVariableChangeStateChanges(_numberValues, prior, _textValues);
            return new(truth, StoryPreviewManualVariableKind.TrueFalse, before ? "True" : "False", parsed ? "True" : "False");
        }
        if (Key(_textValues.Keys, variableName) is { } text)
        {
            if (value.Length > ManualTextLimit) return null;
            var values = new Dictionary<string, string>(_textValues, StringComparer.OrdinalIgnoreCase);
            var before = values[text]; values[text] = value; var prior = _textValues; _textValues = new ReadOnlyDictionary<string, string>(values);
            RunVariableChangeStateChanges(_numberValues, _booleanValues, prior);
            return new(text, StoryPreviewManualVariableKind.Text, before, value);
        }
        return null;
    }

    /// <summary>
    /// Shows a regular layer of the current slide by hand, as a trigger the preview does not run would: it hides the other
    /// layers when it says so, runs its closed start actions, and plays its own timeline, whose end actions then run. A
    /// visible layer shown again restarts; shown past the base timeline's end, the clock starts so the layer plays. Null (nothing changes) for a quiz feedback layer (those have their own
    /// controls), a layer of another slide, or a start action that would make a value non-finite.
    /// </summary>
    public StoryPreviewLayerChange? TryShowLayerByHand(string layerId)
    {
        ArgumentNullException.ThrowIfNull(layerId);
        var part = _slides[_current].PartName;
        if (!_previewLayers.TryGetValue(part + "\0" + layerId.ToLowerInvariant(), out var layer) || layer.IsQuizFeedback) return null;
        var change = CommitShowLayer(part, layer);
        // Past the base timeline's end only the layer can play, so its timeline starts, as Storyline plays a layer it shows.
        if (change != null && !_playing && _elapsed >= _slides[_current].DurationMilliseconds) { _playing = true; _stoppedAtEnd = false; }
        return change;
    }

    /// <summary>Hides a visible layer of the current slide by hand. Null when it is not visible.</summary>
    public StoryPreviewLayerChange? TryHideLayerByHand(string layerId)
    {
        ArgumentNullException.ThrowIfNull(layerId);
        var part = _slides[_current].PartName; var key = layerId.ToLowerInvariant();
        if (!_previewLayers.TryGetValue(part + "\0" + key, out var layer) || !_visibleLayers.Remove(key)) return null;
        _layerShownAt.Remove(key);
        var change = new StoryPreviewLayerChange(++_layerChangeSequence, layer.LayerId, layer.LayerName, false, [], []);
        AfterLayersChanged([change]);
        return change;
    }

    // Shows one layer on copies of the state and commits them only when every start action ran.
    private StoryPreviewLayerChange? CommitShowLayer(string part, StoryPreviewLayer layer)
    {
        var visible = new List<string>(_visibleLayers); var numbers = new Dictionary<string, double>(_numberValues, StringComparer.OrdinalIgnoreCase);
        var booleans = new Dictionary<string, bool>(_booleanValues, StringComparer.OrdinalIgnoreCase); var texts = new Dictionary<string, string>(_textValues, StringComparer.OrdinalIgnoreCase);
        var changes = new List<StoryPreviewLayerChange>(); var sequence = _layerChangeSequence; var shownAt = new Dictionary<string, double>(_layerShownAt, StringComparer.Ordinal);
        try { ShowLayer(part, layer, visible, numbers, booleans, texts, changes, ref sequence, shownAt); }
        catch (InvalidOperationException) { return null; }
        var prior = (_numberValues, _booleanValues, _textValues);
        _numberValues = ReadOnlyNumbers(numbers); _booleanValues = new ReadOnlyDictionary<string, bool>(booleans); _textValues = new ReadOnlyDictionary<string, string>(texts);
        _visibleLayers.Clear(); _visibleLayers.AddRange(visible); _layerChangeSequence = sequence;
        _layerShownAt.Clear(); foreach (var id in visible) _layerShownAt[id] = shownAt[id];
        AfterLayersChanged(changes);
        RunVariableChangeStateChanges(prior.Item1, prior.Item2, prior.Item3); // round 89
        return changes.Single();
    }

    private static string? Key(IEnumerable<string> keys, string name) => keys.FirstOrDefault(key => key.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static string FormatNumber(double value) => value.ToString("0.################", CultureInfo.InvariantCulture);
}
