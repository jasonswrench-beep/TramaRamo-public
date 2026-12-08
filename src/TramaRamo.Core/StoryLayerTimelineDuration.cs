using System.Globalization;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private sealed record LayerTimelineDurationTarget(PartDocument Part, LexicalXml Xml, XElement Timeline,
        StoryLayer Layer, long DurationMilliseconds, double MinimumAllowedMilliseconds);

    private LayerTimelineDurationTarget ResolveLayerTimelineDurationTarget(StorySlide slide, string layerId)
    {
        var source = LayerPropertiesTarget(slide, layerId);
        var current = Slides.Single(item => item.PartName == slide.PartName && item.Id == slide.Id);
        var layer = current.Layers.Single(item => item.Id.Equals(layerId, StringComparison.OrdinalIgnoreCase));
        var matches = source.Timeline.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration
            && attribute.Name.LocalName == "min").ToArray();
        if (matches.Length != 1 || matches[0].Name.Namespace != XNamespace.None
            || !long.TryParse(matches[0].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var duration)
            || duration is < 1 or > 86400000 || matches[0].Value != duration.ToString(CultureInfo.InvariantCulture))
            throw new NotSupportedException("This layer does not have one canonical direct timeline-duration value.");
        var minimum = layer.Objects.Select(item => Math.Max(0, item.StartMs) + Math.Max(0, item.DurationMs)).DefaultIfEmpty(0).Max();
        if (!double.IsFinite(minimum) || minimum > 86400000)
            throw new NotSupportedException("The mapped object timing exceeds the bounded layer-duration contract.");
        return new(source.Part, source.Xml, source.Timeline, layer, duration, minimum);
    }

    public bool CanEditLayerTimelineDuration(StorySlide? slide, string? layerId)
    {
        if (slide == null || layerId == null) return false;
        try { _ = ResolveLayerTimelineDurationTarget(slide, layerId); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return false; }
    }

    public long GetLayerTimelineDuration(StorySlide slide, string layerId) =>
        ResolveLayerTimelineDurationTarget(slide, layerId).DurationMilliseconds;

    public void SetLayerTimelineDuration(StorySlide slide, string layerId, long durationMilliseconds)
    {
        if (durationMilliseconds is < 1 or > 86400000) throw new ArgumentOutOfRangeException(nameof(durationMilliseconds));
        var target = ResolveLayerTimelineDurationTarget(slide, layerId);
        if (durationMilliseconds < Math.Ceiling(target.MinimumAllowedMilliseconds))
            throw new ArgumentOutOfRangeException(nameof(durationMilliseconds), "Layer duration cannot end before an existing mapped object's timeline end.");
        if (target.DurationMilliseconds == durationMilliseconds) return;
        var text = LexicalXml.Apply(target.Xml.Text,
            [target.Xml.Attribute(target.Timeline, "min", durationMilliseconds.ToString(CultureInfo.InvariantCulture))]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) },
            new Dictionary<string, byte[]>(), []);
    }
}
