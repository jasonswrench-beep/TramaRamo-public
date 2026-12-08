using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace TramaRamo.Core;

public enum StoryNewObjectType { TextBox, Rectangle, RoundedRectangle, Oval }

public sealed record StoryObjectCreationOptions
{
    public StoryNewObjectType Type { get; init; } = StoryNewObjectType.TextBox;
    public string Name { get; init; } = "";
    public string Text { get; init; } = "";
    public double X { get; init; } = 40;
    public double Y { get; init; } = 40;
    public double Width { get; init; } = 320;
    public double Height { get; init; } = 80;
    public string FontFamily { get; init; } = "Arial";
    public double FontSize { get; init; } = 24;
    public string TextColor { get; init; } = "#102037";
    public string FillColor { get; init; } = "#D6EEEC";
    public string StrokeColor { get; init; } = "#236E69";
    public bool IsDecorative { get; init; }
}

public sealed partial class StoryProject
{
    private (PartDocument Part, LexicalXml Xml, XElement Container) CreationTarget(StorySlide slide, string layerId)
    {
        var target = ObjectInsertionTarget(slide, layerId);
        var owner = target.Container.Parent!;
        var root = target.Xml.Document.Root!;
        if (root.Name.LocalName != "sld" || target.Container.Name.Namespace != owner.Name.Namespace || owner.Name.Namespace != root.Name.Namespace
            || owner.Name.LocalName is not ("sld" or "sldLayer" or "feedBackLayer"))
            throw new NotSupportedException("The target's object namespace/ownership is not mapped for creation.");
        if (target.Container.Elements().Any(n => n.Name.Namespace != owner.Name.Namespace))
            throw new NotSupportedException("The target contains mixed object namespaces; its source is preserved.");
        var top = target.Container.Elements().Select(n => Number(n, "zOrder", 0)).DefaultIfEmpty(-1).Max();
        if (Math.Abs(top) > 99999999) throw new NotSupportedException("The target stacking order is outside the supported range.");
        return target;
    }

    public bool CanCreateObject(StorySlide? slide, string layerId = "")
    {
        if (slide == null) return false;
        try { _ = CreationTarget(slide, layerId); return true; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException) { return false; }
    }

    /// <summary>Creates an independent declaration; never clones source objects, placeholders, or course resources.</summary>
    public StoryObject CreateObject(StorySlide slide, StoryObjectCreationOptions options, string layerId = "")
    {
        ValidateCreationOptions(options);
        var target = CreationTarget(slide, layerId);
        var ns = target.Container.Name.Namespace;
        var reserved = _entrySizes.Keys.Where(IsXmlPart).SelectMany(name => GetPart(name).Current(_edits).Descendants().Attributes())
            .Select(a => a.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string Id() { string id; do { id = Guid.NewGuid().ToString(); } while (!reserved.Add(id)); return id; }
        var baseName = options.Type switch { StoryNewObjectType.TextBox => "Text Box", StoryNewObjectType.Rectangle => "Rectangle", StoryNewObjectType.RoundedRectangle => "Rounded Rectangle", _ => "Oval" };
        var names = target.Container.Elements().Select(n => A(n, "name")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var name = options.Name.Trim();
        if (name.Length == 0) { var index = 1; do { name = baseName + " " + index++; } while (names.Contains(name)); }
        var top = target.Container.Elements().Select(n => Number(n, "zOrder", 0)).DefaultIfEmpty(-1).Max();
        var numericIds = target.Container.Elements().Select(n => int.TryParse(A(n, "id"), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0);
        var numericId = checked(numericIds.DefaultIfEmpty(0).Max() + 1);
        var duration = Number(Child(target.Container.Parent, "tmProps"), "min", 5000);
        if (!double.IsFinite(duration) || duration < 1 || duration > 86400000) duration = 5000;
        var node = BuildIndependentObject(options, ns, Id, numericId, name, top + 1, duration, CanvasWidth, CanvasHeight, FontScale);
        var id = A(node, "g");
        ValidateStructuralNode(node);
        var result = LexicalXml.Apply(target.Xml.Text, [target.Xml.AppendChild(target.Container, node.ToString(SaveOptions.DisableFormatting))]);
        StoryObject? added = null;
        RunTransaction(() =>
        {
            ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(result) }, new Dictionary<string, byte[]>(), []);
            var current = Slides.Single(s => s.PartName == target.Part.Name);
            var objects = layerId.Length == 0 ? current.Objects : current.Layers.Single(l => l.Id == layerId).Objects;
            added = objects.Single(o => o.Id == id);
        });
        return added!;
    }

    private static void ValidateCreationOptions(StoryObjectCreationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!Enum.IsDefined(options.Type)) throw new ArgumentOutOfRangeException(nameof(options.Type));
        foreach (var value in new[] { options.Name, options.Text, options.FontFamily, options.TextColor, options.FillColor, options.StrokeColor })
        { ArgumentNullException.ThrowIfNull(value); XmlConvert.VerifyXmlChars(value); }
        if (options.Name.Length > 255 || options.Text.Length > 100000 || string.IsNullOrWhiteSpace(options.FontFamily) || options.FontFamily.Length > 128)
            throw new ArgumentException("Use a name up to 255 characters, text up to 100000 characters, and a font name up to 128 characters.");
        if (!options.IsDecorative && string.IsNullOrWhiteSpace(options.Text))
            throw new ArgumentException("Enter learner text or mark the empty shape as decorative.");
        if (options.Type == StoryNewObjectType.TextBox && string.IsNullOrWhiteSpace(options.Text))
            throw new ArgumentException("Enter text before adding a text box.");
        var geometry = new[] { options.X, options.Y, options.Width, options.Height, options.X + options.Width, options.Y + options.Height };
        if (geometry.Any(v => !double.IsFinite(v) || Math.Abs(v) > 100000) || options.Width < 1 || options.Height < 1)
            throw new ArgumentException("Use finite coordinates within 100000 pixels and dimensions of at least one pixel.");
        if (!double.IsFinite(options.FontSize) || options.FontSize < 1 || options.FontSize > 500)
            throw new ArgumentException("Font size must be between 1 and 500 points.");
        foreach (var color in new[] { options.TextColor, options.FillColor, options.StrokeColor })
            if (color.Length != 7 || color[0] != '#' || color.Skip(1).Any(c => !Uri.IsHexDigit(c))) throw new ArgumentException("Colors must use #RRGGBB.");
    }

    private static XElement BuildIndependentObject(StoryObjectCreationOptions options, XNamespace ns, Func<string> nextId,
        int numericId, string name, double zOrder, double duration, double canvasWidth, double canvasHeight, double fontScale)
    {
        // options.FontSize is the size Storyline's Font Size box shows. Storyline stores the run as shown ÷ scale
        // and keeps the shown size in resize/@fontSz (measured: box 24 in a modern course is FontSize 18, fontSz 24).
        var storedFontSize = Math.Round(options.FontSize / fontScale, 6);
        string N(double value) => value.ToString("0.########", CultureInfo.InvariantCulture);
        XElement E(string name, params object[] values) => new(ns + name, values);
        XAttribute AValue(string name, object value) => new(name, value);
        var kind = options.Type switch { StoryNewObjectType.TextBox => "textBox", StoryNewObjectType.Rectangle => "rect", StoryNewObjectType.RoundedRectangle => "roundRect", _ => "oval" };
        var id = nextId();
        var textBox = options.Type == StoryNewObjectType.TextBox;
        var left = Math.Min(10, options.Width / 10); var marginTop = Math.Min(5, options.Height / 10);
        var background = E("bG", textBox ? E("noFill") : E("solidFill", E("clr", E("srgbClr", AValue("val", options.FillColor[1..])))),
            textBox ? E("noLine") : E("solidLine", E("clr", E("srgbClr", AValue("val", options.StrokeColor[1..])))),
            E("lineStyle", AValue("w", "1"), AValue("scale", "1"), AValue("cap", "flat"), AValue("join", "rnd"), AValue("dash", "sld"), AValue("cmpnd", "sng"),
                E("arrow", AValue("scale", "1"), E("begin", AValue("type", "def"), AValue("sz", "def")), E("end", AValue("type", "def"), AValue("sz", "def")))));
        var content = options.Text.Replace("\r\n", "\n").Replace('\r', '\n');
        XElement SpanStyle() => new("Style", AValue("FontFamily", options.FontFamily), AValue("FontSize", N(storedFontSize)), AValue("FontIsBold", "False"),
            AValue("FontIsItalic", "False"), AValue("ForegroundColor", options.TextColor));
        var rich = new XElement("Document", new XElement("Content", content.Split('\n').Select(line => new XElement("Block",
            new XElement("Style", AValue("Justification", textBox ? "Left" : "Center")), new XElement("Span", AValue("Text", line), SpanStyle()))))).ToString(SaveOptions.DisableFormatting);
        var node = E(kind, AValue("g", id), AValue("verG", nextId()), AValue("typeName", ""), AValue("id", numericId), AValue("name", name),
            // Observed native independent-object default: explicit location/size,
            // ordinary editable/visible object, no source/template relationship.
            AValue("state", "107271"), AValue("zOrder", N(zOrder)), AValue("editCtx", "Normal"), AValue("initState", ""),
            AValue("handCur", "false"), AValue("rot", "-1"), AValue("acc", options.IsDecorative ? "false" : "true"),
            AValue("autoFit", "none"), AValue("shdw", "false"), AValue("wrap", "true"), AValue("rtl", "false"),
            AValue("defHorzAlign", textBox ? "l" : "c"), AValue("horzAlign", textBox ? "l" : "c"), AValue("vertAlign", textBox ? "t" : "m"), AValue("textDir", "horz"),
            E("tmProps", AValue("g", nextId()), AValue("verG", nextId()), AValue("cur", "0"), AValue("min", N(duration)), AValue("visible", "true"), AValue("hideAll", "false")),
            E("tmCtxLst", AValue("version", "2"), E("txtTmCtx", AValue("g", nextId()), AValue("verG", nextId()), AValue("start", "0"), AValue("dur", N(duration)), AValue("min", "250"),
                AValue("max", "0"), AValue("hasMax", "false"), AValue("alwysShw", "false"), AValue("untilEnd", "true"), AValue("assetStart", "0"), AValue("name", ""))),
            E("animEffect"), E("childLst"), E("trigLst"), E("stateLst"), background,
            E("sldSz", AValue("w", N(canvasWidth)), AValue("h", N(canvasHeight))),
            E("loc", AValue("l", N(options.X)), AValue("t", N(options.Y)), AValue("r", N(options.X + options.Width)), AValue("b", N(options.Y + options.Height))),
            E("hLink", AValue("enabled", "false"), AValue("trigG", Guid.Empty.ToString())), E("text", new XText(rich)), E("fmtText", new XText(rich)),
            E("prstGeom", E(kind == "textBox" ? "rect" : kind, kind == "roundRect" ? new object[] { AValue("vertexSet", "false"), AValue("radius", "0.166666672") } : [])),
            E("textMargin", AValue("l", N(left)), AValue("t", N(marginTop)), AValue("r", N(left)), AValue("b", N(marginTop))),
            E("bounds", AValue("l", N(left)), AValue("t", N(marginTop)), AValue("r", N(options.Width - left)), AValue("b", N(options.Height - marginTop))),
            E("resize", AValue("fontNm", options.FontFamily), AValue("fontSz", N(options.FontSize))), E("margins", AValue("l", "0"), AValue("t", "0"), AValue("r", "0"), AValue("b", "0")),
            E("parLst"), E("plain", new XText(content)), E("hLinkLst"));
        return node;
    }
}
