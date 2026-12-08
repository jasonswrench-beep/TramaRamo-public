using System.Globalization;
using System.Xml.Linq;

namespace TramaRamo.Core;

// Round 53: "Adjust variable when the timeline starts" slide triggers (event OnStart), which the preview already runs
// (GetPreviewSlideStartNumberCandidates / GetPreviewSlideStartBooleanCandidates).
public sealed partial class StoryProject
{
    // A base slide's single, attribute-free direct trigger list (the list StoredSlideTriggers reads).
    // Round 59: with a layer id, the single trigger list of that regular layer (sldLayerLst/sldLayer) instead.
    private (PartDocument Part, LexicalXml Xml, XElement List) ResolveSlideStartTarget(StorySlide slide, string layerId = "")
    {
        ArgumentNullException.ThrowIfNull(slide);
        if (slide.ProjectIdentity != _identity) throw new InvalidOperationException("Choose a slide in this open project.");
        var current = Slides.SingleOrDefault(item => item.PartName == slide.PartName && item.Id == slide.Id)
            ?? throw new InvalidOperationException("The slide is no longer available.");
        var part = GetPart(current.PartName); var xml = StructuralXmlFor(part); var root = xml.Document.Root!;
        if (root.Name.LocalName != "sld" || !A(root, "g").Equals(current.Id, StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("The slide source ownership is not mapped.");
        var owner = root;
        if (layerId.Length != 0)
        {
            var layerLists = root.Elements().Where(element => element.Name.LocalName == "sldLayerLst").ToArray();
            var layers = layerLists.Length == 1 ? layerLists[0].Elements().Where(element => element.Name == root.Name.Namespace + "sldLayer"
                && A(element, "g").Equals(layerId, StringComparison.OrdinalIgnoreCase)).ToArray() : [];
            if (layers.Length != 1) throw new NotSupportedException("Choose one regular layer of the slide.");
            owner = layers[0];
        }
        var lists = owner.Elements().Where(element => element.Name.LocalName == "trigLst").ToArray();
        if (lists.Length != 1 || lists[0].Name.Namespace != root.Name.Namespace || lists[0].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration)
            || lists[0].Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value)))
            throw new NotSupportedException("The slide does not have one direct trigger list.");
        return (part, xml, lists[0]);
    }

    /// <summary>Whether a slide-start Number or True/False action can be added to this slide.</summary>
    public bool CanCreateSlideStartAction(StorySlide? slide, string layerId = "")
    {
        if (slide == null) return false;
        try { _ = ResolveSlideStartTarget(slide, layerId); return ClosedStoredVariables(IsNumberVariableType).Count + ClosedStoredVariables(IsBooleanVariableType).Count > 0 || ClosedStoredVariables(IsTextVariableType).Count > 1; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    /// <summary>
    /// Adds one "Adjust variable when the timeline starts" slide trigger: Add, Subtract or Set a user Number variable to a
    /// finite literal, in the corpus's native OnStart form (no copiedG), appended after the slide's direct triggers, as one
    /// undoable change. Returns its id.
    /// </summary>
    public string CreateSlideStartNumberAction(StorySlide slide, string variableName, StoryNumberOperation operation, double literal, string layerId = "")
    {
        ArgumentNullException.ThrowIfNull(slide); ArgumentNullException.ThrowIfNull(variableName);
        if (!Enum.IsDefined(operation)) throw new ArgumentOutOfRangeException(nameof(operation));
        if (!double.IsFinite(literal)) throw new ArgumentOutOfRangeException(nameof(literal), "Choose a finite number.");
        var variable = ClosedStoredVariables(IsNumberVariableType).Where(pair => pair.Value.Equals(variableName, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (variable.Length != 1) throw new InvalidOperationException("Choose one user Number variable.");
        return AppendNativeTrigger(ResolveSlideStartTarget(slide, layerId), "OnStart", null, "adjustVar", "next", null,
            VariableOperand(variable[0].Key, StoryNumberOperations.Token(operation), literal.ToString("R", CultureInfo.InvariantCulture), "False"));
    }

    /// <summary>Adds one "Set a True/False variable when the timeline starts" slide trigger, as one undoable change.</summary>
    public string CreateSlideStartBooleanAction(StorySlide slide, string variableName, bool value, string layerId = "")
    {
        ArgumentNullException.ThrowIfNull(slide); ArgumentNullException.ThrowIfNull(variableName);
        var variable = ClosedStoredVariables(IsBooleanVariableType).Where(pair => pair.Value.Equals(variableName, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (variable.Length != 1) throw new InvalidOperationException("Choose one user True/False variable.");
        return AppendNativeTrigger(ResolveSlideStartTarget(slide, layerId), "OnStart", null, "adjustVar", "next", null,
            VariableOperand(variable[0].Key, "ass", "0", value ? "True" : "False"));
    }

    /// <summary>Adds one "Set a Text variable to another one's value when the timeline starts" slide trigger (round 58), in the native copy form.</summary>
    public string CreateSlideStartTextCopyAction(StorySlide slide, string variableName, string sourceVariableName, string layerId = "")
    {
        ArgumentNullException.ThrowIfNull(slide); ArgumentNullException.ThrowIfNull(variableName); ArgumentNullException.ThrowIfNull(sourceVariableName);
        var (target, source) = ResolveTextCopyPair(variableName, sourceVariableName);
        return AppendNativeTrigger(ResolveSlideStartTarget(slide, layerId), "OnStart", null, "adjustVar", "next", null, VariableOperand(target, "ass", "0", "False", source));
    }

    /// <summary>Changes one listed Text copy start action in place (round 58): only the operand's varG and var1G.</summary>
    public void UpdateSlideStartTextCopyAction(StorySlide slide, string triggerId, string variableName, string sourceVariableName, string layerId = "")
    {
        ArgumentNullException.ThrowIfNull(slide); ArgumentNullException.ThrowIfNull(triggerId); ArgumentNullException.ThrowIfNull(variableName); ArgumentNullException.ThrowIfNull(sourceVariableName);
        if (GetSlideStartActions(slide, layerId).All(item => !item.TriggerId.Equals(triggerId, StringComparison.OrdinalIgnoreCase) || item.SourceVariableName == null))
            throw new InvalidOperationException("Choose one Text copy start action of the selected slide.");
        var (target, source) = ResolveTextCopyPair(variableName, sourceVariableName);
        PatchTriggerOperand(ResolveSlideStartTarget(slide, layerId), triggerId, [("varG", target), ("var1G", source)]);
    }

    private (string Target, string Source) ResolveTextCopyPair(string variableName, string sourceVariableName)
    {
        var texts = ClosedStoredVariables(IsTextVariableType);
        var variable = texts.Where(pair => pair.Value.Equals(variableName, StringComparison.OrdinalIgnoreCase)).ToArray();
        var source = texts.Where(pair => pair.Value.Equals(sourceVariableName, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (variable.Length != 1 || source.Length != 1) throw new InvalidOperationException("Choose two user Text variables.");
        if (variable[0].Key.Equals(source[0].Key, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Choose a different Text variable to copy from.");
        return (variable[0].Key, source[0].Key);
    }

    /// <summary>The closed Number, True/False and Text copy slide-start actions of this slide, in source order. Nothing changes.</summary>
    public IReadOnlyList<StoryObjectNumberActionItem> GetSlideStartActions(StorySlide? slide, string layerId = "")
    {
        if (slide == null) return [];
        try
        {
            var (_, xml, list) = ResolveSlideStartTarget(slide, layerId);
            var numbers = ClosedStoredVariables(IsNumberVariableType); var booleans = ClosedStoredVariables(IsBooleanVariableType); var texts = ClosedStoredVariables(IsTextVariableType);
            var triggerIds = layerId.Length != 0 ? list.Elements().Select(element => A(element, "g")).Where(id => id.Length > 0).ToArray()
                : xml.Document.Root!.Descendants().Where(element => element.Name.LocalName is "trig" or "elseTrigger")
                .Select(element => A(element, "g")).Where(id => id.Length > 0).ToArray();
            var result = new List<StoryObjectNumberActionItem>(); var order = 0;
            foreach (var trigger in list.Elements())
            {
                if (TryClosedStoredNumberAction(trigger, list.Name.Namespace, triggerIds, numbers, "OnStart", out var action))
                    result.Add(new StoryObjectNumberActionItem(action.TriggerId, action.VariableName, action.Operation, action.Literal, order));
                else if (TryClosedStoredBooleanAction(trigger, list.Name.Namespace, triggerIds, booleans, "OnStart", out var flag))
                    result.Add(new StoryObjectNumberActionItem(flag.TriggerId, flag.VariableName, StoryNumberOperation.Assign, 0, order, flag.Value));
                else if (TryClosedStoredTextCopy(trigger, list.Name.Namespace, triggerIds, texts, "OnStart", out var copy))
                    result.Add(new StoryObjectNumberActionItem(copy.TriggerId, copy.TargetName, StoryNumberOperation.Assign, 0, order, null, copy.SourceName));
                order++;
            }
            return result.AsReadOnly();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return []; }
    }

    /// <summary>Changes one listed Number start action in place (round 55): only the operand's varG, op and dblVal.</summary>
    public void UpdateSlideStartNumberAction(StorySlide slide, string triggerId, string variableName, StoryNumberOperation operation, double literal, string layerId = "")
    {
        ArgumentNullException.ThrowIfNull(slide); ArgumentNullException.ThrowIfNull(triggerId); ArgumentNullException.ThrowIfNull(variableName);
        if (!Enum.IsDefined(operation)) throw new ArgumentOutOfRangeException(nameof(operation));
        if (!double.IsFinite(literal)) throw new ArgumentOutOfRangeException(nameof(literal), "Choose a finite number.");
        if (GetSlideStartActions(slide, layerId).All(item => !item.TriggerId.Equals(triggerId, StringComparison.OrdinalIgnoreCase) || !item.IsNumber))
            throw new InvalidOperationException("Choose one Number start action of the selected slide.");
        var variable = ClosedStoredVariables(IsNumberVariableType).Where(pair => pair.Value.Equals(variableName, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (variable.Length != 1) throw new InvalidOperationException("Choose one user Number variable.");
        PatchTriggerOperand(ResolveSlideStartTarget(slide, layerId), triggerId,
            [("varG", variable[0].Key), ("op", StoryNumberOperations.Token(operation)), ("dblVal", literal.ToString("R", CultureInfo.InvariantCulture))]);
    }

    /// <summary>Changes one listed True/False start action in place (round 55): only the operand's varG and boolVal.</summary>
    public void UpdateSlideStartBooleanAction(StorySlide slide, string triggerId, string variableName, bool value, string layerId = "")
    {
        ArgumentNullException.ThrowIfNull(slide); ArgumentNullException.ThrowIfNull(triggerId); ArgumentNullException.ThrowIfNull(variableName);
        if (GetSlideStartActions(slide, layerId).All(item => !item.TriggerId.Equals(triggerId, StringComparison.OrdinalIgnoreCase) || item.BooleanValue == null))
            throw new InvalidOperationException("Choose one True/False start action of the selected slide.");
        var variable = ClosedStoredVariables(IsBooleanVariableType).Where(pair => pair.Value.Equals(variableName, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (variable.Length != 1) throw new InvalidOperationException("Choose one user True/False variable.");
        PatchTriggerOperand(ResolveSlideStartTarget(slide, layerId), triggerId, [("varG", variable[0].Key), ("boolVal", value ? "True" : "False")]);
    }

    /// <summary>Moves one listed start action one place earlier or later among the slide's listed start actions (round 55).</summary>
    public void MoveSlideStartAction(StorySlide slide, string triggerId, bool earlier, string layerId = "")
    {
        ArgumentNullException.ThrowIfNull(slide); ArgumentNullException.ThrowIfNull(triggerId);
        var items = GetSlideStartActions(slide, layerId);
        var index = items.ToList().FindIndex(item => item.TriggerId.Equals(triggerId, StringComparison.OrdinalIgnoreCase));
        if (index < 0) throw new InvalidOperationException("Choose one start action of the selected slide.");
        var other = earlier ? index - 1 : index + 1;
        if (other < 0 || other >= items.Count) throw new InvalidOperationException(earlier ? "This start action already runs first." : "This start action already runs last.");
        SwapTriggers(ResolveSlideStartTarget(slide, layerId), items[index].TriggerId, items[other].TriggerId);
    }

    /// <summary>Deletes one listed slide-start action, as one undoable change; refused when anything else refers to its id.</summary>
    public void DeleteSlideStartAction(StorySlide slide, string triggerId, string layerId = "")
    {
        ArgumentNullException.ThrowIfNull(slide); ArgumentNullException.ThrowIfNull(triggerId);
        if (GetSlideStartActions(slide, layerId).All(item => !item.TriggerId.Equals(triggerId, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Choose one start action of the selected slide.");
        var (part, xml, list) = ResolveSlideStartTarget(slide, layerId);
        var trigger = list.Elements().Single(element => A(element, "g").Equals(triggerId, StringComparison.OrdinalIgnoreCase));
        var references = xml.Document.Root!.DescendantsAndSelf().SelectMany(element => element.Attributes())
            .Count(attribute => attribute.Value.Equals(triggerId, StringComparison.OrdinalIgnoreCase));
        if (references != 1) throw new NotSupportedException("Something else in the slide refers to this start action, so it is kept.");
        var text = LexicalXml.Apply(xml.Text, [xml.RemoveElement(trigger)]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [part.Name] = part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }
}
