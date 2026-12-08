using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed record StoryLayerTransitionEvidence(
    string SlidePartName,
    string SlideId,
    string LayerId,
    string LayerName,
    string TransitionElementXml,
    int TransitionAttributeCount,
    int TransitionChildCount);

public sealed partial class StoryProject
{
    /// <summary>Returns bounded exact layer transition source without assigning behavior.</summary>
    public StoryLayerTransitionEvidence? GetLayerTransitionEvidence(StorySlide? slide, string layerId)
    {
        if (slide == null || layerId == null || slide.ProjectIdentity != _identity) return null;
        try
        {
            var current = Slides.SingleOrDefault(item => item.PartName == slide.PartName && item.Id == slide.Id);
            var layer = current?.Layers.SingleOrDefault(item => item.Id == layerId);
            if (current == null || layer == null) return null;
            var xml = StructuralXmlFor(GetPart(current.PartName)); var root = xml.Document.Root;
            if (root == null || root.Name.LocalName != "sld" || A(root, "g") != current.Id) return null;
            var layerLists = root.Elements().Where(element => element.Name.LocalName == "sldLayerLst").ToArray();
            if (layerLists.Length != 1) return null;
            var owners = layerLists[0].Elements().Where(element => A(element, "g") == layerId).ToArray();
            if (owners.Length != 1 || owners[0].Name.LocalName is not ("sldLayer" or "feedBackLayer")) return null;
            var transitions = owners[0].Elements().Where(element => element.Name.LocalName == "trans").ToArray();
            if (transitions.Length != 1 || transitions[0].Name.Namespace != owners[0].Name.Namespace) return null;
            var transition = transitions[0];
            if (transition.DescendantsAndSelf().Count() > 1024 || transition.Attributes().Count() > 256
                || transition.DescendantsAndSelf().Any(element => element.Attributes().Count() > 256)) return null;
            var raw = xml.RawElement(transition); if (raw.Length > 65536 || raw.IndexOf('\0') >= 0) return null;
            return new StoryLayerTransitionEvidence(current.PartName, current.Id, layer.Id, layer.Name, raw,
                transition.Attributes().Count(), transition.Elements().Count());
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return null; }
    }
}
