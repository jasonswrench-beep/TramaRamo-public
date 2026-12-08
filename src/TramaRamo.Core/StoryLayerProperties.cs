using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed record StoryLayerProperties
{
    public string Name { get; init; } = "";
    public bool HideOtherLayers { get; init; }
    public bool HideBaseObjects { get; init; }
    public bool HideWhenFinished { get; init; }
    public bool PauseBaseTimeline { get; init; }
    public bool PreventBackgroundInteraction { get; init; }
}

public sealed partial class StoryProject
{
    private (PartDocument Part, LexicalXml Xml, XElement Layer, XElement Timeline) LayerPropertiesTarget(StorySlide slide, string layerId)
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
            throw new NotSupportedException("Choose a uniquely owned source layer.");
        var layers = lists[0].Elements().Where(e => e.Name.LocalName is "sldLayer" or "feedBackLayer").ToArray();
        if (layers.Any(e => e.Name.Namespace != root.Name.Namespace || !Guid.TryParseExact(A(e, "g"), "D", out var g) || g == Guid.Empty)
            || layers.Select(e => A(e, "g")).Distinct(StringComparer.OrdinalIgnoreCase).Count() != layers.Length)
            throw new NotSupportedException("The layer identities are ambiguous.");
        var layer = layers.SingleOrDefault(e => A(e, "g").Equals(layerId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("The layer no longer exists.");
        // Dialog/feedback semantics and missing/default-only fields remain source-bound.
        if (layer.Name.LocalName != "sldLayer" || A(layer, "role") != "" || A(layer, "presentAs") != "Layer"
            || layer.Attribute("name") == null || layer.Elements().Any(e => e.Name.LocalName == "localizedName" && (e.HasElements || !string.IsNullOrWhiteSpace(e.Value))))
            throw new NotSupportedException("This layer's type or localized name requires an unmapped property editor.");
        var timelines = layer.Elements().Where(e => e.Name.LocalName == "tmProps").ToArray();
        if (timelines.Length != 1 || timelines[0].Name.Namespace != root.Name.Namespace)
            throw new NotSupportedException("The layer timeline ownership is ambiguous.");
        var timeline = timelines[0];
        foreach (var name in new[] { "stop", "hideEnd", "pause", "modal", "hideAllInheritable" }) _ = LayerPropertyFlag(layer, name);
        if (LayerPropertyFlag(layer, "hideAllInheritable") != LayerPropertyFlag(timeline, "hideAll"))
            throw new NotSupportedException("The base-visibility fields have different source values.");
        return (part, xml, layer, timeline);
    }

    private static bool LayerPropertyFlag(XElement node, string name) => A(node, name) switch
    { "true" => true, "false" => false, _ => throw new NotSupportedException("The layer's " + name + " flag is not mapped.") };

    public bool CanEditLayerProperties(StorySlide? slide, string? layerId)
    {
        if (slide == null || layerId == null) return false;
        try { _ = LayerPropertiesTarget(slide, layerId); return true; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    public StoryLayerProperties GetLayerProperties(StorySlide slide, string layerId)
    {
        var target = LayerPropertiesTarget(slide, layerId); var layer = target.Layer;
        return new() { Name = A(layer, "name"), HideOtherLayers = LayerPropertyFlag(layer, "stop"), HideBaseObjects = LayerPropertyFlag(layer, "hideAllInheritable"),
            HideWhenFinished = LayerPropertyFlag(layer, "hideEnd"), PauseBaseTimeline = LayerPropertyFlag(layer, "pause"), PreventBackgroundInteraction = LayerPropertyFlag(layer, "modal") };
    }

    /// <summary>Changes only mapped name/visibility/interaction fields, preserving all content and references as one Undo.</summary>
    public void SetLayerProperties(StorySlide slide, string layerId, StoryLayerProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties); var name = SlideCreationName(properties.Name);
        var target = LayerPropertiesTarget(slide, layerId);
        if (target.Layer.Parent!.Elements().Any(e => !ReferenceEquals(e, target.Layer) && A(e, "name").Trim().Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Choose a distinct layer name.");
        var patches = new List<TextPatch>();
        void Set(XElement node, string field, string value)
        { if (A(node, field) != value) patches.Add(target.Xml.Attribute(node, field, value)); }
        string Flag(bool value) => value ? "true" : "false";
        Set(target.Layer, "name", name); Set(target.Layer, "stop", Flag(properties.HideOtherLayers));
        Set(target.Layer, "hideAllInheritable", Flag(properties.HideBaseObjects)); Set(target.Timeline, "hideAll", Flag(properties.HideBaseObjects));
        Set(target.Layer, "hideEnd", Flag(properties.HideWhenFinished)); Set(target.Layer, "pause", Flag(properties.PauseBaseTimeline));
        Set(target.Layer, "modal", Flag(properties.PreventBackgroundInteraction));
        if (patches.Count == 0) return;
        var text = LexicalXml.Apply(target.Xml.Text, patches);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
    }
}
