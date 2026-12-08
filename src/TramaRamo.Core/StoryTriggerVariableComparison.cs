using System.Xml.Linq;

namespace TramaRamo.Core;

/// <summary>The type of a closed user variable that a trigger condition may test (round 78).</summary>
public enum StoryConditionVariableType { Number, TrueFalse, Text }

/// <summary>A closed non-random user variable of any condition type, for comparing one variable with another (round 78).</summary>
public sealed record StoryComparisonVariable(string Id, string Name, StoryConditionVariableType Type)
{
    public override string ToString() => Name;
}

/// <summary>One operator the Trigger Wizard offers for a variable of a given type: the stored token and its list label.</summary>
public sealed record StoryComparisonOperator(string Token, string Label)
{
    public override string ToString() => Label;
}

/// <summary>A stored condition that compares Variable with OtherVariable, of the same type, by the op token Operator (round 78).</summary>
public sealed record StoryVariableComparisonCondition(string Id, string VersionId, string VariableId, string VariableName,
    string OtherVariableId, string OtherVariableName, StoryConditionVariableType Type, string Operator);

public static class StoryVariableComparisons
{
    /// <summary>
    /// The operators a comparison of two variables of <paramref name="type"/> can store: the six Number comparisons, the
    /// four Text comparisons, and equality for True/False (the only True/False operator TramaRamo maps since round 75).
    /// </summary>
    public static IReadOnlyList<StoryComparisonOperator> Operators(StoryConditionVariableType type) => type switch
    {
        StoryConditionVariableType.Number => StoryNumberComparisons.All.Select(c => new StoryComparisonOperator(StoryNumberComparisons.Token(c),
            StoryNumberComparisons.Symbol(c) + " (" + StoryNumberComparisons.Words(c) + ")")).ToArray(),
        StoryConditionVariableType.TrueFalse => [new StoryComparisonOperator("eq", "= (is equal to)")],
        StoryConditionVariableType.Text => StoryTextComparisons.All.Select(c => new StoryComparisonOperator(StoryTextComparisons.Token(c), StoryTextComparisons.Label(c))).ToArray(),
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    public static bool IsOperator(StoryConditionVariableType type, string? token) =>
        Enum.IsDefined(type) && Operators(type).Any(choice => choice.Token == token);

    /// <summary>"Score > Target", "Done = Flag", "Answer ≠ Expected (ignore case)": the variable names, unquoted.</summary>
    public static string Describe(string variableName, StoryConditionVariableType type, string token, string otherVariableName)
    {
        if (!IsOperator(type, token)) throw new ArgumentOutOfRangeException(nameof(token));
        return type switch
        {
            StoryConditionVariableType.Number when StoryNumberComparisons.TryParse(token, out var number) =>
                variableName + " " + StoryNumberComparisons.Symbol(number) + " " + otherVariableName,
            StoryConditionVariableType.Text when StoryTextComparisons.TryParse(token, out var text) =>
                variableName + (StoryTextComparisons.IsNegated(text) ? " ≠ " : " = ") + otherVariableName + (StoryTextComparisons.IgnoresCase(text) ? " (ignore case)" : ""),
            _ => variableName + " = " + otherVariableName
        };
    }
}

/// <summary>
/// Round 78: a condition that compares a variable with another variable of the same type. Storyline 3.130's own save
/// (`storyline-roundtrip\r78cap\R78-CAPTURE.md`), after the Trigger Wizard switched "value" to "variable" on six
/// conditions (Number = and >, True/False =, Text = and ≠ ignore case), changed exactly two attributes on each:
/// dataType="value" became "var" and varG2 the chosen variable. Everything else stayed, including the identities and the
/// now unused literal (floatVal1, boolVal or strVal1, left stale) and a Text condition's empty localizedValue1. The
/// wizard offers only variables of the same type, without the tested variable itself. TramaRamo writes the same form;
/// a new comparison carries the literal of an empty value test (0, True, or blank text).
/// </summary>
public sealed partial class StoryProject
{
    // dataType="value" with varG2 all zeros compares with the stored literal (other stays null); dataType="var" compares
    // with varG2, which must be another mapped variable of the same type.
    private static bool TryMapComparand<T>(XElement condition, IReadOnlyDictionary<string, T> sameType, out T? other) where T : class
    {
        other = null;
        var second = A(condition, "varG2");
        switch (A(condition, "dataType"))
        {
            case "value": return second == Guid.Empty.ToString() || IsLeftoverStateTest(condition, condition.Name.Namespace);
            case "var":
                if (second.Equals(A(condition, "varG"), StringComparison.OrdinalIgnoreCase) || !sameType.TryGetValue(second, out var found)) return false;
                other = found; return true;
            default: return false;
        }
    }

    // Turning a variable comparison back into a value test (UpdateNumberCondition, UpdateTrueFalseCondition,
    // UpdateTextCondition) clears exactly what Storyline's switch to "variable" set.
    private static IEnumerable<TextPatch> ValueComparandPatches(NumberConditionTarget target)
    {
        if (!target.Item.IsVariableComparison) yield break;
        yield return target.Xml.Attribute(target.Condition, "dataType", "value");
        yield return target.Xml.Attribute(target.Condition, "varG2", Guid.Empty.ToString());
    }

    private IReadOnlyList<StoryComparisonVariable> ResolveComparisonVariables() =>
        ResolveNumberConditionVariables().Select(v => new StoryComparisonVariable(v.Id, v.Name, StoryConditionVariableType.Number))
            .Concat(ResolveTrueFalseConditionVariables().Select(v => new StoryComparisonVariable(v.Id, v.Name, StoryConditionVariableType.TrueFalse)))
            .Concat(ResolveTextConditionVariables().Select(v => new StoryComparisonVariable(v.Id, v.Name, StoryConditionVariableType.Text))).ToArray();

    // The variables that have at least one other mapped variable of their type to be compared with.
    private IReadOnlyList<StoryComparisonVariable> ResolveComparableVariables()
    {
        var all = ResolveComparisonVariables();
        return all.Where(variable => all.Count(other => other.Type == variable.Type) > 1).ToArray();
    }

    private (StoryComparisonVariable Variable, StoryComparisonVariable Other) ResolveComparisonPair(string variableId, string otherVariableId, string token)
    {
        var all = ResolveComparisonVariables();
        var variable = all.SingleOrDefault(item => item.Id.Equals(variableId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Choose one mapped non-random user Number, True/False or Text variable.");
        var other = all.SingleOrDefault(item => item.Id.Equals(otherVariableId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Choose one mapped non-random user variable to compare with.");
        if (other.Type != variable.Type) throw new InvalidOperationException("Compare a variable only with another variable of the same type.");
        if (other.Id.Equals(variable.Id, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("A variable comparison needs two different variables.");
        if (!StoryVariableComparisons.IsOperator(variable.Type, token)) throw new ArgumentOutOfRangeException(nameof(token), "Choose an operator offered for this variable type.");
        return (variable, other);
    }

    /// <summary>The variables a comparison joined by <paramref name="join"/> can test: each has another variable of its type. Empty when the trigger cannot take one.</summary>
    public IReadOnlyList<StoryComparisonVariable> GetVariableComparisonVariables(StorySlide? slide, string? triggerId, StoryConditionJoin join = StoryConditionJoin.And)
    {
        if (slide == null || triggerId == null || !Enum.IsDefined(join)) return [];
        try { _ = ResolveNumberConditionAddTarget(slide, triggerId, join); return ResolveComparableVariables(); }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return []; }
    }

    /// <summary>The variables <paramref name="variableId"/> can be compared with: the other mapped variables of its type, in project order.</summary>
    public IReadOnlyList<StoryComparisonVariable> GetComparisonPartners(string? variableId)
    {
        if (variableId == null) return [];
        try
        {
            var all = ResolveComparisonVariables();
            var variable = all.SingleOrDefault(item => item.Id.Equals(variableId, StringComparison.OrdinalIgnoreCase));
            return variable == null ? [] : all.Where(item => item.Type == variable.Type && !item.Id.Equals(variable.Id, StringComparison.OrdinalIgnoreCase)).ToArray();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return []; }
    }

    public bool CanAddVariableComparison(StorySlide? slide, string? triggerId, StoryConditionJoin join = StoryConditionJoin.And) =>
        GetVariableComparisonVariables(slide, triggerId, join).Count > 0;

    /// <summary>
    /// Appends one condition comparing <paramref name="variableId"/> with <paramref name="otherVariableId"/>, a different
    /// variable of the same type, by the stored op <paramref name="token"/> (one of <see cref="StoryVariableComparisons.Operators"/>),
    /// in Storyline's native form. On a trigger that already has conditions it joins them with <paramref name="join"/>.
    /// </summary>
    public StoryVariableComparisonCondition AddVariableComparisonCondition(StorySlide slide, string triggerId, string variableId, string otherVariableId,
        string token, StoryConditionJoin join = StoryConditionJoin.And)
    {
        if (!Enum.IsDefined(join)) throw new ArgumentOutOfRangeException(nameof(join), "Choose AND or OR.");
        var (target, conditionList) = ResolveNumberConditionAddTarget(slide, triggerId, join);
        var (variable, other) = ResolveComparisonPair(variableId, otherVariableId, token);
        var ids = NewReservedIdentities(2); var ns = conditionList.Name.Namespace;
        var node = new XElement(ns + "trigCond", new XAttribute("g", ids[0]), new XAttribute("verG", ids[1]),
            new XAttribute("lightBox", "false"), new XAttribute("op", token), new XAttribute("strVal1", ""),
            new XAttribute("strVal2", ""), new XAttribute("floatVal1", "0"), new XAttribute("floatVal2", "0"),
            new XAttribute("boolVal", variable.Type == StoryConditionVariableType.TrueFalse ? "True" : ""), new XAttribute("varG", variable.Id),
            new XAttribute("varG2", other.Id), new XAttribute("dataType", "var"), new XAttribute("andOr", conditionList.HasElements ? JoinToken(join) : "and"),
            NativeEmptyShapeState(ns));
        if (variable.Type == StoryConditionVariableType.Text) node.Add(new XElement(ns + "localizedValue1"));
        var source = LexicalXml.Apply(target.Xml.Text, [target.Xml.AppendChild(conditionList, node.ToString(SaveOptions.DisableFormatting))]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(source) }, new Dictionary<string, byte[]>(), []);
        return new(ids[0], ids[1], variable.Id, variable.Name, other.Id, other.Name, variable.Type, token);
    }

    /// <summary>The variables an existing condition may test when it becomes or stays a variable comparison: the mapped variables of its type that have a partner.</summary>
    public IReadOnlyList<StoryComparisonVariable> GetVariableComparisonChoices(StorySlide? slide, string? conditionId)
    {
        if (slide == null || conditionId == null) return [];
        try
        {
            var selected = ResolveNumberEqualsConditions(slide).Single(target => target.Item.ConditionId.Equals(conditionId, StringComparison.OrdinalIgnoreCase));
            if (IsLeftoverStateTest(selected.Condition, selected.Condition.Name.Namespace)) return [];
            var type = selected.Item.VariableType;
            return ResolveComparableVariables().Where(variable => variable.Type == type).ToArray();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return []; }
    }

    /// <summary>
    /// Makes one mapped condition compare <paramref name="variableId"/> with <paramref name="otherVariableId"/> by
    /// <paramref name="token"/>, in one Undo step: a value test of the same type becomes a variable comparison the way
    /// Storyline's wizard switches it (dataType and varG2 change, the literal stays), and an existing comparison changes
    /// its variables or operator. The variables keep the condition's type; identities, join and trigger stay unchanged; an
    /// unchanged condition is a no-op that keeps Redo. UpdateNumberCondition, UpdateTrueFalseCondition and
    /// UpdateTextCondition turn a comparison back into a value test.
    /// </summary>
    public void UpdateVariableComparisonCondition(StorySlide slide, string conditionId, string variableId, string otherVariableId, string token)
    {
        var target = ResolveNumberEqualsConditions(slide).SingleOrDefault(item => item.Item.ConditionId.Equals(conditionId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Choose one current mapped condition.");
        if (IsLeftoverStateTest(target.Condition, target.Condition.Name.Namespace))
            throw new NotSupportedException("This condition keeps fields left from an object-state test; delete it and add a variable comparison instead.");
        var (variable, other) = ResolveComparisonPair(variableId, otherVariableId, token);
        if (variable.Type != target.Item.VariableType)
            throw new NotSupportedException("A condition keeps its variable type; delete it and add a new one to test another type.");
        var patches = new List<TextPatch>();
        if (!A(target.Condition, "varG").Equals(variable.Id, StringComparison.OrdinalIgnoreCase)) patches.Add(target.Xml.Attribute(target.Condition, "varG", variable.Id));
        if (A(target.Condition, "op") != token) patches.Add(target.Xml.Attribute(target.Condition, "op", token));
        if (A(target.Condition, "dataType") != "var") patches.Add(target.Xml.Attribute(target.Condition, "dataType", "var"));
        if (!A(target.Condition, "varG2").Equals(other.Id, StringComparison.OrdinalIgnoreCase)) patches.Add(target.Xml.Attribute(target.Condition, "varG2", other.Id));
        if (patches.Count == 0) return;
        var source = LexicalXml.Apply(target.Xml.Text, patches);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(source) }, new Dictionary<string, byte[]>(), []);
    }
}
