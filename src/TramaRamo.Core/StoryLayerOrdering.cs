using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private (PartDocument Part, LexicalXml Xml, XElement[] Layers, XElement Layer) LayerOrderingTarget(StorySlide slide, string layerId)
    {
        ArgumentNullException.ThrowIfNull(slide); ArgumentNullException.ThrowIfNull(layerId);
        if (slide.ProjectIdentity != _identity || !Guid.TryParseExact(layerId, "D", out var id) || id == Guid.Empty)
            throw new InvalidOperationException("Choose a layer in this open project.");
        var current = Slides.SingleOrDefault(s => s.PartName == slide.PartName && s.Id == slide.Id)
            ?? throw new InvalidOperationException("The slide no longer exists.");
        var part = GetPart(current.PartName); var xml = StructuralXmlFor(part); var root = xml.Document.Root!;
        if (root.Name.LocalName != "sld" || A(root, "g") != current.Id || root.Name.Namespace != _story.Current(_edits).Root!.Name.Namespace)
            throw new NotSupportedException("The slide source ownership is not mapped.");
        var lists = root.Elements().Where(e => e.Name.LocalName == "sldLayerLst").ToArray();
        if (lists.Length != 1 || lists[0].Name.Namespace != root.Name.Namespace)
            throw new NotSupportedException("Choose a uniquely owned layer list.");
        var layers = lists[0].Elements().Where(e => e.Name.LocalName is "sldLayer" or "feedBackLayer").ToArray();
        // Explicit per-layer ordering fields would need a coordinated operation; never silently leave them stale.
        if (layers.Any(e => e.Name.Namespace != root.Name.Namespace || !Guid.TryParseExact(A(e, "g"), "D", out var g) || g == Guid.Empty
                || e.Attributes().Any(a => a.Name.LocalName is "zOrder" or "index" or "order"))
            || layers.Select(e => A(e, "g")).Distinct(StringComparer.OrdinalIgnoreCase).Count() != layers.Length
            || lists[0].Elements().Any(e => e.Name.LocalName is not ("sldLayer" or "feedBackLayer")))
            throw new NotSupportedException("The layer list has unmapped identities or ordering fields.");
        var layer = layers.SingleOrDefault(e => A(e, "g").Equals(layerId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("The layer no longer exists.");
        return (part, xml, layers, layer);
    }

    public bool CanReorderLayer(StorySlide? slide, string? layerId)
    {
        if (slide == null || layerId == null) return false;
        try { _ = LayerOrderingTarget(slide, layerId); return true; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    /// <summary>Moves an existing layer to a zero-based source-list index without rewriting any layer content or identity.</summary>
    public void ReorderLayer(StorySlide slide, string layerId, int index)
    {
        var target = LayerOrderingTarget(slide, layerId);
        if (index < 0 || index >= target.Layers.Length) throw new ArgumentOutOfRangeException(nameof(index));
        var ordered = target.Layers.ToList(); var previous = ordered.IndexOf(target.Layer); if (previous == index) return;
        ordered.RemoveAt(previous); ordered.Insert(index, target.Layer);
        var text = LexicalXml.Apply(target.Xml.Text, CourseOrderPatches(target.Xml, target.Layers, ordered.ToArray()));
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }
}
