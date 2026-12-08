using System.Xml.Linq;

namespace TramaRamo.Core;

/// <summary>
/// A read-only source-backed candidate for one native slide-owned "when the timeline starts on this slide" Number
/// Add, Subtract or Set Literal action. In the readable corpus, 47 of the 75 Number OnStart actions are on the slide's
/// own trigger list (add 40, ass 7); the rest are on layers, which the preview does not run.
/// </summary>
public sealed record StoryPreviewStoredSlideNumberCandidate(
    string SlidePartName,
    string SlideId,
    string SlideName,
    string Event,
    string VariableId,
    string VariableName,
    double Literal,
    string TriggerId,
    int Order,
    StoryNumberOperation Operation);

public sealed partial class StoryProject
{
    private sealed record StoredSlideTrigger(StorySlide Slide, XElement Trigger, int Order, XNamespace Namespace, string[] TriggerIds);

    /// <summary>
    /// Discovers only base-slide <c>sld/trigLst</c> triggers in the closed OnStart/adjustVar/(add|minus|ass)/literal
    /// form, in source order. Layer, object and conditional triggers contribute nothing. No package, history,
    /// transient value or preview event is changed.
    /// </summary>
    public IReadOnlyList<StoryPreviewStoredSlideNumberCandidate> GetPreviewSlideStartNumberCandidates()
    {
        var result = new List<StoryPreviewStoredSlideNumberCandidate>();
        var variables = ClosedStoredVariables(IsNumberVariableType);
        if (variables.Count == 0) return result.AsReadOnly();
        foreach (var item in StoredSlideTriggers())
        {
            if (!TryClosedStoredNumberAction(item.Trigger, item.Namespace, item.TriggerIds, variables, "OnStart", out var action)) continue;
            result.Add(new StoryPreviewStoredSlideNumberCandidate(item.Slide.PartName, item.Slide.Id, item.Slide.Name, "OnStart",
                action.VariableId, action.VariableName, action.Literal, action.TriggerId, item.Order, action.Operation));
        }
        return result.AsReadOnly();
    }

    // Every trigger on a base slide's own single, attribute-free trigger list, in source order.
    private List<StoredSlideTrigger> StoredSlideTriggers()
    {
        var result = new List<StoredSlideTrigger>();
        foreach (var slide in Slides)
        {
            try
            {
                var root = GetPart(slide.PartName).Current(_edits).Root;
                if (root == null || root.Name.LocalName != "sld" || !A(root, "g").Equals(slide.Id, StringComparison.OrdinalIgnoreCase)) continue;
                var lists = root.Elements().Where(element => element.Name.LocalName == "trigLst").ToArray();
                if (lists.Length != 1 || lists[0].Name.Namespace != root.Name.Namespace
                    || lists[0].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration)
                    || lists[0].Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value))) continue;
                var triggerIds = root.Descendants().Where(element => element.Name.LocalName is "trig" or "elseTrigger")
                    .Select(element => A(element, "g")).Where(id => id.Length > 0).ToArray();
                var triggers = lists[0].Elements().ToArray();
                for (var order = 0; order < triggers.Length; order++)
                    result.Add(new StoredSlideTrigger(slide, triggers[order], order, root.Name.Namespace, triggerIds));
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException)
            {
                // An unclosed slide remains inspectable but contributes no candidate.
            }
        }
        return result;
    }
}
