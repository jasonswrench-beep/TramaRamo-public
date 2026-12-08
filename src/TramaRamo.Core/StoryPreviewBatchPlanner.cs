namespace TramaRamo.Core;

public enum StoryPreviewPlannedActionKind { RelativeNavigation, NumberAddLiteral }

public sealed record StoryPreviewPlannedAction(long EventSequence, int RuleOrder, string RuleId,
    StoryPreviewPlannedActionKind Kind);

public sealed record StoryPreviewBatchPlan(
    IReadOnlyList<StoryPreviewEvent> Observations,
    IReadOnlyList<StoryPreviewNavigationDecision> Navigation,
    StoryPreviewNumberEvaluation Numbers,
    IReadOnlyList<StoryPreviewPlannedAction> OrderedActions);

/// <summary>
/// Pure all-or-nothing planning over one shared observation snapshot. It does
/// not drain a session or mutate a project; consumers commit the returned plan.
/// </summary>
public sealed class StoryPreviewBatchPlanner
{
    private readonly StoryPreviewSyntheticActionEvaluator _navigation;
    private readonly StoryPreviewSyntheticNumberAddEvaluator _numbers;

    public StoryPreviewBatchPlanner(StoryProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        _navigation = new StoryPreviewSyntheticActionEvaluator(project);
        _numbers = new StoryPreviewSyntheticNumberAddEvaluator(project);
    }

    public IReadOnlyDictionary<string, double> InitialNumberValues => _numbers.InitialValues;

    public StoryPreviewBatchPlan Evaluate(
        IReadOnlyList<StoryPreviewEvent> observations,
        IReadOnlyList<StoryPreviewRelativeRule> navigationRules,
        IReadOnlyList<StoryPreviewNumberAddRule> numberRules,
        int actionBudget = 64) => Evaluate(observations, navigationRules, numberRules, _numbers.InitialValues, actionBudget);

    public StoryPreviewBatchPlan Evaluate(
        IReadOnlyList<StoryPreviewEvent> observations,
        IReadOnlyList<StoryPreviewRelativeRule> navigationRules,
        IReadOnlyList<StoryPreviewNumberAddRule> numberRules,
        IReadOnlyDictionary<string, double> startingNumbers,
        int actionBudget = 64)
    {
        ArgumentNullException.ThrowIfNull(observations); ArgumentNullException.ThrowIfNull(navigationRules);
        ArgumentNullException.ThrowIfNull(numberRules); ArgumentNullException.ThrowIfNull(startingNumbers);
        if (actionBudget is < 1 or > 1024) throw new ArgumentOutOfRangeException(nameof(actionBudget));

        var navigation = _navigation.Evaluate(observations, navigationRules, 1024);
        var numbers = _numbers.Evaluate(observations, numberRules, startingNumbers, 1024);
        if (navigation.Count + numbers.Changes.Count > actionBudget)
            throw new InvalidOperationException("Unified preview action budget exceeded.");

        var actions = navigation.Select(decision => new StoryPreviewPlannedAction(decision.EventSequence,
                decision.RuleOrder, decision.RuleId, StoryPreviewPlannedActionKind.RelativeNavigation))
            .Concat(numbers.Changes.Select(change => new StoryPreviewPlannedAction(change.EventSequence,
                change.RuleOrder, change.RuleId, StoryPreviewPlannedActionKind.NumberAddLiteral)))
            .OrderBy(action => action.EventSequence).ThenBy(action => action.RuleOrder).ToArray();
        for (var index = 1; index < actions.Length; index++)
            if (actions[index - 1].EventSequence == actions[index].EventSequence
                && actions[index - 1].RuleOrder == actions[index].RuleOrder)
                throw new InvalidOperationException("Unified preview actions on one event require distinct source order values.");
        var identities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (actions.Any(action => action.RuleId.Length > 0 && !identities.Add(action.RuleId)))
            throw new InvalidOperationException("Unified preview action identities must be distinct across action types.");

        return new StoryPreviewBatchPlan(observations.ToArray(), navigation, numbers, actions);
    }
}
