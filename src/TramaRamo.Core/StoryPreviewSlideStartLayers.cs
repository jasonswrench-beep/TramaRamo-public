using System.Xml.Linq;

namespace TramaRamo.Core;

/// <summary>
/// Round 91: a base slide's own "when the timeline starts" Show layer (<c>showSubSlide</c>, the layer in
/// <c>sldLayer/@showG</c>) that the preview runs when its conditions hold. In the corpus these are results and game slides
/// that pick one layer by a score: the bananas game's NumberCorrect and WhistleNeeded, a sample quiz's score, the dice
/// game's IncorrectAnswers (quiz results slides that compare built-in Results variables are not run: the preview does
/// not track them).
/// </summary>
public sealed record StoryPreviewSlideStartLayerShow(
    string SlidePartName,
    string LayerId,
    string LayerName,
    string TriggerId,
    int Order,
    IReadOnlyList<StoryPreviewNumberConditionTerm>? Conditions = null,
    IReadOnlyList<StoryPreviewStateConditionTerm>? StateConditions = null,
    bool AnyOf = false)
{
    public bool IsConditional => Conditions is { Count: > 0 } || StateConditions is { Count: > 0 };
}

public sealed partial class StoryProject
{
    /// <summary>
    /// Round 91: the start Show layer actions on base slides' own lists that the preview runs, in source order. A slide
    /// contributes only when every enabled OnStart Show layer on its list is closed (native or reduced spelling; a regular
    /// layer of the slide that <see cref="GetPreviewLayers"/> can show and that has no OnStart trigger of its own; conditions
    /// the preview maps) and every other enabled OnStart trigger before the last of them is a start Change state the preview
    /// runs. The preview runs the shows after the start Change state actions and before the start variable actions, which is
    /// then their source order for everything they read; a show that tests an object state also needs every start Change
    /// state before the first show. Nothing changes.
    /// </summary>
    public IReadOnlyList<StoryPreviewSlideStartLayerShow> GetPreviewSlideStartLayerShows()
    {
        var result = new List<StoryPreviewSlideStartLayerShow>();
        var triggers = StoredSlideTriggers();
        if (!triggers.Any(item => IsStartLayerShowTrigger(item.Trigger))) return result.AsReadOnly();
        var layers = PreviewLayerMap();
        var stateIds = GetPreviewSlideStartStateChanges().Select(change => change.Change.TriggerId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var slide in triggers.GroupBy(item => item.Slide.PartName, StringComparer.Ordinal))
        {
            var starts = slide.Where(item => item.Trigger.Elements().FirstOrDefault(element => element.Name.LocalName == "data") is { } data
                && A(data, "event") == "OnStart" && A(data, "enabled") == "true").ToArray();
            var shows = starts.Where(item => IsStartLayerShowTrigger(item.Trigger)).ToArray();
            if (shows.Length == 0) continue;
            var found = new List<StoryPreviewSlideStartLayerShow>(); var blocked = false;
            foreach (var item in shows)
            {
                if (!TryClosedStartLayerShow(item, layers, out var layer, out var conditionList)
                    || !TryMapPreviewConditions(item.Slide, conditionList, item.Namespace, out var terms, out var states, out var anyOf)) { blocked = true; break; }
                found.Add(new StoryPreviewSlideStartLayerShow(item.Slide.PartName, layer.LayerId, layer.LayerName, A(item.Trigger, "g"), item.Order, terms, states, anyOf));
            }
            if (blocked) continue;
            var others = starts.Where(item => !IsStartLayerShowTrigger(item.Trigger)).ToArray();
            if (others.Any(item => item.Order < found[^1].Order && !stateIds.Contains(A(item.Trigger, "g")))) continue;
            if (found.Any(show => show.StateConditions is { Count: > 0 })
                && others.Any(item => item.Order > found[0].Order && stateIds.Contains(A(item.Trigger, "g")))) continue;
            result.AddRange(found);
        }
        return result.AsReadOnly();
    }

    private static bool IsStartLayerShowTrigger(XElement trigger) =>
        trigger.Elements().FirstOrDefault(element => element.Name.LocalName == "data") is { } data
        && A(data, "event") == "OnStart" && A(data, "enabled") == "true" && A(data, "action") == "showSubSlide";

    // The closed start Show layer: the click Show layer's spelling (TryClosedLayerAction) on the OnStart event, with a
    // condition list the caller maps, naming a regular layer of the slide with no start trigger of its own.
    private static bool TryClosedStartLayerShow(StoredSlideTrigger item, IReadOnlyDictionary<string, StoryPreviewLayer> layers,
        out StoryPreviewLayer layer, out XElement conditionList)
    {
        layer = null!; conditionList = null!;
        var trigger = item.Trigger; var ns = item.Namespace;
        if (trigger.Name != ns + "trig" || !IsClosedNumberActionTriggerElement(trigger)
            || trigger.Descendants().Any(element => element.Name.LocalName is "trig" or "elseTrigger")) return false;
        var id = A(trigger, "g");
        if (item.TriggerIds.Count(other => other.Equals(id, StringComparison.OrdinalIgnoreCase)) != 1) return false;
        var children = trigger.Elements().ToArray();
        if (children.Length != 2 || children[0].Name != ns + "data" || children[1].Name != ns + "condLst") return false;
        conditionList = children[1];
        var data = children[0];
        if (data.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration
                && (attribute.Name.Namespace != XNamespace.None || !NavigationDataAttributes.Contains(attribute.Name.LocalName)))
            || A(data, "enabled") != "true" || A(data, "event") != "OnStart" || A(data, "action") != "showSubSlide"
            || A(data, "actSubType") is not ("next" or "spec")
            || data.Attribute("NavigationIntent") is { Value: not "Unspecified" } || data.Attribute("NavigationState") is { Value: not "None" }) return false;
        var dataChildren = data.Elements().ToArray();
        if (dataChildren.Any(element => element.Name.Namespace != ns)) return false;
        var names = dataChildren.Select(element => element.Name.LocalName).ToArray();
        if (IsNativeDataSequence(names))
        {
            foreach (var child in dataChildren.Where(element => element.Name.LocalName is not ("sldLayer" or "other")))
                if (!IsInertClickDataChild(child, ns)) return false;
            // The dice game's StartOver show keeps an old action's time="PT4S" and boolVal="False" on its operand; Show layer
            // does not use them (the layer end's leftover operand rule, round 84).
            var operand = dataChildren.Single(element => element.Name.LocalName == "other");
            if (!IsInertClickOperand(operand, ns, allowBrowserOptions: true))
            {
                var bare = new XElement(operand);
                if (bare.HasElements && (bare.Elements().Count() != 1 || !SameElement(bare.Elements().Single(), DefaultBrowserOptions(ns)))) return false;
                bare.RemoveNodes();
                if (!IsLeftoverEndOperand(bare, ns)) return false;
            }
        }
        else if (!names.SequenceEqual(["slide", "scene", "sldLayer"]) || dataChildren[0].HasElements || dataChildren[1].HasElements
            || dataChildren[0].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration)
            || dataChildren[1].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration)) return false;
        var target = dataChildren.Single(element => element.Name.LocalName == "sldLayer");
        var attributes = target.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).ToArray();
        if (target.HasElements || attributes.Length != 1 || attributes[0].Name != "showG") return false;
        if (!layers.TryGetValue(item.Slide.PartName + "\0" + attributes[0].Value.ToLowerInvariant(), out var found)
            || found.IsQuizFeedback || found.StartActions.Count != 0 || !IsQuietStartLayerShow(trigger)) return false;
        layer = found;
        return true;
    }
}

public sealed partial class StoryPreviewSession
{
    private IReadOnlyList<StoryPreviewSlideStartLayerShow> _slideStartLayerShows = [];

    /// <summary>The slide-start Show layer actions the preview runs (round 91).</summary>
    public int StoredSlideStartLayerShowCount => _slideStartLayerShows.Count;

    // Round 91: shows the slide's start layers whose conditions hold, in source order, on copies of the visible layers;
    // the layers have no start actions, so no value changes.
    private void ApplySlideStartLayerShows(string slidePartName, IReadOnlyDictionary<string, string> states, List<string> visible,
        Dictionary<string, double> shownAt, List<StoryPreviewLayerChange> changes, ref long sequence)
    {
        foreach (var show in _slideStartLayerShows.Where(show => show.SlidePartName == slidePartName).OrderBy(show => show.Order))
        {
            if (!PreviewConditionsHold(show.Conditions, show.StateConditions, show.AnyOf, _numberValues, _booleanValues, _textValues,
                    id => PreviewStateOf(slidePartName, id, states))) continue;
            if (!_previewLayers.TryGetValue(slidePartName + "\0" + show.LayerId.ToLowerInvariant(), out var layer))
                throw new InvalidOperationException("A slide-start Show layer names a layer outside the preview.");
            ShowLayer(slidePartName, layer, visible, new Dictionary<string, double>(_numberValues, StringComparer.OrdinalIgnoreCase),
                new Dictionary<string, bool>(_booleanValues, StringComparer.OrdinalIgnoreCase),
                new Dictionary<string, string>(_textValues, StringComparer.OrdinalIgnoreCase), changes, ref sequence, shownAt);
        }
    }
}
