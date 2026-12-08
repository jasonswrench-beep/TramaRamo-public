using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private sealed record Template(PartDocument Part, XElement Root);
    private sealed class RenderContext
    {
        public Template? Layout;
        public Template? Master;
        public Dictionary<string, string> Colors = new(StringComparer.OrdinalIgnoreCase);
        public string MajorFont = "Arial";
        public string MinorFont = "Arial";
    }
    private readonly Dictionary<string, Template> _layouts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Template> _layoutMasters = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (XElement Shape, Template Owner)> _placeholders = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IReadOnlyList<StoryObject>> _inheritedCache = new(StringComparer.Ordinal);

    private void LoadRenderTemplates()
    {
        var layoutsByPart = new Dictionary<string, Template>(StringComparer.Ordinal);
        foreach (var name in _entrySizes.Keys.Where(n => n.StartsWith("story/slideLayouts/", StringComparison.Ordinal) && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !n.Contains("/_rels/")))
        {
            var part = GetPart(name);
            var template = new Template(part, part.Current(_edits).Root!);
            layoutsByPart[name] = template;
            foreach (var id in new[] { A(template.Root, "internalG"), A(template.Root, "g") }.Where(id => id.Length > 0)) _layouts.TryAdd(id, template);
            foreach (var shape in Child(template.Root, "shapeLst")?.Elements().Where(e => e.Name.LocalName == "ph") ?? [])
                if (A(shape, "g").Length > 0) _placeholders.TryAdd(A(shape, "g"), (shape, template));
        }
        foreach (var name in _entrySizes.Keys.Where(n => n.StartsWith("story/slideMasters/", StringComparison.Ordinal) && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !n.Contains("/_rels/")))
        {
            var part = GetPart(name);
            var template = new Template(part, part.Current(_edits).Root!);
            foreach (var target in Relationships(name).Values)
                if (layoutsByPart.ContainsKey(target)) _layoutMasters.TryAdd(target, template);
        }
    }

    private RenderContext ContextFor(XElement slide, string partName)
    {
        var context = new RenderContext();
        context.Layout = _layouts.GetValueOrDefault(A(slide, "layoutG"));
        if (context.Layout != null) context.Master = _layoutMasters.GetValueOrDefault(context.Layout.Part.Name);
        foreach (var (name, color) in new Dictionary<string, string> { ["dk1"] = "000000", ["lt1"] = "FFFFFF", ["dk2"] = "44546A", ["lt2"] = "E7E6E6", ["accent1"] = "4472C4", ["accent2"] = "ED7D31", ["accent3"] = "A5A5A5", ["accent4"] = "FFC000", ["accent5"] = "5B9BD5", ["accent6"] = "70AD47" }) context.Colors[name] = "#" + color;
        foreach (var owner in new[] { context.Master?.Root, context.Layout?.Root, slide }.Where(e => e != null))
        {
            foreach (var color in Child(owner, "clrLst")?.Elements() ?? [])
            {
                var rgb = Child(color, "srgbClr");
                // Security review M1: a theme colour is kept only as 6 or 8 hex digits, like a direct colour.
                if (rgb != null && A(rgb, "val") is { Length: 6 or 8 } value && value.All(Uri.IsHexDigit)) context.Colors[color.Name.LocalName] = "#" + value.ToUpperInvariant();
            }
            var fonts = Child(owner, "fonts");
            if (A(fonts, "major").Length > 0) context.MajorFont = A(fonts, "major");
            if (A(fonts, "minor").Length > 0) context.MinorFont = A(fonts, "minor");
        }
        return context;
    }

    private void ApplySlideAppearance(StorySlide slide, XElement root, RenderContext context)
    {
        foreach (var (owner, ownerPart) in new[] { (root, slide.PartName), (context.Layout?.Root, context.Layout?.Part.Name), (context.Master?.Root, context.Master?.Part.Name) }.Where(item => item.Item1 != null))
        {
            var bg = Child(owner, "bg");
            var color = FillColor(bg, context);
            var image = ResolveObjectImage(bg, ownerPart ?? slide.PartName);
            if (color != null || image != null)
            {
                slide.BackgroundColor = color ?? "#FFFFFF";
                slide.BackgroundImagePartName = image;
                break;
            }
        }
        var inherited = new List<StoryObject>();
        // Layout graphics are distinct from placeholders. showMasterSp controls
        // master decorations; layout graphics still appear in the stored course.
        if (A(root, "showMasterSp").Equals("true", StringComparison.OrdinalIgnoreCase) && context.Master != null)
            inherited.AddRange(InheritedObjects(context.Master, context));
        if (context.Layout != null) inherited.AddRange(InheritedObjects(context.Layout, context));
        slide.InheritedObjects = inherited;
    }

    private static void ApplyLayerAppearance(StoryLayer layer, XElement source)
    {
        // Explicitly hiding inherited/base-layer objects is independent of
        // selecting this layer in the editor and of its timeline visibility.
        layer.HideBaseObjects = A(source, "hideAllInheritable").Equals("true", StringComparison.OrdinalIgnoreCase);
        var duration = Number(Child(source, "tmProps"), "min", 5000);
        layer.MinimumTimelineMilliseconds = double.IsFinite(duration) && duration is >= 1 and <= 86400000 ? duration : 5000;
    }

    private IReadOnlyList<StoryObject> InheritedObjects(Template template, RenderContext context)
    {
        if (_inheritedCache.TryGetValue(template.Part.Name, out var cached)) return cached;
        var shapes = Objects(template.Part, template.Root, "", context, inherited: true).Where(o => o.Kind != "ph").ToList();
        _inheritedCache[template.Part.Name] = shapes;
        return shapes;
    }

    private (XElement? Layout, XElement? Master, double Scale) PlaceholderStyles(XElement element, RenderContext context)
    {
        var ph = Child(element, "ph");
        if (ph == null) return (null, null, 1);
        var reference = A(ph, "g");
        var layoutShape = Child(context.Layout?.Root, "shapeLst")?.Elements().FirstOrDefault(e => A(e, "g") == reference && reference.Length > 0);
        if (layoutShape == null && _placeholders.TryGetValue(reference, out var global)) layoutShape = global.Shape;
        var type = A(ph, "type", A(Child(layoutShape, "ph"), "type"));
        var masterShape = Child(context.Master?.Root, "shapeLst")?.Elements().FirstOrDefault(e => A(Child(e, "ph"), "type") == type && type.Length > 0);
        var source = layoutShape ?? masterShape;
        var width = Number(Child(source, "sldSz"), "w", CanvasWidth);
        return (layoutShape, masterShape, width > 0 ? CanvasWidth / width : 1);
    }

    private void PopulateObjectAppearance(StoryObject model, XElement element, RenderContext context)
    {
        var (layout, master, inheritedScale) = PlaceholderStyles(element, context);
        var bg = Child(element, "bG") ?? Child(layout, "bG") ?? Child(master, "bG");
        model.FillColor = FillColor(bg, context);
        model.StrokeColor = Child(bg, "noLine") != null ? null : ResolveColor(Child(Child(bg, "solidLine"), "clr"), context);
        model.StrokeWidth = model.StrokeColor == null ? 0 : Math.Clamp(Number(Child(bg, "lineStyle"), "w", 1), 0, 100);
        var gradient = Child(bg, "gradFill");
        model.GradientStops = Child(gradient, "stops")?.Elements().Select(stop => new StoryGradientStop(Math.Clamp(Number(stop, "pos", 0) / 100, 0, 1), ResolveColor(Child(stop, "clr"), context) ?? "#00000000")).ToList() ?? [];
        model.GradientAngle = Number(gradient, "angle", 0);
        var rotation = Number(element, "rot", -1);
        model.Rotation = rotation == -1 ? 0 : rotation % 360;
        model.Geometry = Child(element, "prstGeom")?.Elements().FirstOrDefault()?.Name.LocalName ?? (model.Kind is "oval" or "ellipse" ? "ellipse" : model.Kind is "roundRect" or "line" ? model.Kind : "rect");
        if (model.Kind == "btn" && model.Geometry == "button" && A(element, "style").StartsWith("pill", StringComparison.OrdinalIgnoreCase)) model.Geometry = "pill";
        model.IsVisible = !A(element, "initState").Equals("Hidden", StringComparison.OrdinalIgnoreCase) && !A(Child(element, "tmProps"), "visible", "true").Equals("false", StringComparison.OrdinalIgnoreCase);
        model.InitialState = A(element, "initState").Length == 0 ? "Normal" : A(element, "initState");
        model.IsVisibleInEditor = model.IsVisible || model.InitialState == "Hidden" && !model.IsInherited && model.CanEditBounds
            && model.Kind is ("shape" or "textBox" or "rect" or "roundRect" or "oval" or "ellipse" or "line" or "pic" or "picture" or "image")
            && A(element, "editCtx") is ("" or "Normal") && A(element, "parentG").Length == 0
            && Child(element, "stateLst") is { HasElements: false } && Child(element, "childLst") is { HasElements: false }
            && !A(Child(element, "tmProps"), "visible", "true").Equals("false", StringComparison.OrdinalIgnoreCase);
        model.ImagePartName = ResolveObjectImage(element, model.PartName);
        var margin = Child(element, "textMargin");
        var fallbackMargin = Child(layout, "textMargin") ?? Child(master, "textMargin");
        double Margin(string edge) { var value = Number(margin, edge, -1); return Math.Max(0, value >= 0 ? value : Number(fallbackMargin, edge, 0) * inheritedScale); }
        model.MarginLeft = Margin("l"); model.MarginTop = Margin("t"); model.MarginRight = Margin("r"); model.MarginBottom = Margin("b");
        var vertical = A(element, "vertAlign", "not");
        if (vertical is "not" or "") vertical = A(layout, "vertAlign", A(master, "vertAlign", "t"));
        model.VerticalAlignment = vertical switch { "m" or "ctr" or "center" => "center", "b" => "bottom", _ => "top" };
        var fitting = new[] { element, layout, master }.Select(owner => A(owner, "autoFit"))
            .FirstOrDefault(value => value is "none" or "resize" or "shrink");
        model.TextFitMode = fitting ?? "none";
        var wrap = new[] { element, layout, master }.Select(owner => A(owner, "wrap"))
            .FirstOrDefault(value => value is "true" or "false");
        model.WordWrap = wrap != "false";
        PopulateText(model, element, layout, master, inheritedScale, context);
        if (model.Kind == "btn" && (model.IsVisible || model.InitialState == "Hidden"))
        {
            var initial = model.InitialState == "Hidden" ? "Normal" : A(element, "initState");
            if (initial.Length == 0) initial = "Normal";
            var states = Child(element, "stateLst")?.Elements().ToArray() ?? [];
            (IReadOnlyList<StoryObject> Visuals, StoryStateText? Text, StoryStateAppearance Appearance)? Preview(XElement state)
            {
                var rootId = A(state, "defG");
                // A state preview is anchored by an explicit local root. Never
                // substitute another state or infer artwork by list order.
                var roots = Child(state, "shapeLst")?.Elements().Where(shape => A(shape, "g") == rootId).ToArray() ?? [];
                if (rootId.Length == 0 || roots.Length != 1) return null;
                var sourceRoot = roots[0];
                var visuals = Objects(GetPart(model.PartName), state!, model.LayerId, context).ToArray();
                var root = visuals.SingleOrDefault(visual => visual.Id == rootId);
                var text = root is { IsEditableText: true, CanEditFullText: true }
                    ? new StoryStateText(root.Text, root.TextRuns, root.CanEditFullText, root.CanFormatText) : null;
                var appearance = TryClosedStateSolidFill(sourceRoot, out var authoredFill)
                    ? new StoryStateAppearance("#" + authoredFill, true) : new StoryStateAppearance(root?.FillColor, false);
                foreach (var visual in visuals)
                {
                    visual.IsInherited = true;
                    visual.IsEditableText = false;
                    visual.CanEditBounds = false;
                }
                return (visuals, text, appearance);
            }
            var selected = states.FirstOrDefault(candidate => A(candidate, "name").Equals(initial, StringComparison.OrdinalIgnoreCase));
            (IReadOnlyList<StoryObject> Visuals, StoryStateText? Text, StoryStateAppearance Appearance)? selectedPreview = selected == null ? null : Preview(selected);
            if (selectedPreview.HasValue)
            {
                var selectedProjection = selectedPreview.Value;
                model.StateVisuals = selectedProjection.Visuals;
                if (selectedProjection.Visuals.Count > 0) model.IsEditableText = false;
            }
            // Bound preview expansion so corrupt or adversarial state graphs
            // cannot multiply rendering work. The current state above remains
            // available even when the all-state preview contract is guarded.
            if (states.Length is > 0 and <= 32 && states.Sum(state => Child(state, "shapeLst")?.Elements().Count() ?? 0) <= 256)
            {
                var previews = new Dictionary<string, IReadOnlyList<StoryObject>>(StringComparer.OrdinalIgnoreCase);
                var texts = new Dictionary<string, StoryStateText>(StringComparer.OrdinalIgnoreCase);
                var appearances = new Dictionary<string, StoryStateAppearance>(StringComparer.OrdinalIgnoreCase);
                foreach (var state in states)
                {
                    var name = A(state, "name");
                    if (name.Length == 0 || previews.ContainsKey(name) || state.Descendants().Any(e => e.Name.LocalName == "stateLst" && e.HasElements)) { previews.Clear(); break; }
                    var visuals = ReferenceEquals(state, selected) ? selectedPreview : Preview(state);
                    if (visuals == null) { previews.Clear(); break; }
                    previews.Add(name, visuals.Value.Visuals);
                    if (visuals.Value.Text is StoryStateText text) texts.Add(name, text);
                    appearances.Add(name, visuals.Value.Appearance);
                }
                model.StatePreviews = previews;
                if (previews.Count == states.Length) { model.StateTexts = texts; model.StateAppearances = appearances; }
            }
        }
        PopulateQuizAppearance(model, element, context);
        if (!model.IsVisible && model.InitialState == "Hidden" && model.StateVisuals.Count > 0 && !model.IsInherited
            && model.Kind is ("btn" or "radio" or "checkBox" or "checkbox" or "check")
            && A(element, "editCtx") is ("" or "Normal") && A(element, "parentG").Length == 0
            && !A(Child(element, "tmProps"), "visible", "true").Equals("false", StringComparison.OrdinalIgnoreCase))
            model.IsVisibleInEditor = true;
        PopulateTextOwnership(model, element, context);
        if (model.IsInherited) { model.CanEditBounds = false; model.IsEditableText = false; }
    }

    private void PopulateText(StoryObject model, XElement element, XElement? layout, XElement? master, double inheritedScale, RenderContext context)
    {
        var textElement = Child(element, "text");
        var plainElement = Child(element, "plain");
        var value = textElement?.Value ?? "";
        var runs = new List<StoryTextRun>();
        var paragraphs = new List<StoryParagraph>();
        var rich = RichDocument(value);
        var formatted = RichDocument(Child(element, "fmtText")?.Value ?? "");
        // fmtText contains resolved appearance in some projects. It must never
        // supply authored content or change run indices. Use its styles only
        // when the entire block/span topology and text match the current text.
        if (!RichDocumentsMatch(rich, formatted)) formatted = null;
        var layoutRich = RichDocument(Child(layout, "text")?.Value ?? "");
        var masterRich = RichDocument(Child(master, "text")?.Value ?? "");
        var fallbackBlock = layoutRich?.Descendants().FirstOrDefault(e => e.Name.LocalName is "Block" or "Paragraph");
        var masterBlock = masterRich?.Descendants().FirstOrDefault(e => e.Name.LocalName is "Block" or "Paragraph");
        var layoutSpanStyle = Child(fallbackBlock?.Descendants().FirstOrDefault(e => e.Name.LocalName == "Span"), "Style");
        var masterSpanStyle = Child(masterBlock?.Descendants().FirstOrDefault(e => e.Name.LocalName == "Span"), "Style");
        string? ObjectStyle(string name)
        {
            var defaults = Child(element, "defaults");
            var resize = Child(element, "resize");
            var buttonBackground = model.Kind == "btn" ? Child(element, "bG") : null;
            var buttonFont = Child(buttonBackground, "defaultFont");
            if (name == "FontFamily")
            {
                var family = A(defaults, "font", A(resize, "fontNm"));
                return family.Length > 0 ? family : buttonBackground != null ? context.MinorFont : null;
            }
            if (name == "FontSize")
            {
                var size = Number(defaults, "sz", 0);
                // resize fontSz holds the shown size (Storyline's native pattern), so convert it back to stored units.
                if (size <= 0) { var shown = Number(resize, "fontSz", 0); size = shown > 0 ? shown / FontScale : 0; }
                return size > 0 ? size.ToString(CultureInfo.InvariantCulture) : null;
            }
            if (name == "ForegroundColor") return ResolveColor(Child(defaults, "foreClr"), context) ?? ResolveColor(Child(buttonBackground, "foreClr"), context);
            if (name == "FontIsBold" && A(buttonFont, "style").Contains("Bold", StringComparison.OrdinalIgnoreCase)) return "True";
            if (name == "FontIsItalic" && A(buttonFont, "style").Contains("Italic", StringComparison.OrdinalIgnoreCase)) return "True";
            return null;
        }
        string SpanValue(XElement? local, string name, string fallback) => local?.Attribute(name)?.Value ?? layoutSpanStyle?.Attribute(name)?.Value ?? ObjectStyle(name) ?? masterSpanStyle?.Attribute(name)?.Value ?? fallback;
        StoryTextRun Run(string text, XElement? style, int paragraphIndex)
        {
            var fontName = SpanValue(style, "FontFamily", "Arial");
            if (fontName.StartsWith('+')) fontName = fontName.Contains("major", StringComparison.OrdinalIgnoreCase) ? context.MajorFont : context.MinorFont;
            var rawSize = SpanValue(style, "FontSize", "20");
            var size = double.TryParse(rawSize, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) && double.IsFinite(parsed) ? parsed : 20;
            if (style?.Attribute("FontSize") == null && (layoutSpanStyle?.Attribute("FontSize") != null || ObjectStyle("FontSize") == null && masterSpanStyle?.Attribute("FontSize") != null)) size *= inheritedScale;
            size = Math.Round(size * FontScale, 4); // report the size Storyline's Font Size box shows
            var run = new StoryTextRun { Index = runs.Count, Text = text, FontFamily = fontName, FontSize = Math.Clamp(size, 1, 500), Bold = SpanValue(style, "FontIsBold", "False").Equals("True", StringComparison.OrdinalIgnoreCase), Italic = SpanValue(style, "FontIsItalic", "False").Equals("True", StringComparison.OrdinalIgnoreCase), Underline = SpanValue(style, "FontIsUnderline", "False").Equals("True", StringComparison.OrdinalIgnoreCase), Strikeout = SpanValue(style, "FontIsStrikeout", "False").Equals("True", StringComparison.OrdinalIgnoreCase), Elevation = SpanValue(style, "Elevation", "Normal"), Color = ParseColorString(SpanValue(style, "ForegroundColor", "#000000"), context), ParagraphIndex = paragraphIndex };
            runs.Add(run);
            return run;
        }
        if (rich != null)
        {
            var blocks = RichBlocks(rich);
            var formattedBlocks = RichBlocks(formatted);
            for (var blockIndex = 0; blockIndex < blocks.Length; blockIndex++)
            {
                var block = blocks[blockIndex];
                var formattedBlock = formattedBlocks.ElementAtOrDefault(blockIndex);
                var style = MergeTextStyle(Child(block, "Style"), Child(formattedBlock, "Style"));
                var defaultStyle = Child(fallbackBlock, "Style");
                var masterStyle = Child(masterBlock, "Style");
                string Value(string name, string fallback) => A(style, name, A(defaultStyle, name, A(masterStyle, name, fallback)));
                double Spacing(string name) => double.TryParse(Value(name, "0"), NumberStyles.Float, CultureInfo.InvariantCulture, out var spacing) && double.IsFinite(spacing) ? Math.Clamp(spacing, 0, 1000) : 0;
                var formattedSpans = formattedBlock?.Descendants().Where(e => e.Name.LocalName == "Span").ToArray() ?? [];
                var paragraphRuns = block.Descendants().Where(e => e.Name.LocalName == "Span").Select((span, spanIndex) => Run(A(span, "Text"), MergeTextStyle(Child(span, "Style"), Child(formattedSpans.ElementAtOrDefault(spanIndex), "Style")), paragraphs.Count)).ToList();
                var list = Child(style, "ListStyle") ?? Child(defaultStyle, "ListStyle") ?? Child(masterStyle, "ListStyle");
                var listType = A(list, "ListType", "None");
                var alignment = model.Kind == "btn" ? A(element, "horzAlign", A(element, "defHorzAlign")) switch { "c" => "Center", "r" => "Right", _ => "Left" } : "Left";
                paragraphs.Add(new StoryParagraph { Runs = paragraphRuns, Alignment = Value("Justification", alignment), SpaceBefore = Spacing("SpacingBefore"), SpaceAfter = Spacing("SpacingAfter"), BulletText = listType.Equals("None", StringComparison.OrdinalIgnoreCase) ? "" : listType.Contains("Number", StringComparison.OrdinalIgnoreCase) ? (paragraphs.Count + 1) + ". " : A(list, "BulletChar", "\u2022") + " " });
            }
            model.IsEditableText = !textElement!.IsEmpty && runs.Count > 0 && (plainElement == null || !plainElement.IsEmpty && TryPlainReplacement(plainElement.Value, runs.Select(r => r.Text).ToList(), -1, "", out _));
        }
        else if (textElement != null && !textElement.IsEmpty && !value.TrimStart().StartsWith("<Document", StringComparison.Ordinal))
        {
            var run = Run(value, null, 0);
            paragraphs.Add(new StoryParagraph { Runs = [run] });
            model.IsEditableText = plainElement == null || !plainElement.IsEmpty && plainElement.Value == value;
        }
        model.TextRuns = runs;
        model.Paragraphs = paragraphs;
        model.Text = plainElement?.Value ?? (paragraphs.Count > 0 ? string.Join("\n", paragraphs.Select(p => string.Concat(p.Runs.Select(r => r.Text)))) : value);
    }

    private static XDocument? RichDocument(string value)
    {
        if (!value.TrimStart().StartsWith('<')) return null;
        try { var parsed = LexicalXml.Parse(value); return parsed.Root?.Name.LocalName == "Document" ? parsed : null; }
        catch (Exception error) when (error is XmlException or InvalidDataException or ArgumentException) { return null; }
    }

    private static XElement[] RichBlocks(XDocument? document)
    {
        if (document?.Root == null) return [];
        var blocks = document.Descendants().Where(e => e.Name.LocalName is "Block" or "Paragraph")
            .Where(e => !e.Ancestors().Any(a => a.Name.LocalName is "Block" or "Paragraph")).ToArray();
        return blocks.Length > 0 ? blocks : [document.Root];
    }

    private static bool RichDocumentsMatch(XDocument? authored, XDocument? formatted)
    {
        if (authored == null || formatted == null) return false;
        var left = RichBlocks(authored); var right = RichBlocks(formatted);
        if (left.Length != right.Length) return false;
        return left.Zip(right).All(pair => pair.First.Descendants().Where(e => e.Name.LocalName == "Span").Select(e => A(e, "Text"))
            .SequenceEqual(pair.Second.Descendants().Where(e => e.Name.LocalName == "Span").Select(e => A(e, "Text")), StringComparer.Ordinal));
    }

    private static XElement? MergeTextStyle(XElement? authored, XElement? formatted)
    {
        if (formatted == null) return authored;
        var merged = authored == null ? new XElement("Style") : new XElement(authored);
        foreach (var attribute in formatted.Attributes()) merged.SetAttributeValue(attribute.Name, attribute.Value);
        // Paragraph list styles are nested rather than attributes.
        if (Child(formatted, "ListStyle") is XElement list)
        {
            Child(merged, "ListStyle")?.Remove();
            merged.Add(new XElement(list));
        }
        return merged;
    }

    private void ScaleInherited(StoryObject model, XElement source)
    {
        var size = Child(source, "sldSz");
        var width = Number(size, "w", CanvasWidth); var height = Number(size, "h", CanvasHeight);
        var sx = width > 0 ? CanvasWidth / width : 1; var sy = height > 0 ? CanvasHeight / height : 1;
        model.X *= sx; model.Y *= sy; model.Width *= sx; model.Height *= sy;
        model.MarginLeft *= sx; model.MarginRight *= sx; model.MarginTop *= sy; model.MarginBottom *= sy;
        foreach (var run in model.TextRuns) run.FontSize *= sy;
    }

    private string? ResolveObjectImage(XElement? element, string partName)
    {
        if (element == null) return null;
        foreach (var name in element.Name.LocalName is "video" or "actSubFrm" ? new[] { "thumbG", "assetG" } : new[] { "assetG", "thumbG" })
        {
            var asset = A(element, name);
            if (ImageAssetReference(asset, partName) is string image) return image;
        }
        foreach (var fill in element.Elements().Where(e => e.Name.LocalName is "picFill" or "blipFill"))
            foreach (var attr in fill.DescendantsAndSelf().Attributes()) if (ImageAssetReference(attr.Value, partName) is string image) return image;
        var rels = Relationships(partName);
        return element.DescendantsAndSelf().Attributes().Select(a => rels.GetValueOrDefault(a.Value)).Concat(element.DescendantsAndSelf().Where(e => !e.HasElements).Select(e => rels.GetValueOrDefault(e.Value.Trim()))).FirstOrDefault(name => name != null && IsImage(name));
    }

    private static string? FillColor(XElement? bg, RenderContext context)
    {
        if (bg == null || Child(bg, "noFill") != null) return null;
        return ResolveColor(Child(Child(bg, "solidFill"), "clr"), context);
    }
    private static string? ResolveColor(XElement? color, RenderContext context)
    {
        if (color == null) return null;
        var rgb = Child(color, "srgbClr"); var scheme = Child(color, "schemeClr");
        if (rgb == null && scheme == null) return null;
        var resolved = rgb != null ? ParseColorString("#" + A(rgb, "val"), context) : ParseColorString(A(scheme, "val"), context);
        var channels = resolved.TrimStart('#');
        if (channels.Length == 8) channels = channels[2..];
        if (channels.Length != 6 || !channels.All(Uri.IsHexDigit)) return null;
        var r = int.Parse(channels[..2], NumberStyles.HexNumber); var g = int.Parse(channels[2..4], NumberStyles.HexNumber); var b = int.Parse(channels[4..6], NumberStyles.HexNumber);
        var luminance = Number(Child(color, "lumMod"), "val", 100000) / 100000;
        var offset = Number(Child(color, "lumOff"), "val", 0) / 100000;
        int Transform(int channel) => (int)Math.Clamp(Math.Round(channel * luminance + 255 * offset), 0, 255);
        var alpha = (int)Math.Clamp(Math.Round(Number(Child(color, "alpha"), "val", 100000) / 100000 * 255), 0, 255);
        return $"#{alpha:X2}{Transform(r):X2}{Transform(g):X2}{Transform(b):X2}";
    }
    private static string ParseColorString(string value, RenderContext context)
    {
        var token = value.Split(',')[0].Trim();
        if (token.StartsWith('#'))
        {
            var hex = token[1..];
            if ((hex.Length is 6 or 8) && hex.All(Uri.IsHexDigit)) return "#" + hex.ToUpperInvariant();
        }
        return context.Colors.GetValueOrDefault(token, "#000000");
    }
}
