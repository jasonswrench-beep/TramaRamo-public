using System.Xml.Linq;

namespace TramaRamo.Core;

/// <summary>
/// Round 89: a base slide's own "when variable changes" Change state action (<c>event="OnVariableValueChange"</c>,
/// <c>other/@varChangeG</c> naming the watched variable) that the preview runs. The dice game's Board moves its piece
/// picture to the square PiecePosition names (44 such triggers) and shows the die face RandomNumber names (6).
/// </summary>
public sealed record StoryPreviewVariableChangeStateChange(
    string SlidePartName,
    string VariableName,
    StoryPreviewObjectStateChange Change,
    IReadOnlyList<StoryPreviewNumberConditionTerm>? Conditions = null,
    IReadOnlyList<StoryPreviewStateConditionTerm>? StateConditions = null,
    bool AnyOf = false);

/// <summary>
/// Round 89: what the current slide's "when variable changes" Change state actions did after one action changed the
/// watched variables, such as "PiecePosition changed: Picture from 3 to 5".
/// </summary>
public sealed record StoryPreviewVariableChangeResult(
    string SlidePartName,
    string SlideName,
    IReadOnlyList<string> VariableNames,
    IReadOnlyList<StoryPreviewStateChange> StateChanges);

public sealed partial class StoryProject
{
    internal const string VariableChangeEvent = "OnVariableValueChange";

    /// <summary>
    /// Round 89: the Change state actions on base slides' own "when variable changes" triggers that the preview runs, in
    /// source order. A slide contributes only when every enabled "when variable changes" trigger anywhere in it (its own
    /// list, its objects and its layers) is on its own list, is a closed Change state action (native spelling, an object
    /// and state of that slide, conditions the preview maps) and watches a user variable the preview tracks. Those actions
    /// change no variable, so running them cannot set off another. Nothing changes.
    /// </summary>
    public IReadOnlyList<StoryPreviewVariableChangeStateChange> GetPreviewVariableChangeStateChanges()
    {
        var result = new List<StoryPreviewVariableChangeStateChange>();
        var triggers = StoredSlideTriggers();
        if (!triggers.Any(item => IsVariableChangeTrigger(item.Trigger))) return result.AsReadOnly();
        var variables = ClosedStoredVariables(IsNumberVariableType).Concat(ClosedStoredVariables(IsBooleanVariableType))
            .Concat(ClosedStoredVariables(IsTextVariableType)).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
        foreach (var slide in triggers.GroupBy(item => item.Slide.PartName, StringComparer.Ordinal))
        {
            var own = slide.Where(item => IsVariableChangeTrigger(item.Trigger)).ToArray();
            if (own.Length == 0) continue;
            // Every enabled variable-change trigger in the slide's document must be one of its own list's.
            var root = own[0].Trigger.Document?.Root;
            var everywhere = root?.Descendants().Count(element => element.Name.LocalName == "trig" && IsVariableChangeTrigger(element)) ?? -1;
            if (everywhere != own.Length) continue;
            var found = new List<StoryPreviewVariableChangeStateChange>(); var blocked = false;
            foreach (var item in own)
            {
                var data = item.Trigger.Elements().First(element => element.Name.LocalName == "data");
                var watched = data.Elements().Where(element => element.Name.LocalName == "other").Select(element => A(element, "varChangeG")).FirstOrDefault() ?? "";
                if (!variables.TryGetValue(watched, out var name)
                    || !TryClosedStateChangeTrigger(item.Slide, item.Trigger, item.Namespace, item.TriggerIds, item.Order, VariableChangeEvent, allowConditions: true,
                        out var change, out var conditionList)
                    || !TryMapPreviewConditions(item.Slide, conditionList, item.Namespace, out var terms, out var states, out var anyOf)) { blocked = true; break; }
                found.Add(new StoryPreviewVariableChangeStateChange(item.Slide.PartName, name, change, terms, states, anyOf));
            }
            if (!blocked) result.AddRange(found);
        }
        return result.AsReadOnly();
    }

    private static bool IsVariableChangeTrigger(XElement trigger) =>
        trigger.Elements().FirstOrDefault(element => element.Name.LocalName == "data") is { } data
        && A(data, "event") == VariableChangeEvent && A(data, "enabled") == "true";
}

public sealed partial class StoryPreviewSession
{
    private IReadOnlyList<StoryPreviewVariableChangeStateChange> _variableChangeStateChanges = [];
    private readonly List<StoryPreviewVariableChangeResult> _variableChangeResults = [];

    /// <summary>The "when variable changes" Change state actions the preview runs (round 89).</summary>
    public int StoredVariableChangeStateChangeCount => _variableChangeStateChanges.Count;

    public int PendingVariableChangeResults => _variableChangeResults.Count;

    /// <summary>What the "when variable changes" actions did since the last drain, oldest first (at most 100 kept).</summary>
    public IReadOnlyList<StoryPreviewVariableChangeResult> DrainVariableChangeResults()
    {
        var result = _variableChangeResults.ToArray(); _variableChangeResults.Clear(); return result;
    }

    // Round 89: runs the slide's "when variable changes" Change state actions, in source order, for the variables whose
    // value differs between before and after, on a working copy of the states; each runs when its conditions hold on the
    // values after the change and the states as they stand. The preview runs them once per action, after the action's
    // variable changes, with the final values (Storyline runs them as each value changes; a value changed and changed back
    // within one action runs nothing here). Null when no watched variable changed.
    private StoryPreviewVariableChangeResult? ApplyVariableChangeStateChanges(string slidePartName,
        IReadOnlyDictionary<string, double> beforeNumbers, IReadOnlyDictionary<string, bool> beforeBooleans, IReadOnlyDictionary<string, string> beforeTexts,
        IReadOnlyDictionary<string, double> numbers, IReadOnlyDictionary<string, bool> booleans, IReadOnlyDictionary<string, string> texts,
        Dictionary<string, string> states, List<StoryPreviewStateChange>? alsoInto = null)
    {
        var rules = _variableChangeStateChanges.Where(rule => rule.SlidePartName == slidePartName).ToArray();
        if (rules.Length == 0) return null;
        bool Changed(string name) =>
            numbers.TryGetValue(name, out var number) ? !beforeNumbers.TryGetValue(name, out var oldNumber) || !oldNumber.Equals(number)
            : booleans.TryGetValue(name, out var truth) ? !beforeBooleans.TryGetValue(name, out var oldTruth) || oldTruth != truth
            : texts.TryGetValue(name, out var text) && (!beforeTexts.TryGetValue(name, out var oldText) || !string.Equals(oldText, text, StringComparison.Ordinal));
        var changed = rules.Select(rule => rule.VariableName).Distinct(StringComparer.OrdinalIgnoreCase).Where(Changed).ToArray();
        if (changed.Length == 0) return null;
        var changes = new List<StoryPreviewStateChange>();
        foreach (var rule in rules.Where(rule => changed.Contains(rule.VariableName, StringComparer.OrdinalIgnoreCase)).OrderBy(rule => rule.Change.Order))
        {
            if (!PreviewConditionsHold(rule.Conditions, rule.StateConditions, rule.AnyOf, numbers, booleans, texts,
                    id => PreviewStateOf(slidePartName, id, states))) continue;
            var key = slidePartName + "\0" + rule.Change.TargetObjectId.ToLowerInvariant();
            if (!_statefulObjects.TryGetValue(key, out var target))
                throw new InvalidOperationException("A \"when variable changes\" Change state action names an object outside the preview's state model.");
            var before = PreviewStateOf(slidePartName, target.Id, states);
            states[key] = rule.Change.StateName;
            if (before != rule.Change.StateName) changes.Add(new StoryPreviewStateChange(target.Id, target.Name, before, rule.Change.StateName, false));
        }
        alsoInto?.AddRange(changes);
        return new StoryPreviewVariableChangeResult(slidePartName, _slides[_current].Name, changed, changes.AsReadOnly());
    }

    // Round 89: after an action committed new values on the current slide, runs its "when variable changes" Change state
    // actions on the committed states and records what they did.
    private void RunVariableChangeStateChanges(IReadOnlyDictionary<string, double> beforeNumbers, IReadOnlyDictionary<string, bool> beforeBooleans,
        IReadOnlyDictionary<string, string> beforeTexts)
    {
        var states = new Dictionary<string, string>(_objectStates, StringComparer.Ordinal);
        var result = ApplyVariableChangeStateChanges(_slides[_current].PartName, beforeNumbers, beforeBooleans, beforeTexts,
            _numberValues, _booleanValues, _textValues, states);
        if (result == null) return;
        _objectStates.Clear(); foreach (var pair in states) _objectStates[pair.Key] = pair.Value;
        RecordVariableChange(result);
    }

    private void RecordVariableChange(StoryPreviewVariableChangeResult? result)
    {
        if (result == null || result.StateChanges.Count == 0) return;
        if (_variableChangeResults.Count == 100) _variableChangeResults.RemoveAt(0);
        _variableChangeResults.Add(result);
    }
}
