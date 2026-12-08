using System.Collections.ObjectModel;
using System.Globalization;

namespace TramaRamo.Core;

public sealed record StoryPreviewNumberAddRule(
    string SlidePartName,
    StoryPreviewEventKind Event,
    string VariableName,
    double Literal,
    string RuleId = "",
    int Order = 0,
    StoryNumberOperation Operation = StoryNumberOperation.Add);

public sealed record StoryPreviewNumberChange(
    long EventSequence,
    string SlidePartName,
    StoryPreviewEventKind Event,
    string VariableName,
    double PreviousValue,
    double Literal,
    double Value,
    string RuleId = "",
    int RuleOrder = 0,
    StoryNumberOperation Operation = StoryNumberOperation.Add);

public sealed record StoryPreviewNumberEvaluation(
    IReadOnlyDictionary<string, double> Values,
    IReadOnlyList<StoryPreviewNumberChange> Changes);

/// <summary>
/// Pure transient preview evaluation for one closed action family: add, subtract or set a finite
/// literal on a mapped non-random user Number variable. It consumes only
/// caller-supplied lifecycle observations/rules and never edits a project.
/// </summary>
public sealed class StoryPreviewSyntheticNumberAddEvaluator
{
    private readonly Dictionary<string, string> _slideIds;
    private readonly IReadOnlyDictionary<string, double> _initialValues;

    public StoryPreviewSyntheticNumberAddEvaluator(StoryProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        _slideIds = project.Slides.ToDictionary(slide => slide.PartName, slide => slide.Id, StringComparer.Ordinal);
        if (_slideIds.Count == 0 || _slideIds.Count > 10000 || _slideIds.Keys.Any(string.IsNullOrWhiteSpace)
            || _slideIds.Values.Any(string.IsNullOrWhiteSpace))
            throw new InvalidOperationException("Synthetic variable actions require a bounded mapped slide snapshot.");

        var values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var variable in project.Variables)
        {
            if (!StoryProject.IsNumberVariableType(variable.DataType)
                || !variable.Kind.Equals("user", StringComparison.OrdinalIgnoreCase)
                || !project.CanReadVariableDefault(variable.Name)) continue;
            if (!double.TryParse(variable.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                || !double.IsFinite(value) || !values.TryAdd(variable.Name, value))
                throw new InvalidOperationException("Mapped preview Number variables must have distinct names and finite defaults.");
        }
        _initialValues = ReadOnly(values);
    }

    public IReadOnlyDictionary<string, double> InitialValues => _initialValues;

    public StoryPreviewNumberEvaluation Evaluate(
        IReadOnlyList<StoryPreviewEvent> events,
        IReadOnlyList<StoryPreviewNumberAddRule> rules,
        int actionBudget = 64) => Evaluate(events, rules, _initialValues, actionBudget);

    public StoryPreviewNumberEvaluation Evaluate(
        IReadOnlyList<StoryPreviewEvent> events,
        IReadOnlyList<StoryPreviewNumberAddRule> rules,
        IReadOnlyDictionary<string, double> startingValues,
        int actionBudget = 64)
    {
        ArgumentNullException.ThrowIfNull(events); ArgumentNullException.ThrowIfNull(rules); ArgumentNullException.ThrowIfNull(startingValues);
        if (actionBudget is < 1 or > 1024) throw new ArgumentOutOfRangeException(nameof(actionBudget));
        if (events.Count > 4096 || rules.Count > 256) throw new InvalidOperationException("Synthetic preview input exceeds its bounded contract.");

        var values = ValidateStartingValues(startingValues);
        var map = new Dictionary<(string PartName, StoryPreviewEventKind Event), List<StoryPreviewNumberAddRule>>();
        var ruleIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in rules)
        {
            if (rule == null || !_slideIds.ContainsKey(rule.SlidePartName) || !Enum.IsDefined(rule.Event)
                || string.IsNullOrWhiteSpace(rule.VariableName) || !values.ContainsKey(rule.VariableName)
                || !double.IsFinite(rule.Literal) || !Enum.IsDefined(rule.Operation) || rule.Order < 0
                || rule.RuleId.Length > 0 && !ruleIds.Add(rule.RuleId))
                throw new InvalidOperationException("Synthetic Number-add rules require mapped slides, variables, finite literals and distinct optional identities.");
            var key = (rule.SlidePartName, rule.Event);
            if (!map.TryGetValue(key, out var group)) map.Add(key, group = []);
            if (rule.RuleId.Length == 0 && group.Count > 0)
                throw new InvalidOperationException("Multiple synthetic Number-add actions for one event require distinct rule identities.");
            group.Add(rule);
        }
        foreach (var group in map.Values)
            for (var index = 1; index < group.Count; index++)
                if (group[index - 1].Order >= group[index].Order)
                    throw new InvalidOperationException("Synthetic Number-add rules must retain distinct increasing source order.");

        var changes = new List<StoryPreviewNumberChange>();
        long priorSequence = 0;
        foreach (var observation in events)
        {
            if (observation == null || observation.Sequence <= priorSequence || !Enum.IsDefined(observation.Kind)
                || !_slideIds.TryGetValue(observation.SlidePartName, out var slideId)
                || !slideId.Equals(observation.SlideId, StringComparison.Ordinal)
                || !double.IsFinite(observation.ElapsedMilliseconds) || observation.ElapsedMilliseconds < 0)
                throw new InvalidOperationException("Preview observations must be ordered and belong to the captured project snapshot.");
            priorSequence = observation.Sequence;
            if (!map.TryGetValue((observation.SlidePartName, observation.Kind), out var actions)) continue;
            foreach (var rule in actions)
            {
                if (changes.Count >= actionBudget) throw new InvalidOperationException("Synthetic preview action budget exceeded.");
                var before = values[rule.VariableName]; var after = StoryNumberOperations.Apply(rule.Operation, before, rule.Literal);
                if (!double.IsFinite(after)) throw new InvalidOperationException("A synthetic Number action produced a non-finite value.");
                values[rule.VariableName] = after;
                changes.Add(new StoryPreviewNumberChange(observation.Sequence, observation.SlidePartName, observation.Kind,
                    rule.VariableName, before, rule.Literal, after, rule.RuleId, rule.Order, rule.Operation));
            }
        }
        return new StoryPreviewNumberEvaluation(ReadOnly(values), changes.AsReadOnly());
    }

    private Dictionary<string, double> ValidateStartingValues(IReadOnlyDictionary<string, double> startingValues)
    {
        if (startingValues.Count != _initialValues.Count) throw new InvalidOperationException("Transient Number state must contain every mapped variable exactly once.");
        var values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in startingValues)
            if (!_initialValues.ContainsKey(item.Key) || !double.IsFinite(item.Value) || !values.TryAdd(item.Key, item.Value))
                throw new InvalidOperationException("Transient Number state contains an unknown, repeated or non-finite value.");
        return values;
    }

    private static IReadOnlyDictionary<string, double> ReadOnly(Dictionary<string, double> values) =>
        new ReadOnlyDictionary<string, double>(new Dictionary<string, double>(values, StringComparer.OrdinalIgnoreCase));
}
