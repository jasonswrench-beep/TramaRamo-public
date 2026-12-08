using System.Globalization;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed record StoryNewLayerOptions
{
    public string Name { get; init; } = "New layer";
    public string LayoutId { get; init; } = "";
    public int DurationMilliseconds { get; init; } = 5000;
    public bool HideOtherLayers { get; init; } = true;
    public bool HideBaseObjects { get; init; }
    public bool HideWhenFinished { get; init; }
    public bool PauseBaseTimeline { get; init; }
    public bool PreventBackgroundInteraction { get; init; }
}

public sealed partial class StoryProject
{
    /// <summary>Empty feedback layouts with one registered theme/master owner; no layout or template cloning.</summary>
    public IReadOnlyList<StoryBlankSlideLayout> GetBlankLayerLayouts() => BlankLayouts("Blank", "Feedback").Select(l => l.Choice).ToArray();

    private (PartDocument Part, LexicalXml Xml, XElement Slide, XElement? Layers, BlankLayout Layout) LayerCreationTarget(StorySlide slide, string layoutId)
    {
        ArgumentNullException.ThrowIfNull(slide); ArgumentNullException.ThrowIfNull(layoutId);
        if (slide.ProjectIdentity != _identity) throw new InvalidOperationException("Choose a slide in this project.");
        var current = Slides.SingleOrDefault(s => s.PartName == slide.PartName && s.Id == slide.Id)
            ?? throw new InvalidOperationException("The slide no longer exists.");
        var part = GetPart(current.PartName); var xml = StructuralXmlFor(part); var root = xml.Document.Root!;
        if (root.Name.LocalName != "sld" || A(root, "g") != current.Id || !Guid.TryParseExact(current.Id, "D", out var id) || id == Guid.Empty
            || root.Name.Namespace != _story.Current(_edits).Root!.Name.Namespace)
            throw new NotSupportedException("The slide's source ownership is not mapped for layer creation.");
        var lists = root.Elements().Where(e => e.Name.LocalName == "sldLayerLst").ToArray();
        if (lists.Length > 1 || lists.Any(e => e.Name.Namespace != root.Name.Namespace))
            throw new NotSupportedException("The slide has ambiguous layer containers.");
        var list = lists.SingleOrDefault(); var layers = list?.Elements().ToArray() ?? [];
        if (layers.Any(e => e.Name.Namespace != root.Name.Namespace || e.Name.LocalName is not ("sldLayer" or "feedBackLayer")
                || !Guid.TryParseExact(A(e, "g"), "D", out var g) || g == Guid.Empty
                || !int.TryParse(A(e, "id"), NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < 1 || n == int.MaxValue)
            || layers.Select(e => A(e, "g")).Distinct(StringComparer.OrdinalIgnoreCase).Count() != layers.Length
            || layers.Select(e => int.Parse(A(e, "id"), CultureInfo.InvariantCulture)).Distinct().Count() != layers.Length)
            throw new NotSupportedException("The existing layer identities are incomplete or ambiguous.");
        var layouts = BlankLayouts("Blank", "Feedback");
        var layout = layoutId.Length == 0 ? layouts.FirstOrDefault() : layouts.SingleOrDefault(l => l.Choice.Id.Equals(layoutId, StringComparison.OrdinalIgnoreCase));
        if (layout == null) throw new NotSupportedException("Choose a supported empty feedback layout from this project.");
        return (part, xml, root, list, layout);
    }

    public bool CanCreateLayer(StorySlide? slide)
    {
        if (slide == null) return false;
        try { _ = LayerCreationTarget(slide, ""); return true; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException) { return false; }
    }

    /// <summary>Adds a new empty layer with an independent timeline as one undo action.</summary>
    public StoryLayer CreateLayer(StorySlide slide, StoryNewLayerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var name = SlideCreationName(options.Name);
        if (options.DurationMilliseconds is < 1 or > 86400000) throw new ArgumentOutOfRangeException(nameof(options.DurationMilliseconds));
        var target = LayerCreationTarget(slide, options.LayoutId);
        if (Slides.Single(s => s.PartName == target.Part.Name).Layers.Any(l => l.Name.Trim().Equals(name, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("Choose a distinct layer name.");
        var reserved = _entrySizes.Keys.Where(IsXmlPart).SelectMany(n => GetPart(n).Current(_edits).Descendants().Attributes())
            .Select(a => a.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string Id() { string id; do { id = Guid.NewGuid().ToString(); } while (!reserved.Add(id)); return id; }
        var number = checked((target.Layers?.Elements().Select(e => int.Parse(A(e, "id"), CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Max() ?? 0) + 1);
        var ns = target.Slide.Name.Namespace;
        XElement E(string n, params object[] values) => new(ns + n, values);
        XAttribute AValue(string n, object value) => new(n, value);
        string Flag(bool value) => value ? "true" : "false";
        var id = Id();
        var node = E("sldLayer", AValue("g", id), AValue("verG", Id()), AValue("timeManagerVisibilityLocked", "false"),
            AValue("typeName", ""), AValue("id", number), AValue("state", "0"), AValue("showMasterSp", "false"), AValue("name", name), AValue("role", ""),
            AValue("resetMode", "auto"), AValue("layoutG", target.Layout.Choice.Id), AValue("stateG", Guid.Empty), AValue("showPlay", "false"),
            AValue("clrScheme", "def"), AValue("isDrawingThemeUpgraded", "true"), AValue("modal", Flag(options.PreventBackgroundInteraction)),
            AValue("pause", Flag(options.PauseBaseTimeline)), AValue("stop", Flag(options.HideOtherLayers)), AValue("hideEnd", Flag(options.HideWhenFinished)),
            AValue("top", "true"), AValue("seek", "auto"), AValue("presentAs", "Layer"), AValue("labeledBy", Guid.Empty), AValue("describedBy", Guid.Empty),
            AValue("hideAllInheritable", Flag(options.HideBaseObjects)),
            E("tmProps", AValue("g", Id()), AValue("verG", Id()), AValue("cur", "0"), AValue("min", options.DurationMilliseconds), AValue("visible", "true"),
                AValue("hideAll", Flag(options.HideBaseObjects)), E("markers", AValue("nextId", "0"))),
            E("sz", AValue("w", "0"), AValue("h", "0")),
            NewLayerBackground(ns),
            E("shapeLst"), E("trigLst"), E("localizedName"), E("trans"));
        var patch = target.Layers == null
            ? target.Xml.AppendChild(target.Slide, E("sldLayerLst", AValue("nextIdx", "0"), node).ToString(SaveOptions.DisableFormatting))
            : target.Xml.AppendChild(target.Layers, node.ToString(SaveOptions.DisableFormatting));
        var text = LexicalXml.Apply(target.Xml.Text, [patch]); StoryLayer? result = null;
        RunTransaction(() =>
        {
            ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
            result = Slides.Single(s => s.PartName == target.Part.Name).Layers.Single(l => l.Id == id);
        });
        return result!;
    }

    private static XElement NewLayerBackground(XNamespace ns)
    {
        XElement E(string n, params object[] values) => new(ns + n, values);
        XAttribute AValue(string n, object value) => new(n, value);
        return E("bg", E("lineStyle", AValue("w", "0"), AValue("scale", "1"), AValue("cap", "def"), AValue("join", "def"), AValue("dash", "cstm"), AValue("cmpnd", "cstm"),
                E("arrow", AValue("scale", "1"), E("begin", AValue("type", "def"), AValue("sz", "def")), E("end", AValue("type", "def"), AValue("sz", "def")))),
                E("gradOvrlyFill", AValue("type", "def"), AValue("style", "def"), AValue("rot", "none"), AValue("angle", "3.4028235E+38"), AValue("blendMode", "def"),
                    AValue("alpha", "-1"), AValue("scale", "-1"), AValue("reverse", "none"), AValue("adjustY", "-2147483648"), AValue("overlayFillType", "Default"),
                    E("centerPt", AValue("x", "-1"), AValue("y", "-1")), E("fillRect", AValue("l", "0"), AValue("t", "0"), AValue("r", "0"), AValue("b", "0")), E("stops")));
    }
}
