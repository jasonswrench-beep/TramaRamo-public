using System.Xml.Linq;
using System.Globalization;

namespace TramaRamo.Core;

/// <summary>A stored navigation trigger, rather than an unconditional playback edge.</summary>
/// <remarks>Next targets are scene-order candidates, flagged as inferred. Previous depends on
/// runtime history and has no fixed target. Conditions are reported, never evaluated.</remarks>
public sealed record StoryNavigationLink(
    string SourceSlideId,
    string? TargetSlideId,
    string Kind,
    string Event,
    bool HasConditions,
    bool IsEnabled,
    string Summary,
    string TargetReference,
    string LayerId,
    string ObjectId,
    bool IsTargetInferred,
    string TriggerId,
    bool IsInternal)
{
    public bool IsElseBranch { get; init; }
    public string ParentTriggerId { get; init; } = "";
    public string ConditionSummary { get; init; } = "";
    public string SourceObjectName { get; init; } = "";
    public string SourceLayerName { get; init; } = "";
}

public sealed partial class StoryProject
{
    private IReadOnlyList<StorySlide>? _navigationModelSource;
    private IReadOnlyList<StoryNavigationLink> _navigationLinks = [];

    /// <summary>Navigation actions explicitly present in slide, layer, and object triggers.
    /// No link is created merely because two slides are adjacent.</summary>
    public IReadOnlyList<StoryNavigationLink> NavigationLinks
    {
        get
        {
            if (ReferenceEquals(_navigationModelSource, Slides)) return _navigationLinks;
            _navigationLinks = ReadNavigationLinks();
            _navigationModelSource = Slides;
            return _navigationLinks;
        }
    }

    public string StartingSceneId => A(_story.Current(_edits).Root, "pG");

    private IReadOnlyList<StoryNavigationLink> ReadNavigationLinks()
    {
        var links = new List<StoryNavigationLink>();
        var byId = Slides.GroupBy(s => s.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var variables = (Child(_story.Current(_edits).Root, "varLst")?.Elements() ?? [])
            .Where(e => e.Name.LocalName == "var" && A(e, "g").Length > 0)
            .GroupBy(e => A(e, "g"), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (Name: A(g.First(), "name"), Type: A(g.First(), "dataType")), StringComparer.OrdinalIgnoreCase);
        var nextCandidates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var scene in Scenes)
            for (var i = 0; i + 1 < scene.Slides.Count; i++)
                nextCandidates.TryAdd(scene.Slides[i].Id, scene.Slides[i + 1].Id);

        foreach (var source in Slides)
        {
            var root = GetPart(source.PartName).Current(_edits).Root;
            if (root == null) continue;
            foreach (var trigger in root.Descendants().Where(e => e.Name.LocalName is "trig" or "elseTrigger"))
            {
                var data = Child(trigger, "data");
                var action = A(data, "action");
                if (action is not ("jumpToSlide" or "jumpToScene")) continue;
                var subtype = A(data, "actSubType");
                var slideReference = A(Child(data, "slide"), "jumpG");
                var sceneReference = A(Child(data, "scene"), "jumpG");
                // Some authored scene jumps use the jumpToSlide/spec action with an
                // empty slide reference. Preserve its explicit scene GUID, without
                // guessing which slide the native player will use for scene entry.
                var isSceneJump = action == "jumpToScene" || subtype == "spec" && slideReference.Length == 0 && sceneReference.Length > 0;
                var reference = isSceneJump ? sceneReference : slideReference;
                string kind;
                string? targetId = null;
                var inferred = false;
                string destination;
                if (isSceneJump)
                {
                    kind = "Scene";
                    var scene = Scenes.FirstOrDefault(s => string.Equals(s.Id, reference, StringComparison.OrdinalIgnoreCase));
                    destination = scene == null ? "unresolved scene " + reference : "scene " + scene.Name;
                    // Scene entry behavior is kept unresolved until primary/start-slide semantics
                    // have been independently established. Do not silently pick its first slide.
                }
                else if (subtype == "next")
                {
                    kind = "Next";
                    inferred = true;
                    if (nextCandidates.TryGetValue(source.Id, out var candidate)) targetId = candidate;
                    destination = targetId == null ? "next slide (runtime target unresolved)" : "next slide (scene-order candidate: " + byId[targetId].Name + ")";
                }
                else if (subtype == "prev")
                {
                    kind = "Previous";
                    destination = "previous slide (runtime history)";
                }
                else if (subtype == "spec")
                {
                    kind = "Slide";
                    if (byId.TryGetValue(reference, out var target)) targetId = target.Id;
                    destination = targetId == null ? "unresolved slide " + reference : byId[targetId].Name;
                }
                else
                {
                    kind = "Unknown";
                    destination = "unresolved slide action " + subtype;
                }
                var layer = trigger.Ancestors().FirstOrDefault(e => e.Name.LocalName is "sldLayer" or "feedBackLayer");
                var shape = trigger.Ancestors().FirstOrDefault(e => e.Parent?.Name.LocalName == "shapeLst");
                var isElse = trigger.Name.LocalName == "elseTrigger";
                var parentTrigger = isElse ? trigger.Ancestors().FirstOrDefault(e => e.Name.LocalName is "trig" or "elseTrigger") : null;
                var parentId = A(parentTrigger, "g");
                var conditional = isElse || Child(trigger, "condLst")?.Elements().Any() == true;
                var conditionSummary = DescribeNavigationCondition(trigger, variables);
                if (isElse)
                {
                    var parentCondition = DescribeNavigationCondition(parentTrigger, variables);
                    conditionSummary = parentCondition.Length > 0 ? "Otherwise (parent condition: " + parentCondition + ")" : "Otherwise (parent condition not available)";
                    if (Child(trigger, "condLst")?.Elements().Any() == true) conditionSummary += "; additional condition present (not evaluated)";
                }
                var enabled = !string.Equals(A(data, "enabled", "true"), "false", StringComparison.OrdinalIgnoreCase);
                var ev = A(data, "event");
                var summary = "Jump to " + destination + " | " + ev + (conditional ? " | conditional" : "") + (enabled ? "" : " | disabled");
                if (action == "jumpToSlide" && subtype == "spec" && slideReference.Length > 0 && sceneReference.Length > 0)
                    summary += " | also stores scene reference " + sceneReference + "; runtime precedence unverified";
                if (isElse)
                {
                    var parentEvent = A(Child(parentTrigger, "data"), "event");
                    summary = "Else of trigger " + parentId + (parentEvent.Length > 0 ? " (parent event: " + parentEvent + ")" : "") + " | " + summary;
                }
                links.Add(new(source.Id, targetId, kind, ev, conditional, enabled, summary,
                    reference, A(layer, "g"), A(shape, "g"), inferred, A(trigger, "g"), A(trigger, "type").StartsWith("internal", StringComparison.OrdinalIgnoreCase))
                    { IsElseBranch = isElse, ParentTriggerId = parentId, ConditionSummary = conditionSummary,
                        SourceObjectName = A(shape, "name"), SourceLayerName = A(layer, "name") });
            }
        }
        return links.AsReadOnly();
    }

    private static string DescribeNavigationCondition(XElement? trigger, IReadOnlyDictionary<string, (string Name, string Type)> variables)
    {
        const string unknown = "Condition present (not evaluated)";
        var conditions = Child(trigger, "condLst")?.Elements().ToArray() ?? [];
        if (conditions.Length == 0) return "";
        // Round 71: an AND group (every condition andOr="and", at most 8) is rendered as its parts joined by " AND " when
        // each part is describable. Round 72: an OR group (the first condition "and", every later one "or", as Storyline
        // saves it) is joined by " OR ". Mixed groups and other kinds remain explicit unknowns.
        if (conditions.Length == 1) return DescribeSingleCondition(conditions[0], variables) ?? unknown;
        if (conditions.Length > StoryProject.MaxNumberAndConditions || A(conditions[0], "andOr") != "and") return unknown;
        var joins = conditions.Skip(1).Select(condition => A(condition, "andOr")).Distinct(StringComparer.Ordinal).ToArray();
        var joiner = joins switch { ["and"] => " AND ", ["or"] => " OR ", _ => null };
        if (joiner == null) return unknown;
        var parts = conditions.Select(condition => DescribeSingleCondition(condition, variables)).ToArray();
        return parts.Any(part => part == null) ? unknown : string.Join(joiner, parts);
    }

    // Only a variable-with-value test is rendered: equality for any type, the Number comparisons (noteq, lt, lte, gt,
    // gte) for Number variables, and (round 77) the Text comparisons (noteq, eqIgnore, noteqIgnore) for Text variables.
    // Round 78: a comparison with another variable of the same type (dataType="var", varG2) renders that variable's name
    // in place of the value. Returns null for anything else.
    private static string? DescribeSingleCondition(XElement condition, IReadOnlyDictionary<string, (string Name, string Type)> variables)
    {
        const string? unknown = null;
        static string Kind(string type) => type switch { "num" or "number" => "number", "bool" or "boolean" => "bool", "text" or "string" => "text", _ => "" };
        if (condition.Name.LocalName != "trigCond" || A(condition, "dataType") is not ("value" or "var")) return unknown;
        var numberOperator = StoryNumberComparisons.TryParse(A(condition, "op"), out var comparison);
        var textOperator = StoryTextComparisons.TryParse(A(condition, "op"), out var textComparison);
        if (!numberOperator && !textOperator) return unknown;
        if (!variables.TryGetValue(A(condition, "varG"), out var variable) || string.IsNullOrWhiteSpace(variable.Name)) return unknown;
        var secondVariable = A(condition, "varG2");
        string? otherName = null;
        if (A(condition, "dataType") == "var")
        {
            if (!variables.TryGetValue(secondVariable, out var other) || string.IsNullOrWhiteSpace(other.Name) || Kind(other.Type).Length == 0
                || Kind(other.Type) != Kind(variable.Type) || secondVariable.Equals(A(condition, "varG"), StringComparison.OrdinalIgnoreCase)) return unknown;
            otherName = other.Name;
        }
        else if (secondVariable.Length > 0 && secondVariable != Guid.Empty.ToString()) return unknown;
        if (A(condition, "lightBox").Equals("true", StringComparison.OrdinalIgnoreCase)) return unknown;
        // Round 77: Storyline 3.130 gives every Text condition an empty localizedValue1 after its shapeState.
        var isText = variable.Type is "text" or "string";
        if (condition.Elements().Any(e => isText && e.Name.LocalName == "localizedValue1" && !e.HasAttributes && !e.Nodes().Any() ? false
                : e.Name.LocalName != "shapeState" || A(e, "shapeG") is string id && id.Length > 0 && id != Guid.Empty.ToString())) return unknown;
        string value;
        switch (variable.Type)
        {
            case "num":
            case "number":
                if (!numberOperator) return unknown;
                if (otherName != null) return variable.Name + " " + StoryNumberComparisons.Symbol(comparison) + " " + otherName;
                if (!double.TryParse(A(condition, "floatVal1"), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number)) return unknown;
                return variable.Name + " " + StoryNumberComparisons.Symbol(comparison) + " " + number.ToString("G", CultureInfo.InvariantCulture);
            case "bool":
            case "boolean":
                if (!numberOperator) return unknown;
                if (otherName != null) { value = otherName; break; }
                if (!bool.TryParse(A(condition, "boolVal"), out var boolean)) return unknown;
                value = boolean ? "true" : "false";
                break;
            case "text":
            case "string":
                if (condition.Attribute("strVal1") == null || !textOperator) return unknown;
                return variable.Name + " " + (StoryTextComparisons.IsNegated(textComparison) ? "!=" : "==") + " "
                    + (otherName ?? StoryTextComparisons.Quote(A(condition, "strVal1"))) + (StoryTextComparisons.IgnoresCase(textComparison) ? " (ignore case)" : "");
            default: return unknown;
        }
        if (comparison != StoryNumberComparison.Equal) return unknown; // only Number comparisons are mapped beyond equality
        return variable.Name + " == " + value;
    }
}
