using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private (PartDocument Part, LexicalXml Xml, XElement Layer) EmptyLayerDeletionTarget(StorySlide slide, string layerId)
    {
        var source = LayerPropertiesTarget(slide, layerId); _ = LayerOrderingTarget(slide, layerId);
        var shapes = source.Layer.Elements().Where(e => e.Name.LocalName == "shapeLst").ToArray();
        var triggers = source.Layer.Elements().Where(e => e.Name.LocalName == "trigLst").ToArray();
        if (shapes.Length != 1 || triggers.Length != 1 || shapes.Concat(triggers).Any(e => e.Name.Namespace != source.Layer.Name.Namespace || e.HasElements || !string.IsNullOrWhiteSpace(e.Value))
            || source.Layer.Elements().Any(e => e.Name.LocalName is not ("tmProps" or "sz" or "bg" or "shapeLst" or "trigLst" or "localizedName" or "trans" or "thumbProv")))
            throw new NotSupportedException("Only an empty independent layer with no local objects or triggers can be deleted in this version.");
        var owned = source.Layer.DescendantsAndSelf().Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.Namespace == XNamespace.None && a.Name.LocalName is "g" or "verG").ToArray();
        if (owned.Any(a => !Guid.TryParseExact(a.Value, "D", out var g) || g == Guid.Empty)
            || !owned.Any(a => ReferenceEquals(a.Parent, source.Timeline) && a.Name.LocalName == "g"))
            throw new NotSupportedException("The empty layer's owned source identities are incomplete.");
        return (source.Part, source.Xml, source.Layer);
    }

    /// <summary>Checks local empty-layer ownership. Delete additionally rejects remaining project XML references.</summary>
    public bool CanDeleteEmptyLayer(StorySlide? slide, string? layerId)
    {
        if (slide == null || layerId == null) return false;
        try { _ = EmptyLayerDeletionTarget(slide, layerId); return true; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    /// <summary>Removes one empty, unreferenced layer as one Undo, retaining every shared layout/media part.</summary>
    public void DeleteEmptyLayer(StorySlide slide, string layerId)
    {
        var source = EmptyLayerDeletionTarget(slide, layerId);
        var ids = source.Layer.DescendantsAndSelf().Attributes()
            .Where(a => !a.IsNamespaceDeclaration && a.Name.Namespace == XNamespace.None && a.Name.LocalName is "g" or "verG")
            .Select(a => a.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var result = LexicalXml.Apply(source.Xml.Text, [source.Xml.RemoveElement(source.Layer)]);
        foreach (var name in _entrySizes.Keys.Where(IsXmlPart).ToArray())
        {
            var xml = name == source.Part.Name ? LexicalXml.Parse(result) : GetPart(name).Current(_edits);
            if (xml.Descendants().Attributes().Where(a => !a.IsNamespaceDeclaration).Any(a => ids.Any(id => ContainsSourceReference(a.Value, id)))
                || xml.DescendantNodes().OfType<XText>().Any(t => ids.Any(id => ContainsSourceReference(t.Value, id))))
                throw new NotSupportedException("This layer is still referenced elsewhere in the project. Its source and Undo history are preserved.");
        }
        ApplyPackageChanges(new Dictionary<string, byte[]> { [source.Part.Name] = source.Part.Encode(result) }, new Dictionary<string, byte[]>(), []);
    }
}
