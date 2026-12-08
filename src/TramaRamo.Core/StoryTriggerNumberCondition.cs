using System.Globalization;
using System.Xml.Linq;

namespace TramaRamo.Core;

/// <summary>How the conditions of one trigger join (round 72): Storyline writes andOr="or" on each condition after the first.</summary>
public enum StoryConditionJoin { And, Or }

public sealed record StoryNumberConditionVariable(string Id, string Name, double DefaultValue)
{
    public override string ToString() => Name;
}

public sealed record StoryNumberEqualsCondition(
    string Id,
    string VersionId,
    string VariableId,
    string VariableName,
    double Literal,
    StoryNumberComparison Operator = StoryNumberComparison.Equal);

public sealed record StoryNumberEqualsConditionItem(
    string TriggerId,
    string TriggerName,
    string ConditionId,
    string ConditionVersionId,
    string VariableId,
    string VariableName,
    double Literal,
    StoryNumberComparison Operator = StoryNumberComparison.Equal,
    StoryConditionJoin GroupJoin = StoryConditionJoin.And,
    bool? TrueFalseValue = null,
    StoryTextComparison? TextOperator = null,
    string? TextValue = null,
    string? OtherVariableId = null,
    string? OtherVariableName = null,
    string LayerId = "")
{
    /// <summary>True when the condition's trigger is on a regular layer's own list (round 79); LayerId names the layer.</summary>
    public bool IsOnLayer => LayerId.Length > 0;
    /// <summary>True for a True/False variable condition (round 75); Literal and Operator then carry no meaning.</summary>
    public bool IsTrueFalse => TrueFalseValue.HasValue;
    /// <summary>True for a Text variable condition (round 77); TextOperator and TextValue hold it, Literal and Operator carry no meaning.</summary>
    public bool IsText => TextOperator.HasValue;
    /// <summary>True for a Number comparison.</summary>
    public bool IsNumber => !IsTrueFalse && !IsText;
    /// <summary>
    /// True when the variable is compared with another variable of the same type (round 78); OtherVariableId and
    /// OtherVariableName name it, and Literal, TrueFalseValue and TextValue only carry the stale stored values.
    /// </summary>
    public bool IsVariableComparison => OtherVariableId != null;
    public StoryConditionVariableType VariableType => IsText ? StoryConditionVariableType.Text : IsTrueFalse ? StoryConditionVariableType.TrueFalse : StoryConditionVariableType.Number;
    /// <summary>The stored op token: Storyline's spelling of Operator, TextOperator, or "eq" for a True/False test.</summary>
    public string OperatorToken => TextOperator is { } text ? StoryTextComparisons.Token(text) : IsTrueFalse ? "eq" : StoryNumberComparisons.Token(Operator);
    public string Display => $"{(string.IsNullOrWhiteSpace(TriggerName) ? TriggerId : TriggerName)}: "
        + (OtherVariableName is { } other ? StoryVariableComparisons.Describe(VariableName, VariableType, OperatorToken, other)
            : TextOperator is { } text ? StoryTextComparisons.Describe(VariableName, text, TextValue ?? "")
            : VariableName + " " + (TrueFalseValue is { } value ? "= " + (value ? "True" : "False") : $"{StoryNumberComparisons.Symbol(Operator)} {Literal.ToString("R", CultureInfo.InvariantCulture)}"));
    public override string ToString() => Display;
}

public sealed partial class StoryProject
{
    private sealed record NumberConditionTarget(
        PartDocument Part,
        LexicalXml Xml,
        XElement Trigger,
        XElement Condition,
        StoryNumberEqualsConditionItem Item);

    private IReadOnlyList<StoryNumberConditionVariable> ResolveNumberConditionVariables() =>
        ClosedConditionVariables(IsNumberVariableType).Select(variable =>
            double.TryParse(A(variable, "val"), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value)
                ? new StoryNumberConditionVariable(A(variable, "g"), A(variable, "name"), value) : null)
            .OfType<StoryNumberConditionVariable>().ToArray();

    /// <summary>The closed non-random user variables of one type that a condition may test (Number, or True/False since round 75).</summary>
    private IReadOnlyList<XElement> ClosedConditionVariables(Func<string?, bool> isType)
    {
        var root = _story.Current(_edits).Root
            ?? throw new InvalidDataException("The project root is unavailable.");
        var lists = root.Elements().Where(element => element.Name.LocalName == "varLst").ToArray();
        if (lists.Length != 1 || lists[0].Name.Namespace != root.Name.Namespace
            || lists[0].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
            throw new NotSupportedException("Number conditions require one closed direct project variable list.");
        var variables = lists[0].Elements().ToArray();
        if (variables.Length > 256 || variables.Any(variable => variable.Name.Namespace != root.Name.Namespace
                || variable.Name.LocalName != "var" || !IsPlainVariableRecord(variable)))
            throw new NotSupportedException("The project variable list is outside the closed condition contract.");
        var identities = variables.SelectMany(variable => new[] { A(variable, "g"), A(variable, "verG") }).ToArray();
        if (identities.Any(identity => !Guid.TryParseExact(identity, "D", out var parsed) || parsed == Guid.Empty)
            || identities.Distinct(StringComparer.OrdinalIgnoreCase).Count() != identities.Length)
            throw new NotSupportedException("Project variable identities are incomplete, repeated or ambiguous.");
        var names = variables.Select(variable => A(variable, "name")).ToArray();
        if (names.Any(string.IsNullOrWhiteSpace) || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length)
            throw new NotSupportedException("Project variable names are incomplete or ambiguous.");

        var result = new List<XElement>();
        foreach (var variable in variables)
        {
            // Earlier StoryCanvas records carry 8 attributes; Storyline's own add propPath="", randomMin and randomMax (11).
            var attributes = variable.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).ToArray();
            var native = variable.Attribute("propPath") != null;
            // Round 87: Storyline saves from before random variables (the bananas and dice games among them) write 7: g, verG,
            // name, dataType, val, type and propPath="", without isRandom, defaultEmptyIfZero, randomMin or randomMax. That is a
            // plain non-random user variable; a condition only reads it, and the record stays as stored.
            var older = native && attributes.Length == 7 && variable.Attribute("isRandom") == null && variable.Attribute("defaultEmptyIfZero") == null
                && variable.Attribute("randomMin") == null && variable.Attribute("randomMax") == null;
            if (!older && attributes.Length != (native ? 11 : 8) || attributes.Any(attribute => attribute.Name.Namespace != XNamespace.None
                    || attribute.Name.LocalName is not ("g" or "verG" or "name" or "dataType" or "val" or "type" or "isRandom" or "defaultEmptyIfZero"
                        or "propPath" or "randomMin" or "randomMax"))
                || native && A(variable, "propPath").Length != 0
                || !older && native && (variable.Attribute("randomMin") == null || variable.Attribute("randomMax") == null)
                || A(variable, "type") != "user" || !isType(A(variable, "dataType"))
                || !older && (A(variable, "isRandom") != "false" || A(variable, "defaultEmptyIfZero") != "false")) continue;
            result.Add(variable);
        }
        return result.AsReadOnly();
    }

    // Every native trigger condition carries this empty object-state test (953 of 953 in the corpus); Storyline rejects a self-closing trigCond.
    private static XElement NativeEmptyShapeState(XNamespace ns) => new(ns + "shapeState",
        new XAttribute("shapeG", Guid.Empty.ToString()), new XAttribute("op", "eq"), new XAttribute("name", "Normal"));

    // Round 87: a value test that Storyline turned from an object-state test keeps the old object in both varG2 and its
    // shapeState (7 of the 14 conditional jumps in mixed corpus lists; the object is not on the slide). With
    // dataType="value" neither is read; both are kept as stored, and such a condition cannot become a variable comparison.
    private static bool IsLeftoverStateTest(XElement condition, XNamespace ns)
    {
        var children = condition.Elements().ToArray();
        if (A(condition, "dataType") != "value" || children.Length != 1 || children[0].Name != ns + "shapeState" || children[0].Nodes().Any()) return false;
        var attributes = children[0].Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).ToArray();
        var stale = A(condition, "varG2");
        return attributes.Length == 3 && attributes.All(attribute => attribute.Name.Namespace == XNamespace.None && attribute.Name.LocalName is "shapeG" or "op" or "name")
            && A(children[0], "op") == "eq" && A(children[0], "name") == "Normal" && A(children[0], "shapeG").Equals(stale, StringComparison.OrdinalIgnoreCase)
            && Guid.TryParseExact(stale, "D", out var parsed) && parsed != Guid.Empty && !stale.Equals(A(condition, "varG"), StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsNativeEmptyShapeState(XElement element, XNamespace ns) =>
        element.Name == ns + "shapeState" && !element.Nodes().Any()
        && element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).Select(attribute => (attribute.Name, attribute.Value)).OrderBy(pair => pair.Name.LocalName, StringComparer.Ordinal)
            .SequenceEqual(new[] { (XName.Get("name"), "Normal"), (XName.Get("op"), "eq"), (XName.Get("shapeG"), Guid.Empty.ToString()) });

    public IReadOnlyList<StoryNumberConditionVariable> GetNumberEqualsConditionVariables(StorySlide? slide, string? triggerId) =>
        GetNumberEqualsConditionVariables(slide, triggerId, StoryConditionJoin.And);

    /// <summary>The variables a further condition joined by <paramref name="join"/> can test (round 72); empty when the trigger cannot take one.</summary>
    public IReadOnlyList<StoryNumberConditionVariable> GetNumberEqualsConditionVariables(StorySlide? slide, string? triggerId, StoryConditionJoin join)
    {
        if (slide == null || triggerId == null || !Enum.IsDefined(join)) return [];
        try
        {
            _ = ResolveNumberConditionAddTarget(slide, triggerId, join);
            return ResolveNumberConditionVariables();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return []; }
    }

    public bool CanAddNumberEqualsCondition(StorySlide? slide, string? triggerId, string? variableId) =>
        CanAddNumberEqualsCondition(slide, triggerId, variableId, StoryConditionJoin.And);

    public bool CanAddNumberEqualsCondition(StorySlide? slide, string? triggerId, string? variableId, StoryConditionJoin join)
    {
        if (slide == null || triggerId == null || variableId == null || !Enum.IsDefined(join)) return false;
        try
        {
            _ = ResolveNumberConditionAddTarget(slide, triggerId, join);
            return ResolveNumberConditionVariables().Count(variable => variable.Id.Equals(variableId, StringComparison.OrdinalIgnoreCase)) == 1;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return false; }
    }

    /// <summary>The most Number conditions one trigger may hold, all joined with AND (round 71) or all with OR (round 72).</summary>
    public const int MaxNumberAndConditions = 8;

    /// <summary>
    /// The join of one condition list (round 72). Storyline's own save of an OR group (round 72 capture) keeps
    /// andOr="and" on the first condition and writes andOr="or" on the next; a group mixing AND and OR is left read-only,
    /// because no capture shows how Storyline groups it.
    /// </summary>
    private static StoryConditionJoin ConditionGroupJoin(IReadOnlyList<XElement> conditions)
    {
        if (conditions.Count == 0) return StoryConditionJoin.And;
        if (A(conditions[0], "andOr") != "and") throw new NotSupportedException("The first condition of a group is not stored with andOr=\"and\".");
        var rest = conditions.Skip(1).Select(condition => A(condition, "andOr")).Distinct(StringComparer.Ordinal).ToArray();
        return rest switch
        {
            [] or ["and"] => StoryConditionJoin.And,
            ["or"] => StoryConditionJoin.Or,
            _ => throw new NotSupportedException("This condition group mixes AND and OR, which stays read-only.")
        };
    }

    private static string JoinToken(StoryConditionJoin join) => join == StoryConditionJoin.Or ? "or" : "and";

    // Native AND (round 71): Storyline stores an AND group as consecutive trigCond elements in one condLst, each with
    // andOr="and" (192 corpus triggers hold two, all "and"). Round 72: an OR group (andOr="or" after the first condition)
    // and an Else branch are written in the form Storyline's own save used (round 72 capture); mixed groups stay read-only. A trigger takes another condition only when every condition it already holds is in the exact Number form,
    // and every other ordered trigger on the slide is unconditional or holds only such conditions too.
    private (TriggerOrderingTarget Target, XElement List) ResolveNumberConditionAddTarget(StorySlide slide, string triggerId,
        StoryConditionJoin join = StoryConditionJoin.And)
    {
        var target = ResolveSlideTriggerOrdering(slide, triggerId, allowConditionLists: true, allowPassengers: true);
        var ns = target.List.Name.Namespace;
        var variables = ResolveNumberConditionVariables().ToDictionary(variable => variable.Id, StringComparer.OrdinalIgnoreCase);
        var trueFalse = ResolveTrueFalseConditionVariables().ToDictionary(variable => variable.Id, StringComparer.OrdinalIgnoreCase);
        var texts = ResolveTextConditionVariables().ToDictionary(variable => variable.Id, StringComparer.OrdinalIgnoreCase);
        XElement? selected = null;
        foreach (var trigger in target.Triggers)
        {
            var list = trigger.Elements().Single(element => element.Name.LocalName == "condLst");
            var conditions = list.Elements().ToArray();
            if (conditions.Length > MaxNumberAndConditions || list.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value)))
                throw new NotSupportedException("This trigger's condition list is outside the mapped AND form.");
            foreach (var condition in conditions) _ = MapVariableCondition(condition, ns, variables, trueFalse, texts);
            var groupJoin = ConditionGroupJoin(conditions);
            if (ReferenceEquals(trigger, target.Trigger))
            {
                selected = list;
                if (conditions.Length >= 2 && groupJoin != join)
                    throw new NotSupportedException($"This trigger's conditions join with {groupJoin.ToString().ToUpperInvariant()}; a group does not mix AND and OR.");
            }
        }
        if (selected == null || selected.Elements().Count() >= MaxNumberAndConditions)
            throw new NotSupportedException($"A trigger holds at most {MaxNumberAndConditions} Number conditions.");
        return (target, selected);
    }

    // The exact Number comparison form: 13 attributes, an empty shapeState child, varG2 empty, andOr "and" or (round 72) "or".
    // Round 78: or dataType="var" with varG2 another mapped Number variable (Other); floatVal1 then keeps a stale literal.
    private static (StoryNumberConditionVariable Variable, double Literal, StoryNumberComparison Comparison, StoryNumberConditionVariable? Other) MapNumberCondition(
        XElement condition, XNamespace ns, IReadOnlyDictionary<string, StoryNumberConditionVariable> variables)
    {
        var attributes = condition.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).ToArray();
        var names = new HashSet<string>(StringComparer.Ordinal) { "g", "verG", "lightBox", "op", "strVal1", "strVal2", "floatVal1", "floatVal2", "boolVal", "varG", "varG2", "dataType", "andOr" };
        var conditionChildren = condition.Elements().ToArray();
        if (condition.Name.Namespace != ns || condition.Name.LocalName != "trigCond"
            || conditionChildren.Length > 1 || conditionChildren.Length == 1 && !IsNativeEmptyShapeState(conditionChildren[0], ns) && !IsLeftoverStateTest(condition, ns)
            || condition.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value)) || attributes.Length != names.Count
            || attributes.Any(attribute => attribute.Name.Namespace != XNamespace.None || !names.Contains(attribute.Name.LocalName))
            || A(condition, "lightBox") != "false" || !StoryNumberComparisons.TryParse(A(condition, "op"), out var comparison) || A(condition, "strVal1").Length != 0
            || A(condition, "strVal2").Length != 0 || A(condition, "floatVal2") != "0" || A(condition, "boolVal").Length != 0
            || !TryMapComparand(condition, variables, out var other) || A(condition, "andOr") is not ("and" or "or"))
            throw new NotSupportedException("This trigger condition is outside the exact Number comparison source contract.");
        var conditionId = A(condition, "g"); var versionId = A(condition, "verG");
        if (!Guid.TryParseExact(conditionId, "D", out var parsedCondition) || parsedCondition == Guid.Empty
            || !Guid.TryParseExact(versionId, "D", out var parsedVersion) || parsedVersion == Guid.Empty
            || conditionId.Equals(versionId, StringComparison.OrdinalIgnoreCase) || !variables.TryGetValue(A(condition, "varG"), out var variable)
            || !double.TryParse(A(condition, "floatVal1"), NumberStyles.Float, CultureInfo.InvariantCulture, out var literal)
            || !double.IsFinite(literal))
            throw new NotSupportedException("The condition identities, variable or literal are not mapped.");
        return (variable, literal, comparison, other);
    }

    /// <summary>
    /// Appends one Number-variable comparison with a finite literal (equal by default) to a closed direct
    /// slide-navigation trigger. A trigger that already holds Number conditions gets one more, joined with AND.
    /// </summary>
    public StoryNumberEqualsCondition AddNumberEqualsCondition(StorySlide slide, string triggerId, string variableId, double literal,
        StoryNumberComparison comparison = StoryNumberComparison.Equal, StoryConditionJoin join = StoryConditionJoin.And)
    {
        if (!double.IsFinite(literal)) throw new ArgumentOutOfRangeException(nameof(literal), "Enter a finite Number literal.");
        if (!Enum.IsDefined(comparison)) throw new ArgumentOutOfRangeException(nameof(comparison), "Choose a supported Number comparison.");
        if (!Enum.IsDefined(join)) throw new ArgumentOutOfRangeException(nameof(join), "Choose AND or OR.");
        var (target, conditionList) = ResolveNumberConditionAddTarget(slide, triggerId, join);
        var variable = ResolveNumberConditionVariables().SingleOrDefault(item => item.Id.Equals(variableId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Choose one mapped non-random user Number variable.");

        var reserved = _entrySizes.Keys.Where(IsXmlPart).SelectMany(partName =>
        {
            var document = StructuralXmlFor(GetPart(partName)).Document.Root!;
            return document.DescendantsAndSelf().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).Select(attribute => attribute.Value)
                .Concat(document.DescendantNodes().OfType<XText>().Select(text => text.Value));
        }).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string NewIdentity() { string identity; do { identity = Guid.NewGuid().ToString(); } while (!reserved.Add(identity)); return identity; }
        var id = NewIdentity(); var versionId = NewIdentity(); var value = literal.ToString("R", CultureInfo.InvariantCulture);
        var ns = conditionList.Name.Namespace;
        var node = new XElement(ns + "trigCond", new XAttribute("g", id), new XAttribute("verG", versionId),
            new XAttribute("lightBox", "false"), new XAttribute("op", StoryNumberComparisons.Token(comparison)), new XAttribute("strVal1", ""),
            new XAttribute("strVal2", ""), new XAttribute("floatVal1", value), new XAttribute("floatVal2", "0"),
            new XAttribute("boolVal", ""), new XAttribute("varG", variable.Id), new XAttribute("varG2", Guid.Empty.ToString()),
            new XAttribute("dataType", "value"), new XAttribute("andOr", conditionList.HasElements ? JoinToken(join) : "and"), NativeEmptyShapeState(ns));
        var text = LexicalXml.Apply(target.Xml.Text,
            [target.Xml.AppendChild(conditionList, node.ToString(SaveOptions.DisableFormatting))]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
        return new(id, versionId, variable.Id, variable.Name, literal, comparison);
    }

    private IReadOnlyList<NumberConditionTarget> ResolveNumberEqualsConditions(StorySlide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        if (slide.ProjectIdentity != _identity) throw new InvalidOperationException("Choose a slide in this open project.");
        var current = Slides.SingleOrDefault(item => item.PartName == slide.PartName && item.Id == slide.Id)
            ?? throw new InvalidOperationException("The slide is no longer available.");
        var part = GetPart(current.PartName); var xml = StructuralXmlFor(part); var root = xml.Document.Root!;
        if (root.Name.LocalName != "sld" || !A(root, "g").Equals(current.Id, StringComparison.OrdinalIgnoreCase)
            || root.Name.Namespace != _story.Current(_edits).Root!.Name.Namespace)
            throw new NotSupportedException("The slide source ownership is not mapped.");
        var variables = ResolveNumberConditionVariables().ToDictionary(variable => variable.Id, StringComparer.OrdinalIgnoreCase);
        var trueFalse = ResolveTrueFalseConditionVariables().ToDictionary(variable => variable.Id, StringComparer.OrdinalIgnoreCase);
        var texts = ResolveTextConditionVariables().ToDictionary(variable => variable.Id, StringComparer.OrdinalIgnoreCase);
        // Round 79: the slide's own list and each regular layer's list are resolved on their own, so one unmapped list does
        // not hide the conditions of the others. When none maps, the first refusal (the slide's, if it has one) stands.
        var result = new List<NumberConditionTarget>(); Exception? refusal = null;
        foreach (var (owner, layerId) in new[] { (root, "") }.Concat(TriggerLayers(current, root).Select(layer => (layer, A(layer, "g")))))
        {
            try { result.AddRange(ResolveOwnerConditions(part, xml, root, owner, layerId, variables, trueFalse, texts)); }
            catch (Exception error) when (error is NotSupportedException or InvalidOperationException) { refusal ??= error; }
        }
        if (result.Count == 0 && refusal != null) throw refusal;
        if (result.SelectMany(target => new[] { target.Item.ConditionId, target.Item.ConditionVersionId })
            .Distinct(StringComparer.OrdinalIgnoreCase).Count() != result.Count * 2)
            throw new NotSupportedException("Condition identities are repeated or ambiguous.");
        foreach (var target in result)
        {
            var owned = new[] { target.Item.ConditionId, target.Item.ConditionVersionId };
            foreach (var partName in _entrySizes.Keys.Where(IsXmlPart))
            {
                var source = partName == target.Part.Name ? target.Xml : StructuralXmlFor(GetPart(partName));
                if (source.Document.Root!.DescendantsAndSelf().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration
                        && (attribute.Name.LocalName is "g" or "verG")
                        && !(partName == target.Part.Name && attribute.Parent!.AncestorsAndSelf().Any(ancestor => ReferenceEquals(ancestor, target.Condition))))
                    .Any(attribute => owned.Contains(attribute.Value, StringComparer.OrdinalIgnoreCase)))
                    throw new NotSupportedException("A condition identity is shared by another source owner.");
            }
        }
        return result.AsReadOnly();
    }

    // The mapped conditions of one owner's direct trigger list: the slide root or (round 79) a regular layer.
    private List<NumberConditionTarget> ResolveOwnerConditions(PartDocument part, LexicalXml xml, XElement root, XElement owner, string layerId,
        IReadOnlyDictionary<string, StoryNumberConditionVariable> variables, IReadOnlyDictionary<string, StoryTrueFalseConditionVariable> trueFalse,
        IReadOnlyDictionary<string, StoryTextConditionVariable> texts)
    {
        var lists = owner.Elements().Where(element => element.Name.LocalName == "trigLst").ToArray();
        if (lists.Length != 1 || lists[0].Name.Namespace != root.Name.Namespace
            || lists[0].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
            throw new NotSupportedException("Condition editing requires one direct trigger list without separate metadata.");
        var triggers = SplitPassengers(root.Name.Namespace, WithoutClosedStartActions(root, lists[0].Elements().ToArray()), out var passengers);
        if (layerId.Length > 0 && triggers.Length == 0) return [];
        if (triggers.Length is < 1 or > 64 || triggers.Any(trigger => trigger.Name.Namespace != root.Name.Namespace || trigger.Name.LocalName != "trig")
            || triggers.Any(trigger => trigger.DescendantsAndSelf().Attributes().Any(attribute => !attribute.IsNamespaceDeclaration
                && attribute.Name.LocalName is "index" or "order" or "zOrder")))
            throw new NotSupportedException("The direct trigger list is outside the closed condition contract.");
        var triggerIds = triggers.Concat(passengers).Select(trigger => A(trigger, "g")).ToArray();
        if (triggerIds.Any(identity => !Guid.TryParseExact(identity, "D", out var parsed) || parsed == Guid.Empty)
            || triggerIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() != triggerIds.Length)
            throw new NotSupportedException("Trigger identities are incomplete, repeated or ambiguous.");
        var result = new List<NumberConditionTarget>();
        foreach (var trigger in triggers)
        {
            // Round 72: a conditional trigger may carry one Else branch in Storyline's native form (ValidateNavigationTrigger).
            if (A(trigger, "type") != "user") throw new NotSupportedException("Only direct user-owned trigger blocks are mapped for this condition form.");
            var elseBranch = ValidateNavigationTrigger(trigger, root.Name.Namespace, allowElse: true);
            var conditionLists = trigger.Elements().Where(element => element.Name.LocalName == "condLst").ToArray();
            var conditions = conditionLists[0].Elements().ToArray();
            if (conditions.Length == 0)
            {
                if (!string.IsNullOrWhiteSpace(conditionLists[0].Value)) throw new NotSupportedException("The empty condition list contains unmapped source text.");
                if (elseBranch != null) throw new NotSupportedException("An Else branch needs a condition on its trigger.");
                continue;
            }
            if (conditions.Length > MaxNumberAndConditions || conditionLists[0].Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value)))
                throw new NotSupportedException("This condition group is outside the mapped AND/OR form.");
            var groupJoin = ConditionGroupJoin(conditions);
            foreach (var condition in conditions)
            {
                var mapped = MapVariableCondition(condition, root.Name.Namespace, variables, trueFalse, texts);
                result.Add(new(part, xml, trigger, condition, new(A(trigger, "g"), A(trigger, "name"), A(condition, "g"), A(condition, "verG"),
                    mapped.VariableId, mapped.VariableName, mapped.Literal, mapped.Comparison, groupJoin, mapped.TrueFalseValue, mapped.TextOperator, mapped.TextValue,
                    mapped.OtherVariableId, mapped.OtherVariableName, layerId)));
            }
        }
        return result;
    }

    /// <summary>
    /// The mapped conditions of the slide's own navigation triggers, or (round 79) of one regular layer's
    /// (<paramref name="layerId"/>), or of every list on the slide when it is null. Nothing changes.
    /// </summary>
    public IReadOnlyList<StoryNumberEqualsConditionItem> GetEditableNumberEqualsConditions(StorySlide? slide, string? layerId = "")
    {
        if (slide == null) return [];
        try
        {
            return ResolveNumberEqualsConditions(slide).Select(target => target.Item)
                .Where(item => layerId == null || item.LayerId.Equals(layerId, StringComparison.OrdinalIgnoreCase)).ToArray();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return []; }
    }

    public bool CanEditNumberEqualsCondition(StorySlide? slide, string? conditionId)
    {
        if (slide == null || conditionId == null) return false;
        try { return ResolveNumberEqualsConditions(slide).Count(target => target.Item.ConditionId.Equals(conditionId, StringComparison.OrdinalIgnoreCase)) == 1; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return false; }
    }

    public IReadOnlyList<StoryNumberConditionVariable> GetNumberEqualsConditionVariableChoices(StorySlide? slide, string? conditionId)
    {
        if (slide == null || conditionId == null) return [];
        try
        {
            var selected = ResolveNumberEqualsConditions(slide).Single(target => target.Item.ConditionId.Equals(conditionId, StringComparison.OrdinalIgnoreCase));
            return selected.Item.IsNumber ? ResolveNumberConditionVariables() : [];
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return []; }
    }

    public bool CanRetargetNumberEqualsCondition(StorySlide? slide, string? conditionId, string? variableId)
    {
        if (slide == null || conditionId == null || variableId == null) return false;
        try
        {
            var target = ResolveNumberEqualsConditions(slide).Single(item => item.Item.ConditionId.Equals(conditionId, StringComparison.OrdinalIgnoreCase));
            return target.Item.IsNumber && !target.Item.VariableId.Equals(variableId, StringComparison.OrdinalIgnoreCase)
                && ResolveNumberConditionVariables().Count(variable => variable.Id.Equals(variableId, StringComparison.OrdinalIgnoreCase)) == 1;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return false; }
    }

    /// <summary>
    /// Changes only the variable reference of one exact mapped Number-equality
    /// condition to another closed non-random user Number variable.
    /// </summary>
    public void RetargetNumberEqualsCondition(StorySlide slide, string conditionId, string variableId)
    {
        var target = ResolveNumberEqualsConditions(slide).SingleOrDefault(item => item.Item.ConditionId.Equals(conditionId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Choose one current mapped Number equality condition.");
        if (!target.Item.IsNumber) throw new NotSupportedException("Change a True/False or Text condition with UpdateTrueFalseCondition or UpdateTextCondition.");
        var variable = ResolveNumberConditionVariables().SingleOrDefault(item => item.Id.Equals(variableId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Choose one mapped non-random user Number variable.");
        if (target.Item.VariableId.Equals(variable.Id, StringComparison.OrdinalIgnoreCase)) return;
        if (variable.Id.Equals(target.Item.OtherVariableId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("A variable comparison needs two different variables.");
        var text = LexicalXml.Apply(target.Xml.Text, [target.Xml.Attribute(target.Condition, "varG", variable.Id)]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }

    public void UpdateNumberEqualsConditionLiteral(StorySlide slide, string conditionId, double literal)
    {
        if (!double.IsFinite(literal)) throw new ArgumentOutOfRangeException(nameof(literal), "Enter a finite Number literal.");
        var target = ResolveNumberEqualsConditions(slide).SingleOrDefault(item => item.Item.ConditionId.Equals(conditionId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Choose one current mapped Number equality condition.");
        UpdateNumberCondition(slide, conditionId, target.Item.Operator, literal);
    }

    /// <summary>
    /// Changes only the stored operator and/or literal of one exact mapped Number condition, in one Undo step. The variable,
    /// identities and trigger stay unchanged; an unchanged pair is a no-op that keeps Redo.
    /// </summary>
    public void UpdateNumberCondition(StorySlide slide, string conditionId, StoryNumberComparison comparison, double literal)
    {
        if (!double.IsFinite(literal)) throw new ArgumentOutOfRangeException(nameof(literal), "Enter a finite Number literal.");
        if (!Enum.IsDefined(comparison)) throw new ArgumentOutOfRangeException(nameof(comparison), "Choose a supported Number comparison.");
        var target = ResolveNumberEqualsConditions(slide).SingleOrDefault(item => item.Item.ConditionId.Equals(conditionId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Choose one current mapped Number condition.");
        if (!target.Item.IsNumber) throw new NotSupportedException("Change a True/False or Text condition with UpdateTrueFalseCondition or UpdateTextCondition.");
        var value = literal.ToString("R", CultureInfo.InvariantCulture); var token = StoryNumberComparisons.Token(comparison);
        var patches = new List<TextPatch>();
        if (A(target.Condition, "op") != token) patches.Add(target.Xml.Attribute(target.Condition, "op", token));
        if (A(target.Condition, "floatVal1") != value) patches.Add(target.Xml.Attribute(target.Condition, "floatVal1", value));
        patches.AddRange(ValueComparandPatches(target)); // round 78: a variable comparison becomes a value test again
        if (patches.Count == 0) return;
        var text = LexicalXml.Apply(target.Xml.Text, patches);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }

    private void EnsureNumberConditionIdentitiesUnreferenced(NumberConditionTarget target)
    {
        var owned = new[] { target.Item.ConditionId, target.Item.ConditionVersionId };
        foreach (var partName in _entrySizes.Keys.Where(IsXmlPart))
        {
            var xml = partName == target.Part.Name ? target.Xml : StructuralXmlFor(GetPart(partName));
            if (xml.Document.Root!.DescendantsAndSelf().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration
                    && !(partName == target.Part.Name && attribute.Parent!.AncestorsAndSelf().Any(ancestor => ReferenceEquals(ancestor, target.Condition))))
                    .Any(attribute => owned.Any(identity => ContainsSourceReference(attribute.Value, identity)))
                || xml.Document.DescendantNodes().OfType<XText>().Where(text => !(partName == target.Part.Name
                        && text.Parent is { } parent && parent.AncestorsAndSelf().Any(ancestor => ReferenceEquals(ancestor, target.Condition))))
                    .Any(text => owned.Any(identity => ContainsSourceReference(text.Value, identity))))
                throw new NotSupportedException("This condition identity is referenced elsewhere in project XML. Reference rewriting is not mapped.");
        }
    }

    public bool CanDeleteNumberEqualsCondition(StorySlide? slide, string? conditionId)
    {
        if (slide == null || conditionId == null) return false;
        try
        {
            var target = ResolveNumberEqualsConditions(slide).Single(item => item.Item.ConditionId.Equals(conditionId, StringComparison.OrdinalIgnoreCase));
            EnsureNumberConditionIdentitiesUnreferenced(target);
            return target.Condition.Parent!.Elements().Count() > 1 || FindElseBranch(target.Trigger) == null;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return false; }
    }

    public void DeleteNumberEqualsCondition(StorySlide slide, string conditionId)
    {
        var target = ResolveNumberEqualsConditions(slide).SingleOrDefault(item => item.Item.ConditionId.Equals(conditionId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Choose one current mapped Number equality condition.");
        EnsureNumberConditionIdentitiesUnreferenced(target);
        var siblings = target.Condition.Parent!.Elements().ToArray();
        if (siblings.Length == 1 && FindElseBranch(target.Trigger) != null)
            throw new NotSupportedException("Delete the trigger's Else branch first: Storyline keeps an Else only on a trigger with conditions.");
        var patches = new List<TextPatch> { target.Xml.RemoveElement(target.Condition) };
        // Round 72: the condition that becomes first keeps Storyline's andOr="and".
        if (ReferenceEquals(siblings[0], target.Condition) && siblings.Length > 1 && A(siblings[1], "andOr") != "and")
            patches.Add(target.Xml.Attribute(siblings[1], "andOr", "and"));
        var text = LexicalXml.Apply(target.Xml.Text, patches);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }
}
