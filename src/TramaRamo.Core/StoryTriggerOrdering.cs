using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private sealed record TriggerOrderingTarget(PartDocument Part, LexicalXml Xml, XElement List, XElement[] Triggers, XElement? Trigger);

    // Round 79: layerId names the trigger list of one regular layer (sldLayer) instead of the slide's own list; "" is the
    // slide. When it is null, a given trigger id finds its owner list (TriggerOwnerLayer), and without one the slide is meant.
    private TriggerOrderingTarget ResolveSlideTriggerOrdering(StorySlide slide, string? triggerId = null, int minimumTriggers = 1, bool allowConditionLists = false,
        string? layerId = null, bool allowPassengers = false)
    {
        ArgumentNullException.ThrowIfNull(slide);
        if (slide.ProjectIdentity != _identity)
            throw new InvalidOperationException("Choose a slide in this open project.");
        var current = Slides.SingleOrDefault(item => item.PartName == slide.PartName && item.Id == slide.Id)
            ?? throw new InvalidOperationException("The slide is no longer available.");
        var part = GetPart(current.PartName); var xml = StructuralXmlFor(part); var root = xml.Document.Root!;
        if (root.Name.LocalName != "sld" || !A(root, "g").Equals(current.Id, StringComparison.OrdinalIgnoreCase)
            || root.Name.Namespace != _story.Current(_edits).Root!.Name.Namespace)
            throw new NotSupportedException("The slide source ownership is not mapped.");
        layerId ??= triggerId == null ? "" : TriggerOwnerLayer(root, triggerId);
        var owner = layerId.Length == 0 ? root : ResolveTriggerLayer(current, root, layerId);
        var lists = owner.Elements().Where(element => element.Name.LocalName == "trigLst").ToArray();
        if (lists.Length != 1 || lists[0].Name.Namespace != root.Name.Namespace
            || lists[0].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
            throw new NotSupportedException(layerId.Length == 0 ? "Choose a slide with one direct trigger list and no separate ordering metadata."
                : "Choose a layer with one direct trigger list and no separate ordering metadata.");
        var triggers = lists[0].Elements().ToArray();
        // Round 71: the condition path passes allowConditionLists so a trigger may already hold conditions; the caller
        // checks each one against the exact Number contract. Ordering, renaming and deleting keep requiring empty lists.
        // Round 56: closed slide-start Number and True/False actions (GetSlideStartActions) may sit beside the navigation
        // triggers; they keep their place in the list and are left out of what this resolver orders, renames or deletes.
        // Round 79: a layer's own start actions (when the layer appears) are skipped the same way.
        triggers = WithoutClosedStartActions(root, triggers);
        // Round 87: the condition and Else paths (allowPassengers) also accept a list that holds triggers of other kinds
        // beside its navigation triggers (show layer, change state, adjust variable, submit: 14 corpus slides). Those keep
        // their place and stay exactly as stored. Ordering, renaming and deleting keep the strict list, because moving a jump
        // past them changes what runs.
        var passengers = Array.Empty<XElement>();
        if (allowPassengers) triggers = SplitPassengers(root.Name.Namespace, triggers, out passengers);
        if (triggers.Length < minimumTriggers || triggers.Any(trigger => trigger.Name.Namespace != root.Name.Namespace || trigger.Name.LocalName != "trig")
            || triggers.Any(trigger => trigger.DescendantsAndSelf().Attributes().Any(attribute => !attribute.IsNamespaceDeclaration
                && attribute.Name.LocalName is "index" or "order" or "zOrder")))
            throw new NotSupportedException("Direct trigger authoring requires a closed list with no explicit ordering fields.");
        var ids = new List<string>();
        foreach (var trigger in triggers)
        {
            if (!IsMappedUserTriggerElement(trigger))
                throw new NotSupportedException("Every ordered trigger needs one mapped user-owned identity.");
            ids.Add(A(trigger, "g"));
            if (trigger.Attribute("verG") != null) ids.Add(A(trigger, "verG"));
            // Round 72: the condition path (allowConditionLists) accepts one Else branch in Storyline's native form.
            if (!allowConditionLists && trigger.Descendants().Any(element => element.Name.LocalName is "trig" or "elseTrigger"))
                throw new NotSupportedException("Nested and Else trigger groups remain read-only.");
            var data = trigger.Elements().Where(element => element.Name.LocalName == "data").ToArray();
            var conditions = trigger.Elements().Where(element => element.Name.LocalName == "condLst").ToArray();
            if (data.Length != 1 || conditions.Length != 1 || data[0].Name.Namespace != root.Name.Namespace
                || conditions[0].Name.Namespace != root.Name.Namespace || !allowConditionLists && conditions[0].HasElements
                || conditions[0].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration)
                || !allowConditionLists && !string.IsNullOrWhiteSpace(conditions[0].Value))
                throw new NotSupportedException("Only direct unconditional trigger blocks can be ordered.");
            if (trigger.Elements().Any(element => !ReferenceEquals(element, data[0]) && !ReferenceEquals(element, conditions[0])))
                throw new NotSupportedException("This trigger has an unmapped direct source block.");
            if (ValidateNavigationTrigger(trigger, root.Name.Namespace, allowElse: allowConditionLists) is { } elseBranch)
            {
                ids.Add(A(elseBranch, "g")); ids.Add(A(elseBranch, "verG"));
            }
        }
        foreach (var passenger in passengers) { ids.Add(A(passenger, "g")); if (passenger.Attribute("verG") != null) ids.Add(A(passenger, "verG")); }
        if (ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() != ids.Count)
            throw new NotSupportedException("The trigger identities are ambiguous.");
        XElement? selected = null;
        if (triggerId != null)
            selected = triggers.SingleOrDefault(trigger => A(trigger, "g").Equals(triggerId, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("The trigger is no longer available.");
        return new(part, xml, lists[0], triggers, selected);
    }

    // Round 79: the list edits (order, enable, rename, delete, add) also work on a list whose triggers hold conditions and
    // Else branches, provided every condition is one the condition editors map (ResolveNumberEqualsConditions, which also
    // checks that no condition identity is shared). Storyline runs a list top to bottom, so ordering conditional jumps
    // matters (the corpus dispatch layers hold up to 47). The preview's unconditional plan keeps the strict resolver.
    private TriggerOrderingTarget ResolveTriggerListEditing(StorySlide slide, string? triggerId = null, int minimumTriggers = 1, string? layerId = null)
    {
        var target = ResolveSlideTriggerOrdering(slide, triggerId, minimumTriggers, allowConditionLists: true, layerId);
        var conditions = target.Triggers.SelectMany(trigger => trigger.Elements().Where(element => element.Name.LocalName == "condLst").SelectMany(list => list.Elements()))
            .Select(condition => A(condition, "g")).ToArray();
        if (conditions.Length == 0) return target;
        var mapped = ResolveNumberEqualsConditions(slide).Select(item => item.Item.ConditionId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (conditions.Any(id => !mapped.Contains(id)))
            throw new NotSupportedException("A trigger in this list has conditions outside the mapped forms, so the list stays read-only.");
        return target;
    }

    // Round 87: splits a direct list into its navigation triggers (Jump to slide or scene, still validated by the caller) and
    // the triggers of other kinds beside them, which are only required to carry one mapped user-owned identity and one data
    // block. Nothing in a passenger is read further or changed.
    private static XElement[] SplitPassengers(XNamespace ns, XElement[] triggers, out XElement[] passengers)
    {
        var kept = new List<XElement>(); var others = new List<XElement>();
        foreach (var trigger in triggers)
        {
            var data = trigger.Elements().Where(element => element.Name.LocalName == "data").ToArray();
            if (trigger.Name == ns + "trig" && data.Length == 1 && A(data[0], "action") is "jumpToSlide" or "jumpToScene") { kept.Add(trigger); continue; }
            if (trigger.Name != ns + "trig" || data.Length != 1 || !IsMappedUserTriggerElement(trigger))
                throw new NotSupportedException("A trigger beside the navigation triggers has no mapped user-owned identity.");
            others.Add(trigger);
        }
        passengers = others.ToArray();
        return kept.ToArray();
    }

    // Closed start actions (Number, True/False and Text copy, OnStart) keep their place in a trigger list and are left out
    // of what the navigation resolvers order, rename, delete or give conditions (round 56; round 79 for conditions too).
    private XElement[] WithoutClosedStartActions(XElement root, XElement[] triggers)
    {
        var numbers = ClosedStoredVariables(IsNumberVariableType); var booleans = ClosedStoredVariables(IsBooleanVariableType); var texts = ClosedStoredVariables(IsTextVariableType);
        if (numbers.Count + booleans.Count + texts.Count == 0) return triggers;
        var allIds = root.Descendants().Where(element => element.Name.LocalName is "trig" or "elseTrigger").Select(element => A(element, "g")).Where(id => id.Length > 0).ToArray();
        return triggers.Where(trigger => !TryClosedStoredNumberAction(trigger, root.Name.Namespace, allIds, numbers, "OnStart", out _)
            && !TryClosedStoredBooleanAction(trigger, root.Name.Namespace, allIds, booleans, "OnStart", out _)
            && !TryClosedStoredTextCopy(trigger, root.Name.Namespace, allIds, texts, "OnStart", out _)).ToArray();
    }

    // Round 79: the regular layers of a slide whose own trigger lists the trigger editors resolve: sldLayer members of the
    // slide's layer list that the slide model maps once. Quiz feedback and result layers keep their triggers read-only.
    private static IEnumerable<XElement> TriggerLayers(StorySlide slide, XElement root) =>
        root.Elements().Where(element => element.Name == root.Name.Namespace + "sldLayerLst").SelectMany(list => list.Elements())
            .Where(element => element.Name == root.Name.Namespace + "sldLayer" && Guid.TryParseExact(A(element, "g"), "D", out var id) && id != Guid.Empty
                && slide.Layers.Count(item => item.Id.Equals(A(element, "g"), StringComparison.OrdinalIgnoreCase)) == 1);

    private static XElement ResolveTriggerLayer(StorySlide slide, XElement root, string layerId)
    {
        var layers = root.Elements().Where(element => element.Name.LocalName == "sldLayerLst").SelectMany(list => list.Elements())
            .Where(element => A(element, "g").Equals(layerId, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (layers.Length != 1 || !TriggerLayers(slide, root).Any(layer => ReferenceEquals(layer, layers[0])))
            throw new NotSupportedException("Choose a regular layer of this slide; quiz feedback and result layers keep their triggers read-only.");
        return layers[0];
    }

    // The owner of a direct trigger: "" for the slide's own list, or the id of the one regular layer whose list holds it.
    private static string TriggerOwnerLayer(XElement root, string triggerId)
    {
        bool Holds(XElement owner) => owner.Elements().Where(element => element.Name.LocalName == "trigLst").SelectMany(list => list.Elements())
            .Any(trigger => A(trigger, "g").Equals(triggerId, StringComparison.OrdinalIgnoreCase));
        var owners = new[] { root }.Concat(root.Elements().Where(element => element.Name.LocalName == "sldLayerLst").SelectMany(list => list.Elements())
            .Where(element => element.Name.LocalName is "sldLayer" or "feedBackLayer")).Where(Holds).ToArray();
        if (owners.Length > 1) throw new NotSupportedException("The trigger identity is used by more than one trigger list.");
        return owners.Length == 1 && !ReferenceEquals(owners[0], root) ? A(owners[0], "g") : "";
    }

    // A trigger element is mapped when it has g, name and type="user", plus optionally Storyline's own verG,
    // edit="all" and group="none" (all three are required for Storyline 360 to open a created trigger). Round 76:
    // Storyline's save also stamps copiedG with the g of the element that owns the trigger (3,807 of 3,807 corpus
    // triggers, and every trigger in the r76rt capture); that is accepted and kept. Any other copiedG stays unmapped.
    private static bool IsMappedUserTriggerElement(XElement trigger)
    {
        if (!Guid.TryParseExact(A(trigger, "g"), "D", out var id) || id == Guid.Empty
            || trigger.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration
                && (attribute.Name.Namespace != XNamespace.None || attribute.Name.LocalName is not ("g" or "verG" or "name" or "type" or "edit" or "group" or "copiedG")))
            || !A(trigger, "type").Equals("user", StringComparison.OrdinalIgnoreCase))
            return false;
        if (trigger.Attribute("copiedG") is { } copied
            && (A(trigger.Parent?.Parent, "g") is not { Length: > 0 } owner || !copied.Value.Equals(owner, StringComparison.OrdinalIgnoreCase)))
            return false;
        if (trigger.Attribute("verG") is { } version
            && (!Guid.TryParseExact(version.Value, "D", out var parsed) || parsed == Guid.Empty || parsed == id)) return false;
        if (trigger.Attribute("edit") is { } edit && edit.Value != "all") return false;
        if (trigger.Attribute("group") is { } group && group.Value != "none") return false;
        return true;
    }

    /// <summary>The Else branch of a trigger, when its data holds one (round 72).</summary>
    private static XElement? FindElseBranch(XElement? trigger) =>
        trigger?.Elements().FirstOrDefault(element => element.Name.LocalName == "data")?.Elements().FirstOrDefault(element => element.Name.LocalName == "elseTrigger");

    /// <summary>
    /// Validates one direct user navigation trigger: one data block and one condition list, nothing else, and data in the
    /// mapped navigation form. With <paramref name="allowElse"/> (round 72) the data may also hold one Else branch in the
    /// form Storyline's own save wrote (round 72 capture): an elseTrigger just before the parent's frame, which then carries
    /// actionG; the branch has g, verG, name="", type="user", edit="all", group="none" and optionally copiedG, one OnStart
    /// navigation data block (its other child may hold boolVal="True") and an empty condition list. The parent must hold
    /// at least one condition. Returns the Else branch, or null.
    /// </summary>
    private static XElement? ValidateNavigationTrigger(XElement trigger, XNamespace ns, bool allowElse)
    {
        if (!IsMappedUserTriggerElement(trigger)) throw new NotSupportedException("Every trigger needs one mapped user-owned identity.");
        var children = trigger.Elements().ToArray();
        if (children.Length != 2 || children.Count(element => element.Name.LocalName == "data") != 1 || children.Count(element => element.Name.LocalName == "condLst") != 1
            || children.Any(element => element.Name.Namespace != ns) || trigger.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value)))
            throw new NotSupportedException("The trigger data or condition-list ownership is not mapped.");
        var data = children.Single(element => element.Name.LocalName == "data");
        var conditions = children.Single(element => element.Name.LocalName == "condLst");
        if (conditions.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
            throw new NotSupportedException("The trigger condition list carries unmapped fields.");
        var nested = trigger.Descendants().Where(element => element.Name.LocalName is "trig" or "elseTrigger").ToArray();
        if (nested.Length == 0) { ValidateOrderedNavigationData(data, ns); return null; }
        if (!allowElse || nested.Length != 1 || nested[0].Name.LocalName != "elseTrigger" || !ReferenceEquals(nested[0].Parent, data))
            throw new NotSupportedException("Nested and Else trigger groups outside the mapped Else form remain read-only.");
        if (!conditions.HasElements) throw new NotSupportedException("An Else branch needs a condition on its trigger.");
        var elseBranch = nested[0];
        // Just before the frame, after Storyline 3.130's SeekTimeline when the block has one.
        var withoutElse = data.Elements().Select(element => element.Name.LocalName).Where(name => name != "elseTrigger").ToArray();
        var names = data.Elements().Select(element => element.Name.LocalName).ToArray();
        if (!IsNativeDataSequence(withoutElse) || names.Length != withoutElse.Length + 1 || names[^2] != "elseTrigger")
            throw new NotSupportedException("The Else branch is not where Storyline stores it.");
        // The parent without its Else: the frame's actionG goes too, and the rest must be the mapped navigation form.
        var frame = data.Elements().Last();
        if (!Guid.TryParseExact(A(frame, "actionG"), "D", out var actionId) || actionId == Guid.Empty)
            throw new NotSupportedException("A trigger with an Else branch needs Storyline's frame actionG.");
        var parentCopy = new XElement(data);
        parentCopy.Elements().Single(element => element.Name.LocalName == "elseTrigger").Remove();
        parentCopy.Elements().Last().Attribute("actionG")!.Remove();
        ValidateOrderedNavigationData(parentCopy, ns);
        // The Else branch itself.
        var elseIds = new[] { A(elseBranch, "g"), A(elseBranch, "verG") };
        if (elseBranch.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration
                && (attribute.Name.Namespace != XNamespace.None || attribute.Name.LocalName is not ("g" or "verG" or "name" or "type" or "edit" or "group" or "copiedG")))
            || elseIds.Any(value => !Guid.TryParseExact(value, "D", out var parsed) || parsed == Guid.Empty) || elseIds[0].Equals(elseIds[1], StringComparison.OrdinalIgnoreCase)
            || elseBranch.Attribute("name")?.Value != "" || A(elseBranch, "type") != "user" || A(elseBranch, "edit") != "all" || A(elseBranch, "group") != "none"
            || elseBranch.Attribute("copiedG") is { } copied && (!Guid.TryParseExact(copied.Value, "D", out var copiedId) || copiedId == Guid.Empty))
            throw new NotSupportedException("The Else branch identity is not in Storyline's mapped form.");
        var elseChildren = elseBranch.Elements().ToArray();
        if (elseChildren.Length != 2 || elseChildren[0].Name != ns + "data" || elseChildren[1].Name != ns + "condLst"
            || elseChildren[1].HasAttributes || elseChildren[1].HasElements || !string.IsNullOrWhiteSpace(elseChildren[1].Value)
            || elseBranch.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value)))
            throw new NotSupportedException("The Else branch holds unmapped blocks.");
        var elseData = elseChildren[0];
        if (A(elseData, "event") != "OnStart" || A(elseData, "enabled") != "true" || A(elseData, "action") != "jumpToSlide")
            throw new NotSupportedException("Only an enabled Else jump to a slide is mapped.");
        var elseCopy = new XElement(elseData);
        if (elseCopy.Elements().FirstOrDefault(element => element.Name.LocalName == "other")?.Attribute("boolVal") is { Value: "True" } flag) flag.Value = "False";
        ValidateOrderedNavigationData(elseCopy, ns);
        if (!IsNativeDataSequence(elseData.Elements().Select(element => element.Name.LocalName)))
            throw new NotSupportedException("The Else branch data is not in Storyline's full form.");
        return elseBranch;
    }

    // Storyline writes every <data> block with these children, in this order. The non-target ones are accepted
    // only with exactly these default (inert) values, so triggers with key presses, states, media and so on stay read-only.
    private static readonly string[] NativeTriggerDataChildren =
        ["keyPress", "slide", "scene", "shape", "clickLst", "sldLayer", "video", "audio", "other", "interaction", "frame"];

    private static XElement NativeTriggerDataDefault(XNamespace ns, string localName) => localName switch
    {
        "keyPress" => new(ns + localName, new XAttribute("keys", "None"), new XAttribute("case", "false")),
        "shape" => new(ns + localName, new XAttribute("setStateName", ""), new XAttribute("stateInclude", "all"), new XAttribute("statesNot", "are"),
            new XAttribute("stateName", ""), new XElement(ns + "stateLst"), new XElement(ns + "dropLst"), new XElement(ns + "hoverLst")),
        "other" => new(ns + localName, new XAttribute("open", ""), new XAttribute("email", ""), new XAttribute("js", ""), new XAttribute("op", "ass"),
            new XAttribute("varVal1", ""), new XAttribute("useVar", "false"), new XAttribute("dblVal", "0"), new XAttribute("boolVal", "False"),
            new XAttribute("time", "PT0S"), new XAttribute("cuePoint", "0")),
        "frame" => new(ns + localName, new XAttribute("restore", "true")),
        _ => new(ns + localName)
    };

    /// <summary>
    /// Storyline's full data sequence (11 children), or Storyline 3.130's own save of it, which adds a SeekTimeline before
    /// the frame (round 76 capture, `storyline-roundtrip\r76rt`; the 2,066 corpus navigation blocks have none).
    /// </summary>
    private static bool IsNativeDataSequence(IEnumerable<string> names)
    {
        var list = names.ToArray();
        return list.SequenceEqual(NativeTriggerDataChildren)
            || list.SequenceEqual(NativeTriggerDataChildren.Take(NativeTriggerDataChildren.Length - 1).Append("SeekTimeline").Append("frame"));
    }

    /// <summary>
    /// A non-target navigation data child in one of the inert spellings Storyline writes (round 76 survey of 2,066 corpus
    /// navigation blocks, `round12-scripts\dump-navdata.ps1`, and Storyline 3.130's own saves): shape with or without the
    /// intersect lists or with setstateop="ass"; other with boolVal "" or "False", optionally with useRandom/randomMin/
    /// randomMax at their defaults and positiveCompletion="true"; the 3.130 SeekTimeline at its no-op values; frame with
    /// or without actionG. State changes, variable-change watches, delays and browser options stay unmapped.
    /// </summary>
    private static bool IsInertNavigationDataChild(XElement element, XNamespace ns)
    {
        var name = element.Name.LocalName;
        if (element.Name.Namespace != ns || element.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value))) return false;
        if (name != "frame" && SameElement(element, NativeTriggerDataDefault(ns, name))) return true;
        Dictionary<string, string> Attributes() => element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration)
            .ToDictionary(attribute => attribute.Name.Namespace == XNamespace.None ? attribute.Name.LocalName : attribute.Name.ToString(), attribute => attribute.Value, StringComparer.Ordinal);
        switch (name)
        {
            case "shape":
            {
                var lists = element.Elements().Select(child => child.Name.LocalName).ToArray();
                var attributes = Attributes();
                return (lists.SequenceEqual(["stateLst", "dropLst", "hoverLst"]) || lists.SequenceEqual(["stateLst", "dropLst", "intersectLst", "stopIntersectLst", "hoverLst"]))
                    && element.Elements().All(child => child.Name.Namespace == ns && !child.HasAttributes && !child.HasElements && string.IsNullOrWhiteSpace(child.Value))
                    && attributes.Remove("setstateop", out var op) is var hasOp && (!hasOp || op == "ass")
                    && attributes.Count == 4 && attributes.GetValueOrDefault("setStateName") == "" && attributes.GetValueOrDefault("stateInclude") == "all"
                    && attributes.GetValueOrDefault("statesNot") == "are" && attributes.GetValueOrDefault("stateName") == "";
            }
            case "other":
            {
                if (element.HasElements) return false;
                var attributes = Attributes();
                var random = new[] { "useRandom", "randomMin", "randomMax" }.Count(attributes.ContainsKey);
                if (random is not (0 or 3) || random == 3 && (attributes["useRandom"] != "false" || attributes["randomMin"] != "0" || attributes["randomMax"] != "0")
                    || attributes.TryGetValue("positiveCompletion", out var completion) && completion != "true") return false;
                foreach (var optional in new[] { "useRandom", "randomMin", "randomMax", "positiveCompletion" }) attributes.Remove(optional);
                // Round 87: Storyline keeps the variable a trigger once watched ("when variable changes") after its event is
                // changed; all 14 conditional jumps in mixed corpus lists carry it with OnClick or OnStart. It is kept as stored.
                if (attributes.Remove("varChangeG", out var watched) && (!Guid.TryParseExact(watched, "D", out var parsedWatch) || parsedWatch == Guid.Empty)) return false;
                return attributes.Count == 10 && attributes.GetValueOrDefault("open") == "" && attributes.GetValueOrDefault("email") == ""
                    && attributes.GetValueOrDefault("js") == "" && attributes.GetValueOrDefault("op") == "ass" && attributes.GetValueOrDefault("varVal1") == ""
                    && attributes.GetValueOrDefault("useVar") == "false" && attributes.GetValueOrDefault("dblVal") == "0"
                    && attributes.GetValueOrDefault("boolVal") is "" or "False" && attributes.GetValueOrDefault("time") == "PT0S" && attributes.GetValueOrDefault("cuePoint") == "0";
            }
            case "SeekTimeline":
                return !element.HasElements && SameElement(element, new XElement(ns + name, new XAttribute("target", Guid.Empty.ToString()),
                    new XAttribute("timeSeconds", "0"), new XAttribute("cuePoint", "-1"), new XAttribute("variableReference", "false"),
                    new XAttribute("useRelativeTime", "false"), new XAttribute("relativeTime", "NaN"), new XAttribute("modifyPlaybackState", "false"),
                    new XAttribute("playbackState", "Play")));
            case "frame":
            {
                if (element.HasElements) return false;
                var attributes = Attributes();
                if (attributes.Remove("actionG", out var actionG) && (!Guid.TryParseExact(actionG, "D", out var parsed) || parsed == Guid.Empty)) return false;
                return attributes.Count == 1 && attributes.GetValueOrDefault("restore") == "true";
            }
            default:
                return false;
        }
    }

    // Structural equality that ignores attribute order and insignificant whitespace.
    private static bool SameElement(XElement left, XElement right)
    {
        if (left.Name != right.Name || left.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value))) return false;
        static IEnumerable<(XName, string)> Attrs(XElement element) => element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration)
            .Select(attribute => (attribute.Name, attribute.Value)).OrderBy(pair => pair.Name.NamespaceName, StringComparer.Ordinal).ThenBy(pair => pair.Name.LocalName, StringComparer.Ordinal);
        if (!Attrs(left).SequenceEqual(Attrs(right))) return false;
        var a = left.Elements().ToArray(); var b = right.Elements().ToArray();
        return a.Length == b.Length && a.Zip(b).All(pair => SameElement(pair.First, pair.Second));
    }

    private static void ValidateOrderedNavigationData(XElement data, XNamespace ownerNamespace)
    {
        var action = A(data, "action"); var subtype = A(data, "actSubType"); var eventName = A(data, "event");
        // Round 76: Storyline's save adds NavigationIntent and NavigationState to navigation data (both or neither). No
        // slide-trigger edit changes the jump, so the pair is kept as stored; only the spellings seen are accepted.
        var intent = data.Attribute("NavigationIntent"); var state = data.Attribute("NavigationState");
        if ((intent == null) != (state == null) || intent != null && (intent.Value is not ("Unspecified" or "Next" or "Previous")
                || state!.Value is not ("None" or "Button" or "Button, Gesture")))
            throw new NotSupportedException("The trigger's navigation intent fields are not in Storyline's mapped form.");
        if (data.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration
                && (attribute.Name.Namespace != XNamespace.None || attribute.Name.LocalName is not ("action" or "actSubType" or "event" or "enabled" or "NavigationIntent" or "NavigationState")))
            || eventName.Length == 0 || !new[] { "true", "false" }.Contains(A(data, "enabled"), StringComparer.OrdinalIgnoreCase)
            || action is not ("jumpToSlide" or "jumpToScene") || subtype is not ("next" or "prev" or "spec"))
            throw new NotSupportedException("Only explicit enabled user navigation actions with mapped events are orderable.");
        var allChildren = data.Elements().ToArray();
        if (allChildren.Any(element => element.Name.Namespace != ownerNamespace) || data.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value)))
            throw new NotSupportedException("The trigger target structure is not mapped.");
        var nativeShape = allChildren.Any(element => element.Name.LocalName is not ("slide" or "scene"));
        if (nativeShape)
        {
            // Storyline's full block: every child present once, in order, and every non-target child inert.
            if (!IsNativeDataSequence(allChildren.Select(element => element.Name.LocalName))
                || allChildren.Where(element => element.Name.LocalName is not ("slide" or "scene"))
                    .Any(element => !IsInertNavigationDataChild(element, ownerNamespace)))
                throw new NotSupportedException("The trigger has key, state, media or other settings that are not mapped.");
        }
        var children = allChildren.Where(element => element.Name.LocalName is "slide" or "scene").ToArray();
        if (children.Count(element => element.Name.LocalName == "slide") > 1 || children.Count(element => element.Name.LocalName == "scene") > 1)
            throw new NotSupportedException("The trigger target structure is not mapped.");
        if (children.Any(element => element.HasElements || !string.IsNullOrWhiteSpace(element.Value)
            || element.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration
                && (attribute.Name.Namespace != XNamespace.None || attribute.Name.LocalName is not ("jumpG" or "showNav")
                    || attribute.Name.LocalName == "showNav" && attribute.Value != "false"
                    || attribute.Name.LocalName == "showNav" && attribute.Parent!.Name.LocalName != "slide"))))
            throw new NotSupportedException("The trigger target contains unmapped source fields.");
        var slide = children.SingleOrDefault(element => element.Name.LocalName == "slide");
        var scene = children.SingleOrDefault(element => element.Name.LocalName == "scene");
        var slideId = A(slide, "jumpG"); var sceneId = A(scene, "jumpG");
        var slideSet = slideId.Length > 0; var sceneSet = sceneId.Length > 0;
        if (slideSet && (!Guid.TryParseExact(slideId, "D", out var parsedSlide) || parsedSlide == Guid.Empty)
            || sceneSet && (!Guid.TryParseExact(sceneId, "D", out var parsedScene) || parsedScene == Guid.Empty))
            throw new NotSupportedException("The trigger target identity is not mapped.");
        if (subtype is "next" or "prev")
        {
            if (action != "jumpToSlide" || slideSet || sceneSet) throw new NotSupportedException("Relative navigation has conflicting stored targets.");
            return;
        }
        if ((action == "jumpToSlide" && slideSet == sceneSet) || (action == "jumpToScene" && (!sceneSet || slideSet)))
            throw new NotSupportedException("Specific navigation needs one unambiguous stored target.");
    }

    /// <summary>
    /// The navigation triggers of the slide's own list, or (round 79) of one regular layer's list (<paramref name="layerId"/>),
    /// in source order. Closed start actions are left out. Empty when the list is outside the mapped form.
    /// </summary>
    public IReadOnlyList<StoryTriggerOrderItem> GetReorderableSlideTriggers(StorySlide? slide, string layerId = "")
    {
        if (slide == null || layerId == null) return [];
        try
        {
            var target = ResolveTriggerListEditing(slide, layerId: layerId);
            return target.Triggers.Select((trigger, index) =>
            {
                var data = Child(trigger, "data")!; var action = A(data, "action"); var subtype = A(data, "actSubType");
                var label = A(trigger, "name"); if (string.IsNullOrWhiteSpace(label)) label = $"{A(data, "event")} → {action} / {subtype}";
                return new StoryTriggerOrderItem(A(trigger, "g"), label, A(data, "event"), action, index,
                    A(data, "enabled").Equals("true", StringComparison.OrdinalIgnoreCase));
            }).ToArray();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return []; }
    }

    public bool CanReorderSlideTrigger(StorySlide? slide, string? triggerId, StoryTriggerOrder direction)
    {
        if (slide == null || triggerId == null || !Enum.IsDefined(direction)) return false;
        try
        {
            var target = ResolveTriggerListEditing(slide, triggerId); var index = Array.IndexOf(target.Triggers, target.Trigger!);
            return direction == StoryTriggerOrder.Earlier ? index > 0 : index >= 0 && index < target.Triggers.Length - 1;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    /// <summary>
    /// Moves one complete direct slide- or layer-navigation trigger block, with its conditions and Else branch (round 79), by one
    /// source-list position.
    /// </summary>
    public void ReorderSlideTrigger(StorySlide slide, string triggerId, StoryTriggerOrder direction)
    {
        if (!Enum.IsDefined(direction)) throw new ArgumentOutOfRangeException(nameof(direction));
        var target = ResolveTriggerListEditing(slide, triggerId); var index = Array.IndexOf(target.Triggers, target.Trigger!);
        var destination = direction == StoryTriggerOrder.Earlier ? index - 1 : index + 1;
        if (destination < 0 || destination >= target.Triggers.Length) return;
        var ordered = target.Triggers.ToList(); ordered.RemoveAt(index); ordered.Insert(destination, target.Trigger!);
        var text = LexicalXml.Apply(target.Xml.Text, CourseOrderPatches(target.Xml, target.Triggers, ordered.ToArray()));
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }

    public bool CanSetSlideTriggerEnabled(StorySlide? slide, string? triggerId, bool enabled)
    {
        if (slide == null || triggerId == null) return false;
        try
        {
            var target = ResolveTriggerListEditing(slide, triggerId); var data = Child(target.Trigger!, "data")!;
            return A(data, "enabled").Equals("true", StringComparison.OrdinalIgnoreCase) != enabled;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    /// <summary>Changes only the explicit Boolean enabled field on one closed direct navigation trigger (with mapped conditions since round 79).</summary>
    public void SetSlideTriggerEnabled(StorySlide slide, string triggerId, bool enabled)
    {
        var target = ResolveTriggerListEditing(slide, triggerId); var data = Child(target.Trigger!, "data")!;
        var value = enabled ? "true" : "false";
        if (A(data, "enabled").Equals(value, StringComparison.OrdinalIgnoreCase)) return;
        var text = LexicalXml.Apply(target.Xml.Text, [target.Xml.Attribute(data, "enabled", value)]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }

    private void EnsureSlideTriggerNameUnreferenced(TriggerOrderingTarget target)
    {
        var name = A(target.Trigger, "name");
        if (target.Trigger?.Attribute("name") == null || string.IsNullOrWhiteSpace(name)
            || target.Triggers.Count(trigger => A(trigger, "name").Equals(name, StringComparison.OrdinalIgnoreCase)) != 1)
            throw new NotSupportedException("Choose a trigger with one distinct stored display name.");
        foreach (var partName in _entrySizes.Keys.Where(IsXmlPart))
        {
            var xml = partName == target.Part.Name ? target.Xml : StructuralXmlFor(GetPart(partName));
            if (xml.Document.Root!.DescendantsAndSelf().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration
                    && !(partName == target.Part.Name && attribute.Parent!.AncestorsAndSelf().Any(ancestor => ReferenceEquals(ancestor, target.Trigger))))
                    .Any(attribute => ContainsSourceReference(attribute.Value, name))
                || xml.Document.DescendantNodes().OfType<XText>().Where(text => !(partName == target.Part.Name
                        && text.Parent is { } parent && parent.AncestorsAndSelf().Any(ancestor => ReferenceEquals(ancestor, target.Trigger))))
                    .Any(text => ContainsSourceReference(text.Value, name)))
                throw new NotSupportedException("This trigger display name occurs elsewhere in project XML. Referenced-name rewriting is not mapped.");
        }
    }

    public bool CanRenameSlideTrigger(StorySlide? slide, string? triggerId)
    {
        if (slide == null || triggerId == null) return false;
        try { var target = ResolveTriggerListEditing(slide, triggerId); EnsureSlideTriggerNameUnreferenced(target); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    /// <summary>Patches only one existing distinct, unreferenced trigger display-name attribute.</summary>
    public void RenameSlideTrigger(StorySlide slide, string triggerId, string name)
    {
        ArgumentNullException.ThrowIfNull(name); name = name.Trim();
        if (name.Length is < 1 or > 255 || name.Any(char.IsControl)) throw new ArgumentException("Enter 1 to 255 characters without control characters.");
        System.Xml.XmlConvert.VerifyXmlChars(name);
        var target = ResolveTriggerListEditing(slide, triggerId); EnsureSlideTriggerNameUnreferenced(target);
        if (target.Triggers.Any(trigger => !ReferenceEquals(trigger, target.Trigger) && A(trigger, "name").Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Choose a distinct trigger display name in this slide list.");
        if (A(target.Trigger, "name") == name) return;
        var text = LexicalXml.Apply(target.Xml.Text, [target.Xml.Attribute(target.Trigger!, "name", name)]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }

    private void EnsureSlideTriggerIdentityUnreferenced(TriggerOrderingTarget target)
    {
        var identity = A(target.Trigger, "g");
        foreach (var name in _entrySizes.Keys.Where(IsXmlPart))
        {
            var xml = name == target.Part.Name ? target.Xml : StructuralXmlFor(GetPart(name));
            if (xml.Document.Root!.DescendantsAndSelf().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration
                    && !(name == target.Part.Name && attribute.Parent!.AncestorsAndSelf().Any(ancestor => ReferenceEquals(ancestor, target.Trigger))))
                    .Any(attribute => ContainsSourceReference(attribute.Value, identity))
                || xml.Document.DescendantNodes().OfType<XText>().Where(text => !(name == target.Part.Name
                        && text.Parent is { } parent && parent.AncestorsAndSelf().Any(ancestor => ReferenceEquals(ancestor, target.Trigger))))
                    .Any(text => ContainsSourceReference(text.Value, identity)))
                throw new NotSupportedException("This trigger identity is referenced elsewhere in project XML. Referenced trigger deletion is not mapped.");
        }
    }

    public bool CanDeleteSlideTrigger(StorySlide? slide, string? triggerId)
    {
        if (slide == null || triggerId == null) return false;
        try { var target = ResolveTriggerListEditing(slide, triggerId); EnsureSlideTriggerIdentityUnreferenced(target); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    /// <summary>Deletes one complete unreferenced trigger block from a closed direct base-slide list.</summary>
    public void DeleteSlideTrigger(StorySlide slide, string triggerId)
    {
        var target = ResolveTriggerListEditing(slide, triggerId); EnsureSlideTriggerIdentityUnreferenced(target);
        var text = LexicalXml.Apply(target.Xml.Text, [target.Xml.RemoveElement(target.Trigger!)]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }

    public bool CanCreateRelativeSlideTrigger(StorySlide? slide, string layerId = "")
    {
        if (slide == null || layerId == null) return false;
        try { return ResolveTriggerListEditing(slide, minimumTriggers: 0, layerId: layerId).Triggers.Length < 64; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    /// <summary>
    /// Adds one enabled unconditional relative navigation action at the end of a closed base-slide list, or (round 79) of a
    /// regular layer's list, where it runs when the layer's own timeline ends (Storyline's layer OnEnd).
    /// </summary>
    public StoryTriggerOrderItem CreateRelativeSlideTrigger(StorySlide slide, StoryRelativeTriggerTarget target, string layerId = "")
    {
        if (!Enum.IsDefined(target)) throw new ArgumentOutOfRangeException(nameof(target));
        ArgumentNullException.ThrowIfNull(layerId);
        var direction = target == StoryRelativeTriggerTarget.Next ? "Next" : "Previous";
        var subtype = target == StoryRelativeTriggerTarget.Next ? "next" : "prev";
        return CreateSlideTrigger(slide, subtype, "", direction + " slide when " + (layerId.Length == 0 ? "timeline" : "layer timeline") + " ends", layerId);
    }

    public IReadOnlyList<StorySlide> GetSpecificSlideTriggerTargets(StorySlide? slide, string layerId = "")
    {
        if (slide == null || layerId == null) return [];
        try
        {
            if (ResolveTriggerListEditing(slide, minimumTriggers: 0, layerId: layerId).Triggers.Length >= 64) return [];
            var graph = ReadCourseGraph();
            return Slides.Where(candidate =>
            {
                try { _ = OwnedCourseSlide(graph, candidate); return Guid.TryParseExact(candidate.Id, "D", out var id) && id != Guid.Empty; }
                catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException) { return false; }
            }).ToArray();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException or IOException or System.Xml.XmlException) { return []; }
    }

    public bool CanCreateSpecificSlideTrigger(StorySlide? slide, StorySlide? destination, string layerId = "") =>
        slide != null && destination != null && GetSpecificSlideTriggerTargets(slide, layerId).Any(candidate =>
            candidate.PartName == destination.PartName && candidate.Id.Equals(destination.Id, StringComparison.OrdinalIgnoreCase)
            && destination.ProjectIdentity == _identity);

    /// <summary>
    /// Adds one enabled unconditional timeline-end jump to a specific same-project regular slide, on the slide's own list or
    /// (round 79) on a regular layer's list, where it runs when the layer's timeline ends.
    /// </summary>
    public StoryTriggerOrderItem CreateSpecificSlideTrigger(StorySlide slide, StorySlide destination, string layerId = "")
    {
        ArgumentNullException.ThrowIfNull(destination); ArgumentNullException.ThrowIfNull(layerId);
        var current = GetSpecificSlideTriggerTargets(slide, layerId).SingleOrDefault(candidate => candidate.PartName == destination.PartName
            && candidate.Id.Equals(destination.Id, StringComparison.OrdinalIgnoreCase) && destination.ProjectIdentity == _identity)
            ?? throw new InvalidOperationException("Choose a regular destination slide in this open project.");
        var display = string.IsNullOrWhiteSpace(current.Name) ? "Untitled slide" : string.Join(" ", current.Name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (display.Length > 180) display = display[..180].TrimEnd();
        return CreateSlideTrigger(slide, "spec", current.Id, "Jump to " + display + " when " + (layerId.Length == 0 ? "timeline" : "layer timeline") + " ends", layerId);
    }

    private StoryTriggerOrderItem CreateSlideTrigger(StorySlide slide, string subtype, string destinationId, string baseName, string layerId = "")
    {
        var source = ResolveTriggerListEditing(slide, minimumTriggers: 0, layerId: layerId);
        if (source.Triggers.Length >= 64) throw new NotSupportedException("This closed trigger factory is limited to 64 direct slide actions.");
        if (subtype == "spec" && (!Guid.TryParseExact(destinationId, "D", out var destination) || destination == Guid.Empty))
            throw new InvalidOperationException("Choose a mapped destination slide identity.");

        var reserved = _entrySizes.Keys.Where(IsXmlPart).SelectMany(name =>
        {
            var root = StructuralXmlFor(GetPart(name)).Document.Root!;
            return root.DescendantsAndSelf().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).Select(attribute => attribute.Value)
                .Concat(root.DescendantNodes().OfType<XText>().Select(text => text.Value));
        }).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string id; do { id = Guid.NewGuid().ToString(); } while (!reserved.Add(id));
        string versionId; do { versionId = Guid.NewGuid().ToString(); } while (!reserved.Add(versionId));

        var name = baseName; var suffix = 2;
        var names = source.Triggers.Select(trigger => A(trigger, "name")).Where(value => value.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        while (!names.Add(name))
        {
            var ending = " " + suffix++; name = baseName[..Math.Min(baseName.Length, 255 - ending.Length)].TrimEnd() + ending;
        }

        var ns = source.List.Name.Namespace;
        XElement E(string localName, params object[] content) => new(ns + localName, content);
        // Storyline 360's own trigger shape. It rejects the course if verG, edit/group or any of the data children is missing.
        var slideTarget = destinationId.Length == 0
            ? E("slide", new XAttribute("showNav", "false"))
            : E("slide", new XAttribute("jumpG", destinationId), new XAttribute("showNav", "false"));
        var dataChildren = NativeTriggerDataChildren.Select(child => child switch
        {
            "slide" => slideTarget,
            "scene" => E("scene"),
            _ => NativeTriggerDataDefault(ns, child)
        }).ToArray();
        var node = E("trig", new XAttribute("g", id), new XAttribute("verG", versionId), new XAttribute("name", name), new XAttribute("type", "user"),
            new XAttribute("edit", "all"), new XAttribute("group", "none"),
            E("data", new XAttribute("enabled", "true"), new XAttribute("event", "OnEnd"), new XAttribute("action", "jumpToSlide"),
                new XAttribute("actSubType", subtype), dataChildren), E("condLst"));
        var text = LexicalXml.Apply(source.Xml.Text, [source.Xml.AppendChild(source.List, node.ToString(SaveOptions.DisableFormatting))]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [source.Part.Name] = source.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
        return GetReorderableSlideTriggers(Slides.Single(item => item.PartName == source.Part.Name), layerId).Single(item => item.Id == id);
    }
}
