namespace TramaRamo.Core;

public enum StoryPreviewRelativeAction { Next, Previous }

public sealed record StoryPreviewRelativeRule(string SlidePartName, StoryPreviewRelativeAction Action,
    string RuleId = "", int Order = 0);

public sealed record StoryPreviewNavigationDecision(long EventSequence, string SourceSlidePartName,
    string DestinationSlidePartName, StoryPreviewRelativeAction Action, string RuleId = "", int RuleOrder = 0);

/// <summary>
/// Pure synthetic action planning for preview fixtures. It is intentionally
/// independent of stored trigger XML and never mutates a StoryProject/session.
/// </summary>
public sealed class StoryPreviewSyntheticActionEvaluator
{
    private readonly IReadOnlyList<string> _slideParts;
    private readonly Dictionary<string, int> _indices;

    public StoryPreviewSyntheticActionEvaluator(StoryProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        _slideParts = project.Slides.Select(slide => slide.PartName).ToArray();
        if (_slideParts.Count == 0 || _slideParts.Count > 10000 || _slideParts.Any(string.IsNullOrWhiteSpace)
            || _slideParts.Distinct(StringComparer.Ordinal).Count() != _slideParts.Count)
            throw new InvalidOperationException("Synthetic preview actions require a bounded distinct slide snapshot.");
        _indices = _slideParts.Select((part, index) => (part, index))
            .ToDictionary(item => item.part, item => item.index, StringComparer.Ordinal);
    }

    public IReadOnlyList<StoryPreviewNavigationDecision> Evaluate(
        IReadOnlyList<StoryPreviewEvent> events,
        IReadOnlyList<StoryPreviewRelativeRule> rules,
        int actionBudget = 64)
    {
        ArgumentNullException.ThrowIfNull(events); ArgumentNullException.ThrowIfNull(rules);
        if (actionBudget is < 1 or > 1024) throw new ArgumentOutOfRangeException(nameof(actionBudget));
        if (events.Count > 4096 || rules.Count > 256) throw new InvalidOperationException("Synthetic preview input exceeds its bounded contract.");
        var map = new Dictionary<string, List<StoryPreviewRelativeRule>>(StringComparer.Ordinal);
        var ruleIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in rules)
        {
            if (rule == null || !_indices.ContainsKey(rule.SlidePartName) || rule.Order < 0
                || rule.RuleId.Length > 0 && !ruleIds.Add(rule.RuleId))
                throw new InvalidOperationException("Synthetic relative rules must have mapped slides and distinct optional identities.");
            if (!map.TryGetValue(rule.SlidePartName, out var group)) map.Add(rule.SlidePartName, group = []);
            if (rule.RuleId.Length == 0 && group.Count > 0)
                throw new InvalidOperationException("Multiple synthetic actions on one slide require distinct rule identities.");
            group.Add(rule);
        }
        foreach (var group in map.Values)
            if (!group.Select(rule => rule.Order).SequenceEqual(group.Select(rule => rule.Order).OrderBy(value => value)))
                throw new InvalidOperationException("Synthetic rules must retain their source order.");

        var result = new List<StoryPreviewNavigationDecision>();
        var transitions = new HashSet<(string Source, string Destination, StoryPreviewRelativeAction Action)>();
        var edges = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        long priorSequence = 0;
        foreach (var observation in events)
        {
            if (observation.Sequence <= priorSequence) throw new InvalidOperationException("Preview observations must have a strictly increasing sequence.");
            priorSequence = observation.Sequence;
            if (observation.Kind != StoryPreviewEventKind.TimelineEnd || !map.TryGetValue(observation.SlidePartName, out var actions)) continue;
            if (!_indices.TryGetValue(observation.SlidePartName, out var source))
                throw new InvalidOperationException("A preview observation belongs to a different project snapshot.");
            foreach (var rule in actions)
            {
                var destination = rule.Action == StoryPreviewRelativeAction.Next ? source + 1 : source - 1;
                if (destination < 0 || destination >= _slideParts.Count) continue;
                if (result.Count >= actionBudget) throw new InvalidOperationException("Synthetic preview action budget exceeded.");
                var key = (observation.SlidePartName, _slideParts[destination], rule.Action);
                if (!transitions.Add(key)) throw new InvalidOperationException("A repeated synthetic transition was blocked before execution.");
                if (Reachable(key.Item2, key.SlidePartName, edges))
                    throw new InvalidOperationException("A synthetic navigation cycle was blocked before execution.");
                if (!edges.TryGetValue(key.SlidePartName, out var destinations)) edges.Add(key.SlidePartName, destinations = []);
                destinations.Add(key.Item2);
                result.Add(new StoryPreviewNavigationDecision(observation.Sequence, key.SlidePartName, key.Item2, rule.Action, rule.RuleId, rule.Order));
            }
        }
        return result;
    }

    private static bool Reachable(string start, string target, IReadOnlyDictionary<string, HashSet<string>> edges)
    {
        var pending = new Stack<string>(); var visited = new HashSet<string>(StringComparer.Ordinal); pending.Push(start);
        while (pending.Count > 0)
        {
            var current = pending.Pop(); if (!visited.Add(current)) continue; if (current == target) return true;
            if (edges.TryGetValue(current, out var next)) foreach (var destination in next) pending.Push(destination);
        }
        return false;
    }
}
