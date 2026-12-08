using System.Globalization;
using System.Xml.Linq;

namespace TramaRamo.Core;

/// <summary>
/// The four Text comparisons Storyline 3.130's Trigger Wizard offers for a Text variable (round 77 capture), in its list
/// order: = (is equal to), = (is equal to - ignore case), ≠ (is not equal to), ≠ (is not equal to - ignore case).
/// </summary>
public enum StoryTextComparison { Equal, EqualIgnoreCase, NotEqual, NotEqualIgnoreCase }

public static class StoryTextComparisons
{
    public static IReadOnlyList<StoryTextComparison> All { get; } =
        [StoryTextComparison.Equal, StoryTextComparison.EqualIgnoreCase, StoryTextComparison.NotEqual, StoryTextComparison.NotEqualIgnoreCase];

    /// <summary>The op token Storyline stores (round 77 capture: eq, eqIgnore, noteq, noteqIgnore).</summary>
    public static string Token(StoryTextComparison comparison) => comparison switch
    {
        StoryTextComparison.Equal => "eq",
        StoryTextComparison.EqualIgnoreCase => "eqIgnore",
        StoryTextComparison.NotEqual => "noteq",
        StoryTextComparison.NotEqualIgnoreCase => "noteqIgnore",
        _ => throw new ArgumentOutOfRangeException(nameof(comparison))
    };

    public static bool TryParse(string? token, out StoryTextComparison comparison)
    {
        switch (token)
        {
            case "eq": comparison = StoryTextComparison.Equal; return true;
            case "eqIgnore": comparison = StoryTextComparison.EqualIgnoreCase; return true;
            case "noteq": comparison = StoryTextComparison.NotEqual; return true;
            case "noteqIgnore": comparison = StoryTextComparison.NotEqualIgnoreCase; return true;
            default: comparison = StoryTextComparison.Equal; return false;
        }
    }

    public static bool IgnoresCase(StoryTextComparison comparison) => comparison is StoryTextComparison.EqualIgnoreCase or StoryTextComparison.NotEqualIgnoreCase;
    public static bool IsNegated(StoryTextComparison comparison) => comparison is StoryTextComparison.NotEqual or StoryTextComparison.NotEqualIgnoreCase;

    /// <summary>The words Storyline's operator list shows.</summary>
    public static string Label(StoryTextComparison comparison) => comparison switch
    {
        StoryTextComparison.Equal => "= (is equal to)",
        StoryTextComparison.EqualIgnoreCase => "= (is equal to - ignore case)",
        StoryTextComparison.NotEqual => "≠ (is not equal to)",
        StoryTextComparison.NotEqualIgnoreCase => "≠ (is not equal to - ignore case)",
        _ => throw new ArgumentOutOfRangeException(nameof(comparison))
    };

    /// <summary>"Name = "text"", "Name ≠ "text" (ignore case)": the way the trigger panel reads, with the text quoted.</summary>
    public static string Describe(string variableName, StoryTextComparison comparison, string text) =>
        variableName + (IsNegated(comparison) ? " ≠ " : " = ") + Quote(text) + (IgnoresCase(comparison) ? " (ignore case)" : "");

    internal static string Quote(string text) =>
        "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t") + "\"";

    /// <summary>
    /// Ordinal comparison, or with the ignore-case forms an ordinal comparison that ignores case. Storyline's player
    /// rules for culture-specific case folding are not captured; the preview folds case invariantly.
    /// </summary>
    public static bool Evaluate(StoryTextComparison comparison, string value, string literal)
    {
        ArgumentNullException.ThrowIfNull(value); ArgumentNullException.ThrowIfNull(literal);
        var equal = string.Equals(value, literal, IgnoresCase(comparison) ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        return IsNegated(comparison) ? !equal : equal;
    }
}

/// <summary>A closed non-random user Text variable that a trigger condition may test (round 77).</summary>
public sealed record StoryTextConditionVariable(string Id, string Name, string DefaultValue)
{
    public override string ToString() => Name;
}

/// <summary>A stored Text condition: the variable compared with Text by Operator (round 77).</summary>
public sealed record StoryTextCondition(string Id, string VersionId, string VariableId, string VariableName, StoryTextComparison Operator, string Text);

/// <summary>
/// Round 77: Text variable conditions on direct base-slide navigation triggers. The native form is the one corpus sample
/// (`round12-scripts\dump-cond-types.out.txt`) and Storyline 3.130's own save of all four operators
/// (`storyline-roundtrip\r77cap`): a trigCond with the same 13 attributes and empty shapeState as a Number condition,
/// op eq / eqIgnore / noteq / noteqIgnore, strVal1 the text (empty for "(blank)"), boolVal "", floatVal1 "0",
/// dataType="value", varG the Text variable and varG2 all zeros. Storyline 3.130 also writes an empty
/// &lt;localizedValue1 /&gt; after the shapeState of every Text condition (and of no other kind, round 77 round trip); the
/// older corpus sample has none. Both read; TramaRamo writes the 3.130 form. A Text condition joins Number and True/False
/// conditions in the same AND or OR group.
/// </summary>
public sealed partial class StoryProject
{
    /// <summary>The longest condition text TramaRamo writes.</summary>
    public const int MaxConditionTextLength = 1024;

    private IReadOnlyList<StoryTextConditionVariable> ResolveTextConditionVariables() =>
        ClosedConditionVariables(IsTextVariableType).Select(variable => new StoryTextConditionVariable(A(variable, "g"), A(variable, "name"), A(variable, "val")))
            .ToArray();

    /// <summary>
    /// A condition text TramaRamo can store: one line of at most <see cref="MaxConditionTextLength"/> characters with no
    /// control characters and no broken surrogate pairs (Storyline's Trigger Wizard takes one line). Empty means "(blank)".
    /// </summary>
    public static bool IsValidConditionText(string? text)
    {
        if (text == null || text.Length > MaxConditionTextLength) return false;
        for (var index = 0; index < text.Length; index++)
        {
            var c = text[index];
            if (char.IsControl(c) || c is '\uFFFE' or '\uFFFF') return false;
            if (char.IsHighSurrogate(c)) { if (index + 1 >= text.Length || !char.IsLowSurrogate(text[index + 1])) return false; index++; }
            else if (char.IsLowSurrogate(c)) return false;
        }
        return true;
    }

    private static StoryMappedVariableCondition MapTextCondition(XElement condition, XNamespace ns, StoryTextConditionVariable tested,
        IReadOnlyDictionary<string, StoryTextConditionVariable> texts)
    {
        var attributes = condition.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).ToArray();
        var names = new HashSet<string>(StringComparer.Ordinal) { "g", "verG", "lightBox", "op", "strVal1", "strVal2", "floatVal1", "floatVal2", "boolVal", "varG", "varG2", "dataType", "andOr" };
        var children = condition.Elements().ToArray();
        if (condition.Name.Namespace != ns || condition.Name.LocalName != "trigCond"
            || children.Length > 2 || children.Length >= 1 && !IsNativeEmptyShapeState(children[0], ns)
            || children.Length == 2 && !IsNativeEmptyLocalizedValue(children[1], ns)
            || condition.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value)) || attributes.Length != names.Count
            || attributes.Any(attribute => attribute.Name.Namespace != XNamespace.None || !names.Contains(attribute.Name.LocalName))
            || A(condition, "lightBox") != "false" || !StoryTextComparisons.TryParse(A(condition, "op"), out var comparison)
            || !IsValidConditionText(A(condition, "strVal1")) || A(condition, "strVal2").Length != 0 || A(condition, "floatVal2") != "0"
            || A(condition, "boolVal").Length != 0
            || !double.TryParse(A(condition, "floatVal1"), NumberStyles.Float, CultureInfo.InvariantCulture, out var stale) || !double.IsFinite(stale)
            || !TryMapComparand(condition, texts, out var other) || A(condition, "andOr") is not ("and" or "or"))
            throw new NotSupportedException("This trigger condition is outside the exact Text source contract.");
        var conditionId = A(condition, "g"); var versionId = A(condition, "verG");
        if (!Guid.TryParseExact(conditionId, "D", out var parsedCondition) || parsedCondition == Guid.Empty
            || !Guid.TryParseExact(versionId, "D", out var parsedVersion) || parsedVersion == Guid.Empty
            || conditionId.Equals(versionId, StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("The condition identities are not mapped.");
        return new(tested.Id, tested.Name, 0, StoryNumberComparison.Equal, null, comparison, A(condition, "strVal1"), other?.Id, other?.Name);
    }

    // Storyline 3.130's empty per-condition localized text (round 77 round trip): no attributes, no content.
    internal static bool IsNativeEmptyLocalizedValue(XElement element, XNamespace ns) =>
        element.Name == ns + "localizedValue1" && !element.Nodes().Any() && !element.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration);

    /// <summary>The Text variables a condition joined by <paramref name="join"/> can test; empty when the trigger cannot take one.</summary>
    public IReadOnlyList<StoryTextConditionVariable> GetTextConditionVariables(StorySlide? slide, string? triggerId,
        StoryConditionJoin join = StoryConditionJoin.And)
    {
        if (slide == null || triggerId == null || !Enum.IsDefined(join)) return [];
        try { _ = ResolveNumberConditionAddTarget(slide, triggerId, join); return ResolveTextConditionVariables(); }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return []; }
    }

    public bool CanAddTextCondition(StorySlide? slide, string? triggerId, string? variableId, StoryConditionJoin join = StoryConditionJoin.And) =>
        variableId != null && GetTextConditionVariables(slide, triggerId, join).Count(variable => variable.Id.Equals(variableId, StringComparison.OrdinalIgnoreCase)) == 1;

    /// <summary>
    /// Appends one "Text variable compared with a text" condition to a closed direct slide-navigation trigger, in
    /// Storyline's native form. On a trigger that already has conditions it joins them with <paramref name="join"/>.
    /// </summary>
    public StoryTextCondition AddTextCondition(StorySlide slide, string triggerId, string variableId, StoryTextComparison comparison, string text,
        StoryConditionJoin join = StoryConditionJoin.And)
    {
        if (!Enum.IsDefined(comparison)) throw new ArgumentOutOfRangeException(nameof(comparison), "Choose a supported Text comparison.");
        if (!Enum.IsDefined(join)) throw new ArgumentOutOfRangeException(nameof(join), "Choose AND or OR.");
        if (!IsValidConditionText(text)) throw new ArgumentException($"Enter one line of at most {MaxConditionTextLength} characters without control characters.", nameof(text));
        var (target, conditionList) = ResolveNumberConditionAddTarget(slide, triggerId, join);
        var variable = ResolveTextConditionVariables().SingleOrDefault(item => item.Id.Equals(variableId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Choose one mapped non-random user Text variable.");
        var ids = NewReservedIdentities(2); var ns = conditionList.Name.Namespace;
        var node = new XElement(ns + "trigCond", new XAttribute("g", ids[0]), new XAttribute("verG", ids[1]),
            new XAttribute("lightBox", "false"), new XAttribute("op", StoryTextComparisons.Token(comparison)), new XAttribute("strVal1", text),
            new XAttribute("strVal2", ""), new XAttribute("floatVal1", "0"), new XAttribute("floatVal2", "0"),
            new XAttribute("boolVal", ""), new XAttribute("varG", variable.Id), new XAttribute("varG2", Guid.Empty.ToString()),
            new XAttribute("dataType", "value"), new XAttribute("andOr", conditionList.HasElements ? JoinToken(join) : "and"), NativeEmptyShapeState(ns),
            new XElement(ns + "localizedValue1"));
        var source = LexicalXml.Apply(target.Xml.Text, [target.Xml.AppendChild(conditionList, node.ToString(SaveOptions.DisableFormatting))]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(source) }, new Dictionary<string, byte[]>(), []);
        return new(ids[0], ids[1], variable.Id, variable.Name, comparison, text);
    }

    /// <summary>The Text variables an existing Text condition may test instead; empty for any other condition.</summary>
    public IReadOnlyList<StoryTextConditionVariable> GetTextConditionVariableChoices(StorySlide? slide, string? conditionId)
    {
        if (slide == null || conditionId == null) return [];
        try
        {
            var selected = ResolveNumberEqualsConditions(slide).Single(target => target.Item.ConditionId.Equals(conditionId, StringComparison.OrdinalIgnoreCase));
            return selected.Item.IsText ? ResolveTextConditionVariables() : [];
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return []; }
    }

    /// <summary>
    /// Changes the variable, operator and/or text of one mapped Text condition, in one Undo step. Identities, join and
    /// trigger stay unchanged; an unchanged triple is a no-op that keeps Redo.
    /// </summary>
    public void UpdateTextCondition(StorySlide slide, string conditionId, string variableId, StoryTextComparison comparison, string text)
    {
        if (!Enum.IsDefined(comparison)) throw new ArgumentOutOfRangeException(nameof(comparison), "Choose a supported Text comparison.");
        if (!IsValidConditionText(text)) throw new ArgumentException($"Enter one line of at most {MaxConditionTextLength} characters without control characters.", nameof(text));
        var target = ResolveNumberEqualsConditions(slide).SingleOrDefault(item => item.Item.ConditionId.Equals(conditionId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Choose one current mapped condition.");
        if (!target.Item.IsText) throw new NotSupportedException("This is not a Text condition.");
        var variable = ResolveTextConditionVariables().SingleOrDefault(item => item.Id.Equals(variableId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Choose one mapped non-random user Text variable.");
        var patches = new List<TextPatch>();
        if (!A(target.Condition, "varG").Equals(variable.Id, StringComparison.OrdinalIgnoreCase)) patches.Add(target.Xml.Attribute(target.Condition, "varG", variable.Id));
        var token = StoryTextComparisons.Token(comparison);
        if (A(target.Condition, "op") != token) patches.Add(target.Xml.Attribute(target.Condition, "op", token));
        if (A(target.Condition, "strVal1") != text) patches.Add(target.Xml.Attribute(target.Condition, "strVal1", text));
        patches.AddRange(ValueComparandPatches(target)); // round 78: a variable comparison becomes a value test again
        if (patches.Count == 0) return;
        var source = LexicalXml.Apply(target.Xml.Text, patches);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(source) }, new Dictionary<string, byte[]>(), []);
    }
}
