namespace TramaRamo.Core;

public sealed record StoryPreviewNumberEqualsRelativeRule(
    string SlidePartName,
    StoryPreviewRelativeAction Action,
    string VariableName,
    double Literal,
    string RuleId,
    int Order,
    StoryNumberComparison Operator = StoryNumberComparison.Equal,
    IReadOnlyList<StoryPreviewNumberConditionTerm>? AlsoRequired = null,
    bool AnyOf = false,
    StoryPreviewRelativeAction? ElseAction = null,
    bool? TrueFalseValue = null,
    StoryTextComparison? TextOperator = null,
    string? TextValue = null,
    string? OtherVariableName = null);

/// <summary>
/// One further condition that must also hold (native AND, round 71): a Number comparison, or (round 75) with
/// TrueFalseValue set, a True/False variable that must equal that value, or (round 77) with TextOperator set, a Text
/// variable compared with TextValue. Round 78: with OtherVariableName set, the variable is compared with that variable of
/// the same type instead of the literal.
/// </summary>
public sealed record StoryPreviewNumberConditionTerm(string VariableName, StoryNumberComparison Operator, double Literal, bool? TrueFalseValue = null,
    StoryTextComparison? TextOperator = null, string? TextValue = null, string? OtherVariableName = null);

/// <summary>
/// Pure evaluation of the closed Number-comparison-with-literal relative-navigation
/// condition (equal, not equal, less, greater and the or-equal forms) against explicit detached transient Number state.
/// A rule with AlsoRequired terms is eligible only when every comparison holds (AND), or with AnyOf when at least one
/// holds (OR, round 72). A rule with an ElseAction takes that action when its conditions are false (Else, round 72).
/// </summary>
public sealed class StoryPreviewNumberEqualsRelativeEvaluator
{
    private readonly StoryPreviewSyntheticActionEvaluator _navigation;
    private readonly StoryPreviewSyntheticNumberAddEvaluator _numbers;

    public StoryPreviewNumberEqualsRelativeEvaluator(StoryProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        _navigation = new StoryPreviewSyntheticActionEvaluator(project);
        _numbers = new StoryPreviewSyntheticNumberAddEvaluator(project);
    }

    public IReadOnlyDictionary<string, double> InitialNumberValues => _numbers.InitialValues;

    public IReadOnlyList<StoryPreviewNavigationDecision> Evaluate(
        IReadOnlyList<StoryPreviewEvent> observations,
        IReadOnlyList<StoryPreviewNumberEqualsRelativeRule> rules,
        IReadOnlyDictionary<string, double> numberValues,
        int actionBudget = 64,
        IReadOnlyDictionary<string, bool>? trueFalseValues = null,
        IReadOnlyDictionary<string, string>? textValues = null)
    {
        ArgumentNullException.ThrowIfNull(observations); ArgumentNullException.ThrowIfNull(rules); ArgumentNullException.ThrowIfNull(numberValues);
        var booleans = trueFalseValues ?? new Dictionary<string, bool>();
        var texts = textValues ?? new Dictionary<string, string>();
        if (actionBudget is < 1 or > 1024) throw new ArgumentOutOfRangeException(nameof(actionBudget));
        if (rules.Count > 256) throw new InvalidOperationException("Conditional preview input exceeds its bounded contract.");
        var values = _numbers.Evaluate(observations, [], numberValues).Values;
        var identities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var orders = new Dictionary<string, int>(StringComparer.Ordinal);
        var validated = new List<StoryPreviewRelativeRule>();
        var eligible = new List<StoryPreviewRelativeRule>();
        // Round 75: a True/False term holds when the variable's current value equals the stored True or False.
        // Round 77: a Text term compares the variable's current text with the stored text.
        // Round 78: with other set, the comparison is with that variable's current value of the same type.
        bool KnownName(string name, bool? trueFalse, StoryTextComparison? text) =>
            text.HasValue ? texts.ContainsKey(name) : trueFalse.HasValue ? booleans.ContainsKey(name) : values.ContainsKey(name);
        bool Known(string name, bool? trueFalse, StoryTextComparison? text, string? textValue, string? other) =>
            (text is not { } comparison || Enum.IsDefined(comparison) && textValue != null) && KnownName(name, trueFalse, text)
            && (other == null || !string.IsNullOrWhiteSpace(other) && !other.Equals(name, StringComparison.Ordinal) && KnownName(other, trueFalse, text));
        bool Holds(string name, StoryNumberComparison comparison, double literal, bool? trueFalse, StoryTextComparison? text, string? textValue, string? other) =>
            text is { } textComparison ? StoryTextComparisons.Evaluate(textComparison, texts[name], other == null ? textValue! : texts[other])
            : trueFalse is { } expected ? booleans[name] == (other == null ? expected : booleans[other])
            : StoryNumberComparisons.Evaluate(comparison, values[name], other == null ? literal : values[other]);
        foreach (var rule in rules)
        {
            if (rule == null || !Enum.IsDefined(rule.Action) || string.IsNullOrWhiteSpace(rule.SlidePartName) || string.IsNullOrWhiteSpace(rule.VariableName)
                || !Known(rule.VariableName, rule.TrueFalseValue, rule.TextOperator, rule.TextValue, rule.OtherVariableName) || !double.IsFinite(rule.Literal) || !Enum.IsDefined(rule.Operator) || string.IsNullOrWhiteSpace(rule.RuleId)
                || !identities.Add(rule.RuleId) || rule.Order < 0)
                throw new InvalidOperationException("Conditional preview rules require mapped variables, finite literals and distinct identities.");
            if (orders.TryGetValue(rule.SlidePartName, out var prior) && prior >= rule.Order)
                throw new InvalidOperationException("Conditional preview rules must retain distinct increasing source order.");
            orders[rule.SlidePartName] = rule.Order;
            var terms = rule.AlsoRequired ?? [];
            if (terms.Count > StoryProject.MaxNumberAndConditions - 1 || terms.Any(term => term == null || string.IsNullOrWhiteSpace(term.VariableName)
                    || !Known(term.VariableName, term.TrueFalseValue, term.TextOperator, term.TextValue, term.OtherVariableName) || !double.IsFinite(term.Literal) || !Enum.IsDefined(term.Operator)))
                throw new InvalidOperationException("Conditional preview AND terms require mapped variables and finite literals.");
            if (rule.ElseAction is { } elseAction && !Enum.IsDefined(elseAction))
                throw new InvalidOperationException("Conditional preview Else actions require a mapped relative action.");
            validated.Add(new(rule.SlidePartName, rule.Action, rule.RuleId, rule.Order));
            var first = Holds(rule.VariableName, rule.Operator, rule.Literal, rule.TrueFalseValue, rule.TextOperator, rule.TextValue, rule.OtherVariableName);
            var holds = rule.AnyOf
                ? first || terms.Any(term => Holds(term.VariableName, term.Operator, term.Literal, term.TrueFalseValue, term.TextOperator, term.TextValue, term.OtherVariableName))
                : first && terms.All(term => Holds(term.VariableName, term.Operator, term.Literal, term.TrueFalseValue, term.TextOperator, term.TextValue, term.OtherVariableName));
            if (holds) eligible.Add(new(rule.SlidePartName, rule.Action, rule.RuleId, rule.Order));
            else if (rule.ElseAction is { } taken) eligible.Add(new(rule.SlidePartName, taken, rule.RuleId, rule.Order));
        }
        _ = _navigation.Evaluate([], validated, actionBudget);
        return _navigation.Evaluate(observations, eligible, actionBudget);
    }
}
