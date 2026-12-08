using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed record StoryLayerRevisitSeekEvidence(
    string SlidePartName,
    string SlideId,
    string LayerId,
    string LayerName,
    string ResetModeSourceToken,
    string SeekSourceToken);

public sealed partial class StoryProject
{
    /// <summary>
    /// Returns exact direct layer resetMode/seek tokens without assigning
    /// revisit or seeking semantics. Unsupported source remains absent.
    /// </summary>
    public StoryLayerRevisitSeekEvidence? GetLayerRevisitSeekEvidence(StorySlide? slide, string? layerId)
    {
        if (slide == null || slide.ProjectIdentity != _identity || string.IsNullOrWhiteSpace(layerId)) return null;
        try
        {
            var current = Slides.SingleOrDefault(item => item.PartName == slide.PartName && item.Id == slide.Id);
            var layer = current?.Layers.SingleOrDefault(item => item.Id.Equals(layerId, StringComparison.OrdinalIgnoreCase));
            if (current == null || layer == null) return null;
            var root = GetPart(current.PartName).Current(_edits).Root;
            if (root == null || root.Name.LocalName != "sld" || A(root, "g") != current.Id) return null;
            var lists = root.Elements().Where(element => element.Name.LocalName == "sldLayerLst").ToArray();
            if (lists.Length != 1 || lists[0].Name.Namespace != root.Name.Namespace) return null;
            var owners = lists[0].Elements().Where(element => element.Name.LocalName is "sldLayer" or "feedBackLayer"
                && A(element, "g").Equals(layer.Id, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (owners.Length != 1 || owners[0].Name.Namespace != root.Name.Namespace) return null;
            var reset = DirectToken(owners[0], "resetMode"); var seek = DirectToken(owners[0], "seek");
            if (reset == null || seek == null) return null;
            return new StoryLayerRevisitSeekEvidence(current.PartName, current.Id, layer.Id, layer.Name, reset, seek);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return null; }
    }

    private static string? DirectToken(XElement owner, string name)
    {
        var matches = owner.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration
            && attribute.Name.LocalName == name).ToArray();
        return matches.Length == 1 && matches[0].Name.Namespace == XNamespace.None
            && IsClosedRevisitToken(matches[0].Value) ? matches[0].Value : null;
    }
}
