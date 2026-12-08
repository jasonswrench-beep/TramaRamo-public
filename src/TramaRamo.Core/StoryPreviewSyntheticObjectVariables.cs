using System.Collections.ObjectModel;

namespace TramaRamo.Core;

public sealed record StoryPreviewObjectNumberAddRule(
    string SlidePartName,
    string ObjectId,
    StoryPreviewObjectActivationSource Source,
    string VariableName,
    double Literal,
    string RuleId = "",
    int Order = 0,
    StoryNumberOperation Operation = StoryNumberOperation.Add);

public sealed record StoryPreviewObjectNumberChange(
    long ActivationSequence,
    long VisitSequence,
    StoryPreviewObjectActivationSource Source,
    string SlidePartName,
    string ObjectId,
    string VariableName,
    double PreviousValue,
    double Literal,
    double Value,
    string RuleId = "",
    int RuleOrder = 0,
    StoryNumberOperation Operation = StoryNumberOperation.Add);

public sealed record StoryPreviewObjectNumberEvaluation(
    IReadOnlyDictionary<string, double> Values,
    IReadOnlyList<StoryPreviewObjectNumberChange> Changes);

/// <summary>
/// Pure transient evaluation of caller-supplied accessible object-activation
/// observations and synthetic Number Add, Subtract or Set Literal rules. It never reads stored
/// trigger XML, drains a session or commits the returned detached state.
/// </summary>
public sealed class StoryPreviewSyntheticObjectNumberAddEvaluator
{
    private sealed record ObjectState(string Name, double StartMilliseconds, double EndMilliseconds);

    private readonly Dictionary<string, string> _slideIds;
    private readonly Dictionary<string, Dictionary<string, ObjectState>> _objects;
    private readonly IReadOnlyDictionary<string, double> _initialValues;

    public StoryPreviewSyntheticObjectNumberAddEvaluator(StoryProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        _slideIds = project.Slides.ToDictionary(slide => slide.PartName, slide => slide.Id, StringComparer.Ordinal);
        if (_slideIds.Count == 0 || _slideIds.Count > 10000 || _slideIds.Keys.Any(string.IsNullOrWhiteSpace)
            || _slideIds.Values.Any(string.IsNullOrWhiteSpace))
            throw new InvalidOperationException("Synthetic object actions require a bounded mapped slide snapshot.");

        _objects = new Dictionary<string, Dictionary<string, ObjectState>>(StringComparer.Ordinal);
        foreach (var slide in project.Slides)
        {
            var mapped = new Dictionary<string, ObjectState>(StringComparer.OrdinalIgnoreCase);
            // Layer objects (round 30) are mapped too; the session lets them be activated only while their layer is visible
            // and they span its timeline, so their window here is the whole visit.
            // Finite geometry rather than CanEditBounds: a top-level object with a stale parentG is not editable in the
            // editor but is a stored click owner (round 31). Rules still come only from the closed stored candidates.
            foreach (var group in slide.Objects.Concat(slide.Layers.SelectMany(layer => layer.Objects)).Where(item => !item.IsInherited
                         && double.IsFinite(item.X) && double.IsFinite(item.Y) && item.Width > 0 && item.Height > 0 && !item.IsVisualContainer && item.IsVisible
                         && item.PartName == slide.PartName)
                     .GroupBy(item => item.Id, StringComparer.OrdinalIgnoreCase))
            {
                var candidates = group.Take(2).ToArray();
                if (candidates.Length != 1) continue;
                var item = candidates[0];
                var start = Math.Max(0, item.StartMs);
                var duration = Math.Max(0, item.DurationMs);
                var end = start + duration;
                if (!Guid.TryParseExact(item.Id, "D", out var id) || id == Guid.Empty
                    || string.IsNullOrWhiteSpace(item.Name) || !double.IsFinite(start)
                    || !double.IsFinite(duration) || !double.IsFinite(end)) continue;
                mapped.Add(item.Id, item.LayerId.Length == 0 ? new ObjectState(item.Name, start, end) : new ObjectState(item.Name, 0, double.MaxValue));
            }
            _objects.Add(slide.PartName, mapped);
        }

        _initialValues = new StoryPreviewSyntheticNumberAddEvaluator(project).InitialValues;
    }

    public IReadOnlyDictionary<string, double> InitialValues => _initialValues;

    public StoryPreviewObjectNumberEvaluation Evaluate(
        IReadOnlyList<StoryPreviewObjectActivation> activations,
        IReadOnlyList<StoryPreviewObjectNumberAddRule> rules,
        int actionBudget = 64) => Evaluate(activations, rules, _initialValues, actionBudget);

    public StoryPreviewObjectNumberEvaluation Evaluate(
        IReadOnlyList<StoryPreviewObjectActivation> activations,
        IReadOnlyList<StoryPreviewObjectNumberAddRule> rules,
        IReadOnlyDictionary<string, double> startingValues,
        int actionBudget = 64)
    {
        ArgumentNullException.ThrowIfNull(activations); ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(startingValues);
        if (actionBudget is < 1 or > 1024) throw new ArgumentOutOfRangeException(nameof(actionBudget));
        if (activations.Count > 256 || rules.Count > 256)
            throw new InvalidOperationException("Synthetic object-action input exceeds its bounded contract.");

        var values = ValidateStartingValues(startingValues);
        var map = new Dictionary<(string PartName, string ObjectId, StoryPreviewObjectActivationSource Source), List<StoryPreviewObjectNumberAddRule>>();
        var ruleIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in rules)
        {
            if (rule == null || string.IsNullOrWhiteSpace(rule.SlidePartName)
                || string.IsNullOrWhiteSpace(rule.ObjectId) || rule.RuleId == null
                || !_objects.TryGetValue(rule.SlidePartName, out var objects)
                || !objects.ContainsKey(rule.ObjectId) || !Enum.IsDefined(rule.Source)
                || string.IsNullOrWhiteSpace(rule.VariableName) || !values.ContainsKey(rule.VariableName)
                || !double.IsFinite(rule.Literal) || !Enum.IsDefined(rule.Operation) || rule.Order < 0 || rule.RuleId.Length > 256
                || rule.RuleId.Length > 0 && !ruleIds.Add(rule.RuleId))
                throw new InvalidOperationException("Synthetic object Number rules require mapped ownership, provenance, variables, a defined operation, finite literals and distinct optional identities.");
            var key = (rule.SlidePartName, rule.ObjectId.ToUpperInvariant(), rule.Source);
            if (!map.TryGetValue(key, out var group)) map.Add(key, group = []);
            if (rule.RuleId.Length == 0 && group.Count > 0)
                throw new InvalidOperationException("Multiple synthetic object actions for one activation require distinct rule identities.");
            if (group.Count > 0 && group[^1].Order >= rule.Order)
                throw new InvalidOperationException("Synthetic object actions must retain distinct increasing source order.");
            group.Add(rule);
        }

        var changes = new List<StoryPreviewObjectNumberChange>();
        var visits = new Dictionary<long, string>();
        long priorSequence = 0; long priorVisit = 0;
        foreach (var activation in activations)
        {
            if (activation == null || string.IsNullOrWhiteSpace(activation.SlidePartName)
                || string.IsNullOrWhiteSpace(activation.ObjectId) || activation.ObjectName == null
                || activation.Sequence <= priorSequence || activation.VisitSequence <= 0
                || activation.VisitSequence < priorVisit || !Enum.IsDefined(activation.Source)
                || !activation.Focusable || !activation.HitTestEligible
                || !_slideIds.TryGetValue(activation.SlidePartName, out var slideId)
                || !slideId.Equals(activation.SlideId, StringComparison.Ordinal)
                || !_objects.TryGetValue(activation.SlidePartName, out var objects)
                || !objects.TryGetValue(activation.ObjectId, out var item)
                || !item.Name.Equals(activation.ObjectName, StringComparison.Ordinal)
                || !double.IsFinite(activation.ElapsedMilliseconds) || activation.ElapsedMilliseconds < item.StartMilliseconds
                || activation.ElapsedMilliseconds > item.EndMilliseconds)
                throw new InvalidOperationException("Object activations must be ordered, accessible and belong to the captured object/slide visit.");
            if (visits.TryGetValue(activation.VisitSequence, out var visitPart))
            {
                if (!visitPart.Equals(activation.SlidePartName, StringComparison.Ordinal))
                    throw new InvalidOperationException("One preview visit cannot own activations from multiple slides.");
            }
            else visits.Add(activation.VisitSequence, activation.SlidePartName);
            priorSequence = activation.Sequence; priorVisit = activation.VisitSequence;

            if (!map.TryGetValue((activation.SlidePartName, activation.ObjectId.ToUpperInvariant(), activation.Source), out var actions)) continue;
            foreach (var rule in actions)
            {
                if (changes.Count >= actionBudget) throw new InvalidOperationException("Synthetic object action budget exceeded.");
                var before = values[rule.VariableName]; var after = StoryNumberOperations.Apply(rule.Operation, before, rule.Literal);
                if (!double.IsFinite(after)) throw new InvalidOperationException("A synthetic object Number action produced a non-finite value.");
                values[rule.VariableName] = after;
                changes.Add(new StoryPreviewObjectNumberChange(activation.Sequence, activation.VisitSequence,
                    activation.Source, activation.SlidePartName, activation.ObjectId, rule.VariableName,
                    before, rule.Literal, after, rule.RuleId, rule.Order, rule.Operation));
            }
        }
        return new StoryPreviewObjectNumberEvaluation(ReadOnly(values), changes.AsReadOnly());
    }

    private Dictionary<string, double> ValidateStartingValues(IReadOnlyDictionary<string, double> startingValues)
    {
        if (startingValues.Count != _initialValues.Count)
            throw new InvalidOperationException("Transient Number state must contain every mapped variable exactly once.");
        var values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in startingValues)
            if (!_initialValues.ContainsKey(item.Key) || !double.IsFinite(item.Value) || !values.TryAdd(item.Key, item.Value))
                throw new InvalidOperationException("Transient Number state contains an unknown, repeated or non-finite value.");
        return values;
    }

    private static IReadOnlyDictionary<string, double> ReadOnly(Dictionary<string, double> values) =>
        new ReadOnlyDictionary<string, double>(new Dictionary<string, double>(values, StringComparer.OrdinalIgnoreCase));
}
