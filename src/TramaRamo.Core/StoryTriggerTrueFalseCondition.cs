using System.Globalization;
using System.Xml.Linq;

namespace TramaRamo.Core;

/// <summary>A closed non-random user True/False variable that a trigger condition may test (round 75).</summary>
public sealed record StoryTrueFalseConditionVariable(string Id, string Name, bool DefaultValue)
{
    public override string ToString() => Name;
}

/// <summary>A stored True/False condition: the variable must equal Value (round 75).</summary>
public sealed record StoryTrueFalseCondition(string Id, string VersionId, string VariableId, string VariableName, bool Value);

/// <summary>
/// A condition mapped by <see cref="StoryProject"/>: a Number comparison, a True/False test when TrueFalseValue is set, or
/// (round 77) a Text comparison when TextOperator is set. Round 78: with OtherVariableId set, the variable is compared with
/// that variable of the same type, and Literal, TrueFalseValue and TextValue only carry the stale stored values.
/// </summary>
internal sealed record StoryMappedVariableCondition(
    string VariableId, string VariableName, double Literal, StoryNumberComparison Comparison, bool? TrueFalseValue,
    StoryTextComparison? TextOperator = null, string? TextValue = null, string? OtherVariableId = null, string? OtherVariableName = null);

/// <summary>
/// Round 75: True/False variable conditions on direct base-slide navigation triggers. The native form is taken from
/// Storyline's own saves in the corpus (253 conditions in 5 courses, `round12-scripts\dump-cond.ps1`): a trigCond with
/// the same 13 attributes and empty shapeState as a Number condition, op="eq", dataType="value", varG the True/False
/// variable, varG2 all zeros, and boolVal "True" or "False". Storyline leaves floatVal1 as it was (0 or a stale number);
/// TramaRamo writes "0". A True/False condition joins Number conditions in the same AND or OR group.
/// </summary>
public sealed partial class StoryProject
{
    private IReadOnlyList<StoryTrueFalseConditionVariable> ResolveTrueFalseConditionVariables() =>
        ClosedConditionVariables(IsBooleanVariableType).Select(variable => A(variable, "val").Trim() switch
        {
            var value when value.Equals("true", StringComparison.OrdinalIgnoreCase) => new StoryTrueFalseConditionVariable(A(variable, "g"), A(variable, "name"), true),
            var value when value.Equals("false", StringComparison.OrdinalIgnoreCase) => new StoryTrueFalseConditionVariable(A(variable, "g"), A(variable, "name"), false),
            _ => null
        }).OfType<StoryTrueFalseConditionVariable>().ToArray();

    // A condition on a mapped Text variable is a Text comparison (round 77); one with a non-empty boolVal is a True/False
    // test; anything else must be the exact Number form. Round 78: a condition on a mapped True/False variable is a
    // True/False test even with an empty boolVal, which only a variable comparison may carry.
    private static StoryMappedVariableCondition MapVariableCondition(XElement condition, XNamespace ns,
        IReadOnlyDictionary<string, StoryNumberConditionVariable> numbers, IReadOnlyDictionary<string, StoryTrueFalseConditionVariable> trueFalse,
        IReadOnlyDictionary<string, StoryTextConditionVariable> texts)
    {
        if (texts.TryGetValue(A(condition, "varG"), out var text)) return MapTextCondition(condition, ns, text, texts);
        if (A(condition, "boolVal").Length == 0 && !trueFalse.ContainsKey(A(condition, "varG")))
        {
            var (variable, literal, comparison, otherNumber) = MapNumberCondition(condition, ns, numbers);
            return new(variable.Id, variable.Name, literal, comparison, null, OtherVariableId: otherNumber?.Id, OtherVariableName: otherNumber?.Name);
        }
        var attributes = condition.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).ToArray();
        var names = new HashSet<string>(StringComparer.Ordinal) { "g", "verG", "lightBox", "op", "strVal1", "strVal2", "floatVal1", "floatVal2", "boolVal", "varG", "varG2", "dataType", "andOr" };
        var children = condition.Elements().ToArray();
        if (condition.Name.Namespace != ns || condition.Name.LocalName != "trigCond"
            || children.Length > 1 || children.Length == 1 && !IsNativeEmptyShapeState(children[0], ns)
            || condition.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value)) || attributes.Length != names.Count
            || attributes.Any(attribute => attribute.Name.Namespace != XNamespace.None || !names.Contains(attribute.Name.LocalName))
            || A(condition, "lightBox") != "false" || A(condition, "op") != "eq" || A(condition, "strVal1").Length != 0
            || A(condition, "strVal2").Length != 0 || A(condition, "floatVal2") != "0" || !TryMapComparand(condition, trueFalse, out var other)
            || A(condition, "boolVal") is not ("True" or "False") && !(other != null && A(condition, "boolVal").Length == 0)
            || !double.TryParse(A(condition, "floatVal1"), NumberStyles.Float, CultureInfo.InvariantCulture, out var stale) || !double.IsFinite(stale)
            || A(condition, "andOr") is not ("and" or "or"))
            throw new NotSupportedException("This trigger condition is outside the exact True/False source contract.");
        var conditionId = A(condition, "g"); var versionId = A(condition, "verG");
        if (!Guid.TryParseExact(conditionId, "D", out var parsedCondition) || parsedCondition == Guid.Empty
            || !Guid.TryParseExact(versionId, "D", out var parsedVersion) || parsedVersion == Guid.Empty
            || conditionId.Equals(versionId, StringComparison.OrdinalIgnoreCase) || !trueFalse.TryGetValue(A(condition, "varG"), out var tested))
            throw new NotSupportedException("The condition identities or True/False variable are not mapped.");
        return new(tested.Id, tested.Name, 0, StoryNumberComparison.Equal, A(condition, "boolVal") == "True", OtherVariableId: other?.Id, OtherVariableName: other?.Name);
    }

    /// <summary>The True/False variables a condition joined by <paramref name="join"/> can test; empty when the trigger cannot take one.</summary>
    public IReadOnlyList<StoryTrueFalseConditionVariable> GetTrueFalseConditionVariables(StorySlide? slide, string? triggerId,
        StoryConditionJoin join = StoryConditionJoin.And)
    {
        if (slide == null || triggerId == null || !Enum.IsDefined(join)) return [];
        try { _ = ResolveNumberConditionAddTarget(slide, triggerId, join); return ResolveTrueFalseConditionVariables(); }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return []; }
    }

    public bool CanAddTrueFalseCondition(StorySlide? slide, string? triggerId, string? variableId, StoryConditionJoin join = StoryConditionJoin.And) =>
        variableId != null && GetTrueFalseConditionVariables(slide, triggerId, join).Count(variable => variable.Id.Equals(variableId, StringComparison.OrdinalIgnoreCase)) == 1;

    /// <summary>
    /// Appends one "True/False variable equals True or False" condition to a closed direct slide-navigation trigger, in
    /// Storyline's native form. On a trigger that already has conditions it joins them with <paramref name="join"/>.
    /// </summary>
    public StoryTrueFalseCondition AddTrueFalseCondition(StorySlide slide, string triggerId, string variableId, bool value,
        StoryConditionJoin join = StoryConditionJoin.And)
    {
        if (!Enum.IsDefined(join)) throw new ArgumentOutOfRangeException(nameof(join), "Choose AND or OR.");
        var (target, conditionList) = ResolveNumberConditionAddTarget(slide, triggerId, join);
        var variable = ResolveTrueFalseConditionVariables().SingleOrDefault(item => item.Id.Equals(variableId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Choose one mapped non-random user True/False variable.");
        var reserved = _entrySizes.Keys.Where(IsXmlPart).SelectMany(partName =>
        {
            var document = StructuralXmlFor(GetPart(partName)).Document.Root!;
            return document.DescendantsAndSelf().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).Select(attribute => attribute.Value)
                .Concat(document.DescendantNodes().OfType<XText>().Select(text => text.Value));
        }).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string NewIdentity() { string identity; do { identity = Guid.NewGuid().ToString(); } while (!reserved.Add(identity)); return identity; }
        var id = NewIdentity(); var versionId = NewIdentity(); var ns = conditionList.Name.Namespace;
        var node = new XElement(ns + "trigCond", new XAttribute("g", id), new XAttribute("verG", versionId),
            new XAttribute("lightBox", "false"), new XAttribute("op", "eq"), new XAttribute("strVal1", ""),
            new XAttribute("strVal2", ""), new XAttribute("floatVal1", "0"), new XAttribute("floatVal2", "0"),
            new XAttribute("boolVal", value ? "True" : "False"), new XAttribute("varG", variable.Id), new XAttribute("varG2", Guid.Empty.ToString()),
            new XAttribute("dataType", "value"), new XAttribute("andOr", conditionList.HasElements ? JoinToken(join) : "and"), NativeEmptyShapeState(ns));
        var text = LexicalXml.Apply(target.Xml.Text, [target.Xml.AppendChild(conditionList, node.ToString(SaveOptions.DisableFormatting))]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
        return new(id, versionId, variable.Id, variable.Name, value);
    }

    /// <summary>The True/False variables an existing True/False condition may test instead; empty for any other condition.</summary>
    public IReadOnlyList<StoryTrueFalseConditionVariable> GetTrueFalseConditionVariableChoices(StorySlide? slide, string? conditionId)
    {
        if (slide == null || conditionId == null) return [];
        try
        {
            var selected = ResolveNumberEqualsConditions(slide).Single(target => target.Item.ConditionId.Equals(conditionId, StringComparison.OrdinalIgnoreCase));
            return selected.Item.IsTrueFalse ? ResolveTrueFalseConditionVariables() : [];
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return []; }
    }

    /// <summary>
    /// Changes the variable and/or the True/False value of one mapped True/False condition, in one Undo step. Identities,
    /// join and trigger stay unchanged; an unchanged pair is a no-op that keeps Redo.
    /// </summary>
    public void UpdateTrueFalseCondition(StorySlide slide, string conditionId, string variableId, bool value)
    {
        var target = ResolveNumberEqualsConditions(slide).SingleOrDefault(item => item.Item.ConditionId.Equals(conditionId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Choose one current mapped condition.");
        if (!target.Item.IsTrueFalse) throw new NotSupportedException("Change a Number condition with UpdateNumberCondition.");
        var variable = ResolveTrueFalseConditionVariables().SingleOrDefault(item => item.Id.Equals(variableId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Choose one mapped non-random user True/False variable.");
        var patches = new List<TextPatch>();
        if (!A(target.Condition, "varG").Equals(variable.Id, StringComparison.OrdinalIgnoreCase)) patches.Add(target.Xml.Attribute(target.Condition, "varG", variable.Id));
        var token = value ? "True" : "False";
        if (A(target.Condition, "boolVal") != token) patches.Add(target.Xml.Attribute(target.Condition, "boolVal", token));
        patches.AddRange(ValueComparandPatches(target)); // round 78: a variable comparison becomes a value test again
        if (patches.Count == 0) return;
        var text = LexicalXml.Apply(target.Xml.Text, patches);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }
}
