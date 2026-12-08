using System.Globalization;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private (StorySlide Slide, StoryLayer Layer, StoryNewLayerOptions Options, int Index) LayerDuplicationTarget(StorySlide slide, string layerId)
    {
        var source = LayerPropertiesTarget(slide, layerId); var order = LayerOrderingTarget(slide, layerId);
        var current = Slides.Single(s => s.PartName == slide.PartName && s.Id == slide.Id); var layer = current.Layers.Single(l => l.Id.Equals(layerId, StringComparison.OrdinalIgnoreCase));
        var properties = GetLayerProperties(current, layerId); _ = SlideCreationName(properties.Name); var layout = A(source.Layer, "layoutG"); _ = LayerCreationTarget(current, layout);
        string[] allowed = ["g", "verG", "timeManagerVisibilityLocked", "typeName", "id", "state", "showMasterSp", "name", "role", "resetMode", "layoutG", "stateG", "showPlay", "clrScheme", "isDrawingThemeUpgraded", "modal", "pause", "stop", "hideEnd", "top", "seek", "presentAs", "labeledBy", "describedBy", "hideAllInheritable"];
        if (source.Layer.Attributes().Any(a => !a.IsNamespaceDeclaration && (a.Name.Namespace != XNamespace.None || !allowed.Contains(a.Name.LocalName))))
            throw new NotSupportedException("This layer has unmapped metadata that cannot be duplicated yet.");
        foreach (var pair in new Dictionary<string, string> { ["timeManagerVisibilityLocked"] = "false", ["typeName"] = "", ["state"] = "0", ["showMasterSp"] = "false", ["role"] = "", ["resetMode"] = "auto", ["stateG"] = Guid.Empty.ToString(), ["showPlay"] = "false", ["clrScheme"] = "def", ["isDrawingThemeUpgraded"] = "true", ["top"] = "true", ["seek"] = "auto", ["presentAs"] = "Layer", ["labeledBy"] = Guid.Empty.ToString(), ["describedBy"] = Guid.Empty.ToString() })
            if (source.Layer.Attribute(pair.Key) == null || A(source.Layer, pair.Key) != pair.Value)
                throw new NotSupportedException("This layer's behavior or reference ownership is not mapped for duplication.");
        var ownedIds = new[] { A(source.Layer, "g"), A(source.Layer, "verG"), A(source.Timeline, "g"), A(source.Timeline, "verG") };
        if (ownedIds.Any(v => !Guid.TryParseExact(v, "D", out var id) || id == Guid.Empty) || ownedIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 4)
            throw new NotSupportedException("The layer and timeline identities are not independent.");
        var expected = new[] { "tmProps", "sz", "bg", "shapeLst", "trigLst", "localizedName", "trans" };
        if (source.Layer.Elements().Any(e => e.Name.Namespace != source.Layer.Name.Namespace || !expected.Append("thumbProv").Contains(e.Name.LocalName))
            || expected.Any(n => source.Layer.Elements().Count(e => e.Name.LocalName == n) != 1) || source.Layer.Elements().Count(e => e.Name.LocalName == "thumbProv") > 1)
            throw new NotSupportedException("The layer has unmapped source sections.");
        foreach (var n in new[] { "trigLst", "localizedName", "trans" })
        {
            var node = Child(source.Layer, n)!;
            if (node.HasElements || node.Attributes().Any(a => !a.IsNamespaceDeclaration) || !string.IsNullOrWhiteSpace(node.Value))
                throw new NotSupportedException("Layer triggers, transitions or localized names are not mapped for duplication.");
        }
        XElement Compact(XElement node)
        { var result = new XElement(node); foreach (var text in result.DescendantNodes().OfType<XText>().Where(t => string.IsNullOrWhiteSpace(t.Value)).ToArray()) text.Remove(); return result; }
        if (!XNode.DeepEquals(Compact(Child(source.Layer, "bg")!), NewLayerBackground(source.Layer.Name.Namespace)))
            throw new NotSupportedException("Only the mapped default layer background can be duplicated in this version.");
        var size = Child(source.Layer, "sz")!;
        if (A(size, "w") != "0" || A(size, "h") != "0" || size.HasElements || size.Attributes().Any(a => a.Name.Namespace != XNamespace.None || a.Name.LocalName is not ("w" or "h")))
            throw new NotSupportedException("The layer geometry inheritance is not mapped for duplication.");
        if (!int.TryParse(A(source.Timeline, "min"), NumberStyles.None, CultureInfo.InvariantCulture, out var duration) || duration is < 1 or > 86400000
            || A(source.Timeline, "cur") != "0" || A(source.Timeline, "visible") != "true"
            || source.Timeline.Attributes().Any(a => !a.IsNamespaceDeclaration && (a.Name.Namespace != XNamespace.None || a.Name.LocalName is not ("g" or "verG" or "cur" or "min" or "visible" or "hideAll")))
            || source.Timeline.Elements().Count() != 1 || Child(source.Timeline, "markers") is not { } markers || markers.HasElements
            || markers.Name.Namespace != source.Layer.Name.Namespace || !string.IsNullOrWhiteSpace(markers.Value) || A(markers, "nextId") != "0" || markers.Attributes().Any(a => a.Name.LocalName != "nextId"))
            throw new NotSupportedException("The layer timeline or markers are not mapped for duplication.");
        if (Child(source.Layer, "thumbProv") is { } cache && (cache.HasElements || !string.IsNullOrWhiteSpace(cache.Value) || cache.Attributes().Any(a => a.Name.Namespace != XNamespace.None || a.Name.LocalName is not ("g" or "sz"))))
            throw new NotSupportedException("The layer thumbnail cache contains unmapped source metadata.");
        var shapes = Child(source.Layer, "shapeLst")!; var nodes = shapes.Elements().ToArray();
        if (shapes.Attributes().Any(a => !a.IsNamespaceDeclaration) || shapes.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value))
            || nodes.Length != layer.Objects.Count || nodes.Any(n => n.Name.Namespace != source.Layer.Name.Namespace)
            || !nodes.Select(n => A(n, "g")).Order(StringComparer.Ordinal).SequenceEqual(layer.Objects.Select(o => o.Id).Order(StringComparer.Ordinal))
            || layer.Objects.Count > 0 && !CanDuplicateObjects(layer.Objects))
            throw new NotSupportedException("Every layer object needs an independent mapped clipboard owner before the layer can be duplicated.");
        return (current, layer, new() { Name = properties.Name, LayoutId = layout, DurationMilliseconds = duration, HideOtherLayers = properties.HideOtherLayers,
            HideBaseObjects = properties.HideBaseObjects, HideWhenFinished = properties.HideWhenFinished, PauseBaseTimeline = properties.PauseBaseTimeline,
            PreventBackgroundInteraction = properties.PreventBackgroundInteraction }, Array.IndexOf(order.Layers, order.Layer));
    }

    public bool CanDuplicateLayer(StorySlide? slide, string? layerId)
    {
        if (slide == null || layerId == null) return false;
        try { _ = LayerDuplicationTarget(slide, layerId); return true; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    /// <summary>Duplicates a closed independent layer, source-owned objects and settings together with fresh identities and one Undo.</summary>
    public StoryLayer DuplicateLayer(StorySlide slide, string layerId)
    {
        var source = LayerDuplicationTarget(slide, layerId);
        var clipboard = source.Layer.Objects.Count == 0 ? null : CopyObjects(source.Layer.Objects);
        var names = source.Slide.Layers.Select(l => l.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase); var serial = 1; string name;
        do
        {
            var suffix = serial == 1 ? " copy" : " copy " + serial.ToString(CultureInfo.InvariantCulture); serial++;
            var prefix = source.Options.Name[..Math.Min(source.Options.Name.Length, 255 - suffix.Length)].TrimEnd();
            if (prefix.Length > 0 && char.IsHighSurrogate(prefix[^1])) prefix = prefix[..^1];
            name = prefix + suffix;
        } while (names.Contains(name));
        StoryLayer? result = null;
        RunTransaction(() =>
        {
            var added = CreateLayer(Slides.Single(s => s.PartName == source.Slide.PartName), source.Options with { Name = name });
            if (clipboard != null) PasteObjects(clipboard, Slides.Single(s => s.PartName == source.Slide.PartName), added.Id, 0, 0);
            ReorderLayer(Slides.Single(s => s.PartName == source.Slide.PartName), added.Id, source.Index + 1);
            result = Slides.Single(s => s.PartName == source.Slide.PartName).Layers.Single(l => l.Id == added.Id);
        });
        return result!;
    }
}
