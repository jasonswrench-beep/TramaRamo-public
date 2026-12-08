using System.Text;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed record StoryBlankSlideLayout(string Id, string Name, string MasterName)
{
    public string DisplayName => Name + " | " + MasterName;
    public override string ToString() => DisplayName;
}

public sealed record StoryBlankSlideOptions
{
    public string Name { get; init; } = "Untitled slide";
    public string LayoutId { get; init; } = "";
    /// <summary>Zero-based insertion index. -1 appends to the destination scene.</summary>
    public int Index { get; init; } = -1;
}

public sealed partial class StoryProject
{
    private const string ContentTypesPart = "[Content_Types].xml";
    private const string PackageRelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string PackageContentTypesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";
    private sealed record BlankLayout(StoryBlankSlideLayout Choice, Template Layout);
    private sealed record SlideCreationTarget(CourseGraph Graph, XElement? Scene, BlankLayout Layout,
        PartDocument RelationshipsPart, LexicalXml RelationshipsXml, PartDocument TypesPart, LexicalXml TypesXml);

    /// <summary>Existing content layouts with no authored objects, layers or triggers and one proven content-master owner.</summary>
    public IReadOnlyList<StoryBlankSlideLayout> GetBlankSlideLayouts() => BlankLayouts().Select(l => l.Choice).ToArray();

    private BlankLayout[] BlankLayouts(string layoutRole = "Content", string masterRole = "Content")
    {
        var storyNamespace = _story.Current(_edits).Root!.Name.Namespace;
        var layouts = _entrySizes.Keys.Where(n => n.StartsWith("story/slideLayouts/", StringComparison.Ordinal) && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !n.Contains("/_rels/", StringComparison.Ordinal))
            .Select(n => { var part = GetPart(n); return new Template(part, part.Current(_edits).Root!); }).ToArray();
        var storyRelationships = StructuralXmlFor(GetPart("story/_rels/story.xml.rels")).Document.Root!;
        var registeredMasters = new List<string>();
        foreach (var themeLink in storyRelationships.Elements().Where(e => e.Name.LocalName == "Relationship" && A(e, "Type") == "theme" && A(e, "TargetMode") is "" or "Internal"))
        {
            var themePart = RelationshipTarget("story/story.xml", A(themeLink, "Target"));
            if (!themePart.StartsWith("story/theme/", StringComparison.Ordinal) || !_entrySizes.ContainsKey(themePart)) continue;
            var theme = GetPart(themePart).Current(_edits).Root!;
            var list = Child(theme, "mstrIdLst"); var relName = themePart[..(themePart.LastIndexOf('/') + 1)] + "_rels/" + Path.GetFileName(themePart) + ".rels";
            if (theme.Name != storyNamespace + "theme" || list == null || !_entrySizes.ContainsKey(relName)) continue;
            var relRoot = GetPart(relName).Current(_edits).Root!;
            var links = relRoot.Elements().Where(e => e.Name.LocalName == "Relationship").ToArray();
            if (relRoot.Name != XName.Get("Relationships", PackageRelationshipsNamespace) || links.Any(e => A(e, "Id").Length == 0)
                || links.Select(e => A(e, "Id")).Distinct(StringComparer.Ordinal).Count() != links.Length || list.Elements().Select(e => e.Value.Trim()).Distinct(StringComparer.Ordinal).Count() != list.Elements().Count()) continue;
            foreach (var reference in list.Elements().Where(e => e.Name.LocalName == "sldId" && !e.HasElements && !e.Attributes().Any(a => !a.IsNamespaceDeclaration)))
            {
                var link = links.SingleOrDefault(e => A(e, "Id") == reference.Value.Trim());
                if (link == null || A(link, "Type") != "slideMaster" || A(link, "TargetMode") is not ("" or "Internal")) continue;
                var masterPart = RelationshipTarget(themePart, A(link, "Target"));
                if (masterPart.StartsWith("story/slideMasters/", StringComparison.Ordinal) && _entrySizes.ContainsKey(masterPart)) registeredMasters.Add(masterPart);
            }
        }
        var masters = registeredMasters.GroupBy(n => n, StringComparer.Ordinal).Where(g => g.Count() == 1).Select(g => g.Key).ToArray();
        var result = new List<BlankLayout>();
        foreach (var layout in layouts)
        {
            var root = layout.Root; var id = A(root, "internalG");
            if (root.Name != storyNamespace + "layout" || A(root, "role") != layoutRole || !Guid.TryParseExact(id, "D", out var guid) || guid == Guid.Empty
                || root.Elements().Count(e => e.Name.LocalName == "shapeLst") != 1 || Child(root, "shapeLst")!.Elements().Any()
                || root.Elements().Any(e => e.Name.LocalName is "trigLst" or "sldLayerLst" && e.Elements().Any())) continue;
            if (layouts.Count(l => new[] { A(l.Root, "internalG"), A(l.Root, "g") }.Contains(id, StringComparer.OrdinalIgnoreCase)) != 1) continue;
            var owners = new List<(string Name, string Part)>();
            foreach (var masterPart in masters)
            {
                var master = GetPart(masterPart).Current(_edits).Root!;
                if (master.Name != storyNamespace + "master" || A(master, "role") != masterRole) continue;
                var relName = masterPart[..(masterPart.LastIndexOf('/') + 1)] + "_rels/" + Path.GetFileName(masterPart) + ".rels";
                if (!_entrySizes.ContainsKey(relName)) continue;
                var relRoot = GetPart(relName).Current(_edits).Root!;
                var allLinks = relRoot.Elements().Where(e => e.Name.LocalName == "Relationship").ToArray();
                if (relRoot.Name != XName.Get("Relationships", PackageRelationshipsNamespace) || allLinks.Any(e => A(e, "Id").Length == 0)
                    || allLinks.Select(e => A(e, "Id")).Distinct(StringComparer.Ordinal).Count() != allLinks.Length) continue;
                var links = allLinks.Where(e => A(e, "Type") == "slideLayout"
                    && A(e, "TargetMode") is "" or "Internal" && RelationshipTarget(masterPart, A(e, "Target")) == layout.Part.Name).ToArray();
                if (links.Length == 1) owners.Add((A(master, "name", "Content master"), masterPart));
                else if (links.Length > 1) { owners.Add(("", "ambiguous")); owners.Add(("", "ambiguous")); }
            }
            if (owners.Count != 1 || !_layoutMasters.TryGetValue(layout.Part.Name, out var mapped) || mapped.Part.Name != owners[0].Part) continue;
            result.Add(new(new(id, A(root, "name", "Blank layout"), owners[0].Name), layout));
        }
        return result.OrderBy(l => l.Choice.Name, StringComparer.OrdinalIgnoreCase).ThenBy(l => l.Choice.MasterName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(l => l.Layout.Part.Name, StringComparer.Ordinal).ToArray();
    }

    private SlideCreationTarget PrepareSlideCreation(StoryScene? scene, bool newScene, StoryBlankSlideOptions options)
    {
        ArgumentNullException.ThrowIfNull(options); _ = SlideCreationName(options.Name); ArgumentNullException.ThrowIfNull(options.LayoutId);
        var graph = ReadCourseGraph();
        var owner = newScene ? null : OwnedCourseScene(graph, scene ?? throw new ArgumentNullException(nameof(scene)));
        if (owner != null) EnsureCourseEntryIsMapped(owner);
        var count = owner == null ? 0 : Child(owner, "sldIdLst")!.Elements().Count();
        if (options.Index < -1 || options.Index > count) throw new ArgumentOutOfRangeException(nameof(options.Index));
        if (graph.List.Name.Namespace != graph.Xml.Document.Root!.Name.Namespace || graph.Scenes.Any(e => e.Name.Namespace != graph.List.Name.Namespace))
            throw new NotSupportedException("This project's scene format does not yet support new slides.");
        var choices = BlankLayouts();
        var layout = options.LayoutId.Length == 0 ? choices.FirstOrDefault() : choices.SingleOrDefault(c => c.Choice.Id.Equals(options.LayoutId, StringComparison.OrdinalIgnoreCase));
        if (layout == null) throw new NotSupportedException("Choose an existing empty content layout. This project has no supported blank layout for the requested selection.");
        var relPart = GetPart("story/_rels/story.xml.rels"); var relXml = StructuralXmlFor(relPart);
        if (relXml.Document.Root!.Name != XName.Get("Relationships", PackageRelationshipsNamespace))
            throw new NotSupportedException("This project's package links do not yet support new slides.");
        var rels = relXml.Document.Root.Elements().Where(e => e.Name.LocalName == "Relationship").ToArray();
        if (rels.Any(e => A(e, "Id").Length == 0 || A(e, "Type").Length == 0 || A(e, "Target").Length == 0 || A(e, "TargetMode") is not ("" or "Internal" or "External"))
            || rels.Select(e => A(e, "Id")).Distinct(StringComparer.Ordinal).Count() != rels.Length)
            throw new NotSupportedException("Repair the project's ambiguous or incomplete package links before adding slides.");
        if (rels.Where(e => A(e, "TargetMode") != "External").Any(e => !_entrySizes.ContainsKey(RelationshipTarget("story/story.xml", A(e, "Target")))))
            throw new NotSupportedException("Repair missing project parts before adding slides.");
        if (!_entrySizes.ContainsKey(ContentTypesPart)) throw new NotSupportedException("This project has no content-type catalog for adding slides.");
        var typesPart = GetPart(ContentTypesPart); var types = StructuralXmlFor(typesPart);
        if (types.Document.Root!.Name != XName.Get("Types", PackageContentTypesNamespace)) throw new NotSupportedException("This project's content-type catalog is not supported for new slides.");
        var defaults = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var overrides = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in types.Document.Root.Elements())
        {
            if (entry.Name.Namespace != PackageContentTypesNamespace) continue;
            if (entry.Name.LocalName == "Default" && (A(entry, "ContentType").Length == 0 || A(entry, "Extension").Length == 0 || !defaults.Add(A(entry, "Extension"))))
                throw new NotSupportedException("The project's content-type defaults are ambiguous or incomplete.");
            if (entry.Name.LocalName == "Override")
            {
                var name = Uri.UnescapeDataString(A(entry, "PartName").TrimStart('/'));
                if (A(entry, "ContentType").Length == 0 || name.Length == 0 || !overrides.Add(name) || !_entrySizes.ContainsKey(name))
                    throw new NotSupportedException("The project's content-type entries are ambiguous or incomplete.");
            }
        }
        foreach (var part in _entrySizes.Keys.Where(n => n != ContentTypesPart && !n.EndsWith('/')))
            if (!overrides.Contains(part) && !defaults.Contains(Path.GetExtension(part).TrimStart('.')))
                throw new NotSupportedException("The project's content-type catalog does not describe every existing part.");
        return new(graph, owner, layout, relPart, relXml, typesPart, types);
    }

    private static string SlideCreationName(string name)
    {
        ArgumentNullException.ThrowIfNull(name); name = name.Trim();
        if (name.Length is < 1 or > 255 || name.Any(char.IsControl)) throw new ArgumentException("Enter a slide name of 1 to 255 characters without control characters.");
        System.Xml.XmlConvert.VerifyXmlChars(name); return name;
    }

    public bool CanCreateBlankSlide(StoryScene? scene)
    {
        if (scene == null) return false;
        try { _ = PrepareSlideCreation(scene, false, new()); return true; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException or IOException or System.Xml.XmlException) { return false; }
    }

    public bool CanCreateScene()
    {
        try { _ = PrepareSlideCreation(null, true, new()); return true; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException or IOException or System.Xml.XmlException) { return false; }
    }

    public StorySlide CreateBlankSlide(StoryScene scene, StoryBlankSlideOptions options) => CreateCourseSlide(scene, null, options).Slide;

    /// <summary>Creates a regular scene with its own new blank slide in one Undo action.</summary>
    public StoryScene CreateScene(string name, StoryBlankSlideOptions options) => CreateCourseSlide(null, CourseSceneName(name), options).Scene;

    private (StoryScene Scene, StorySlide Slide) CreateCourseSlide(StoryScene? scene, string? newSceneName, StoryBlankSlideOptions options)
    {
        var target = PrepareSlideCreation(scene, newSceneName != null, options); var name = SlideCreationName(options.Name);
        var reserved = _parts.Values.SelectMany(p => p.Current(_edits).Descendants().Attributes()).Select(a => a.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string NewId() { string id; do { id = Guid.NewGuid().ToString(); } while (!reserved.Add(id)); return id; }
        var id = NewId(); var newSceneId = newSceneName != null ? NewId() : scene!.Id;
        string partName; do { partName = "story/slides/storycanvas-" + Guid.NewGuid().ToString("N") + ".xml"; } while (_entrySizes.Keys.Contains(partName, StringComparer.OrdinalIgnoreCase));
        var relIds = target.RelationshipsXml.Document.Root!.Elements().Select(e => A(e, "Id")).ToHashSet(StringComparer.Ordinal);
        string relId; do { relId = "R" + Guid.NewGuid().ToString("N"); } while (!relIds.Add(relId));
        var ns = target.Graph.List.Name.Namespace;
        var slide = NewBlankSlideSource(ns, id, name, target.Layout.Choice.Id, NewId);
        var reference = new XElement(ns + "sldId", relId).ToString(SaveOptions.DisableFormatting);
        var storyPatches = new List<TextPatch>();
        if (newSceneName != null)
        {
            var node = NewCourseSceneNode(newSceneId, NewId(), newSceneName, ns); node.Element(ns + "sldIdLst")!.Add(new XElement(ns + "sldId", relId));
            storyPatches.Add(target.Graph.Xml.AppendChild(target.Graph.List, node.ToString(SaveOptions.DisableFormatting)));
        }
        else
        {
            var list = Child(target.Scene, "sldIdLst")!; var children = list.Elements().ToArray(); var index = options.Index == -1 ? children.Length : options.Index;
            storyPatches.Add(index == children.Length ? target.Graph.Xml.AppendChild(list, reference)
                : new TextPatch(target.Graph.Xml.Spans[target.Graph.Xml.Index(children[index])].Start, 0, reference));
        }
        XNamespace rn = PackageRelationshipsNamespace; XNamespace tn = PackageContentTypesNamespace;
        var relationship = new XElement(rn + "Relationship", new XAttribute("Type", "slide"), new XAttribute("Target", partName[6..]), new XAttribute("Id", relId));
        var contentType = new XElement(tn + "Override", new XAttribute("PartName", "/" + partName), new XAttribute("ContentType", "application/slide+xml"));
        var replacements = new Dictionary<string, byte[]>
        {
            [target.Graph.Part.Name] = target.Graph.Part.Encode(LexicalXml.Apply(target.Graph.Xml.Text, storyPatches)),
            [target.RelationshipsPart.Name] = target.RelationshipsPart.Encode(LexicalXml.Apply(target.RelationshipsXml.Text, [target.RelationshipsXml.AppendChild(target.RelationshipsXml.Document.Root, relationship.ToString(SaveOptions.DisableFormatting))])),
            [ContentTypesPart] = target.TypesPart.Encode(LexicalXml.Apply(target.TypesXml.Text, [target.TypesXml.AppendChild(target.TypesXml.Document.Root!, contentType.ToString(SaveOptions.DisableFormatting))]))
        };
        var additions = new Dictionary<string, byte[]> { [partName] = new UTF8Encoding(false, true).GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\" standalone=\"yes\"?>" + slide.ToString(SaveOptions.DisableFormatting)) };
        StoryScene? addedScene = null; StorySlide? addedSlide = null;
        RunTransaction(() =>
        {
            ApplyPackageChanges(replacements, additions, []);
            addedScene = Scenes.Single(s => s.Id == newSceneId); addedSlide = addedScene.Slides.Single(s => s.Id == id && s.PartName == partName);
        });
        return (addedScene!, addedSlide!);
    }

    private static XElement NewBlankSlideSource(XNamespace ns, string id, string name, string layoutId, Func<string> newId)
    {
        XElement E(string tag, params object[] content) => new(ns + tag, content);
        XAttribute A0(string key, object value) => new(key, value);
        var zero = Guid.Empty.ToString();
        return E("sld", A0("g", id), A0("verG", newId()), A0("timeManagerVisibilityLocked", "true"), A0("typeName", ""), A0("id", "0"), A0("state", "0"),
            A0("showMasterSp", "false"), A0("name", name), A0("role", ""), A0("resetMode", "auto"), A0("layoutG", layoutId), A0("stateG", zero), A0("showPlay", "false"),
            A0("clrScheme", "def"), A0("isDrawingThemeUpgraded", "true"), A0("assetG", zero), A0("backVis", "trans"), A0("layoutType", "Content"), A0("hideToc", "false"), A0("advMode", "user"),
            A0("linkType", "none"), A0("showInReview", "true"), A0("includeInSlideCounts", "true"), A0("zoomTransDur", "1000"), A0("useNextTrans", "true"),
            E("tmProps", A0("g", newId()), A0("verG", newId()), A0("cur", "0"), A0("min", "5000"), A0("visible", "true"), A0("hideAll", "false"), E("markers", A0("nextId", "0"))),
            E("tmCtxLst", A0("version", "1"), E("tmCtx", A0("g", newId()), A0("verG", newId()), A0("start", "0"), A0("dur", "5000"), A0("min", "5000"), A0("max", "0"),
                A0("hasMax", "false"), A0("alwysShw", "false"), A0("untilEnd", "false"), A0("assetStart", "0"), A0("name", ""))),
            E("sz", A0("w", "0"), A0("h", "0")), E("bg", E("solidFill", E("clr", E("srgbClr", A0("val", "FFFFFF")))),
                E("lineStyle", A0("w", "0"), A0("scale", "1"), A0("cap", "def"), A0("join", "def"), A0("dash", "cstm"), A0("cmpnd", "cstm"),
                    E("arrow", A0("scale", "1"), E("begin", A0("type", "def"), A0("sz", "def")), E("end", A0("type", "def"), A0("sz", "def"))))),
            E("shapeLst"), E("trigLst"), E("trans"), E("note"),
            E("szCalc", A0("mode", "scale"), A0("fillA", "tl"), A0("v", "1"), E("cropRect", A0("l", "0"), A0("t", "0"), A0("r", "0"), A0("b", "0")), E("currSz", A0("w", "0"), A0("h", "0")), E("lastSz", A0("w", "0"), A0("h", "0"))),
            E("navData", A0("default", "false"), A0("prev", "false"), A0("next", "false"), A0("prevGesture", "false"), A0("nextGesture", "false"), A0("submit", "false"), A0("menu", "true"),
                A0("res", "false"), A0("glos", "false"), A0("notes", "false"), A0("seek", "false"), A0("replay", "false"), A0("play", "false"), A0("search", "false"), A0("ltBxClse", "true")));
    }
}
