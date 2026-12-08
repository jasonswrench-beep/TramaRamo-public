using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    // Round 82: a new course is written entirely by TramaRamo. Until round 81 it was built from an embedded empty course
    // that Storyline 3.20 had saved (with Storyline's own slide masters, layouts, player settings and images). Now every
    // part below is authored here: one Content master with two empty layouts (plain, and cream background) and one Feedback master with one, TramaRamo's
    // own colours and font, and no images. Only the format's structure (element and attribute names, defaults that mean
    // "nothing set", and the fixed identifiers the format uses for built-in records) follows the .story format.

    // The format's fixed identifiers: masters and layouts all name this layoutG, and the three built-in player variables
    // have these ids in every course.
    private const string FormatLayoutG = "7f817a98-1fec-49af-97a0-9a010cd18ba4";
    private static readonly (string Id, string Name, string Path)[] BuiltInPlayerVariables =
    [
        ("67a27ec4-484f-460f-9b89-f7ec24500ec6", "Player.DisplayCaptions", "_playerVars.displayCaptions"),
        ("67a27ec4-484f-460f-9b89-f7ec24500ec7", "Player.ZoomToFit", "_playerVars.zoomToFit"),
        ("67a27ec4-484f-460f-9b89-f7ec24500ec8", "Player.AccessibleText", "_playerVars.accessibleText"),
    ];

    // TramaRamo's palette (forest, cream, sage, sand, moss) as the masters' colour scheme.
    private static readonly (string Name, string Rgb)[] TramaRamoColours =
    [
        ("dk1", "2F3B33"), ("lt1", "FFFFFF"), ("dk2", "2F3B33"), ("lt2", "F2EFE6"),
        ("accent1", "5E7A62"), ("accent2", "A3B5A0"), ("accent3", "D9C9A8"), ("accent4", "2F3B33"), ("accent5", "7F9A83"), ("accent6", "B8A27A"),
        ("hlink", "2F5E8C"), ("folHlink", "5E4A7A"),
    ];
    private const string TramaRamoFont = "Arial";

    private static Dictionary<string, byte[]> NewProjectParts(StoryNewProjectOptions options)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { FormatLayoutG, Guid.Empty.ToString() };
        foreach (var variable in BuiltInPlayerVariables) used.Add(variable.Id);
        string NewId() { string id; do { id = Guid.NewGuid().ToString(); } while (!used.Add(id)); return id; }
        var relIds = new HashSet<string>(StringComparer.Ordinal);
        string NewRel() { string id; do { id = "R" + Guid.NewGuid().ToString("N"); } while (!relIds.Add(id)); return id; }
        var zero = Guid.Empty.ToString();
        static XElement E(string tag, params object?[] content) => new(tag, content);
        static XAttribute A0(string key, object value) => new(key, value);

        var projectId = NewId(); var sceneId = NewId(); var slideId = NewId(); var bankId = NewId();
        var contentMasterInternal = NewId(); var feedbackMasterInternal = NewId();
        var contentLayoutInternal = NewId(); var creamLayoutInternal = NewId(); var feedbackLayoutInternal = NewId();
        var slideRel = NewRel(); var themeRel = NewRel(); var viewRel = NewRel(); var stylesRel = NewRel();
        var contentMasterRel = NewRel(); var feedbackMasterRel = NewRel(); var contentLayoutRel = NewRel(); var creamLayoutRel = NewRel(); var feedbackLayoutRel = NewRel();
        var corePart = "package/services/metadata/core-properties/" + Guid.NewGuid().ToString("N") + ".psmdcp";

        XElement Timing(string duration) => E("tmCtxLst", A0("version", "1"), E("tmCtx", A0("g", NewId()), A0("verG", NewId()), A0("start", "0"), A0("dur", duration),
            A0("min", duration), A0("max", "0"), A0("hasMax", "false"), A0("alwysShw", "false"), A0("untilEnd", "false"), A0("assetStart", "0"), A0("name", "")));
        XElement TimeProps() => E("tmProps", A0("g", NewId()), A0("verG", NewId()), A0("cur", "0"), A0("min", "5000"), A0("visible", "true"), A0("hideAll", "false"), E("markers", A0("nextId", "0")));
        // A background with no line, shadow, 3-D, reflection or soft edge (the format's "nothing set" values).
        static XElement Background(XElement? fill) => E("bg", fill,
            E("lineStyle", A0("w", "0"), A0("scale", "1"), A0("cap", "def"), A0("join", "def"), A0("dash", "cstm"), A0("cmpnd", "cstm"),
                E("arrow", A0("scale", "1"), E("begin", A0("type", "def"), A0("sz", "def")), E("end", A0("type", "def"), A0("sz", "def")))),
            E("shdw", A0("sz", "-3.40282347E+38"), A0("blur", "-3.40282347E+38"), A0("angle", "-3.40282347E+38"), A0("dist", "-3.40282347E+38"), E("preset", A0("val", "cstm"), A0("mode", "cstm")), E("clr")),
            E("frmt3d", A0("material", "none"), A0("lighting", "none"), A0("angle", "0"), E("bevel", A0("top", "cstm"), A0("bottom", "cstm"), E("topSz", A0("w", "0"), A0("h", "0")), E("bottomSz", A0("w", "0"), A0("h", "0"))),
                E("depth", A0("val", "0"), E("clr")), E("contour", A0("sz", "0"), E("clr", E("srgbClr", A0("val", "000000"))))),
            E("rot3d", A0("x", "0"), A0("y", "0"), A0("z", "0"), A0("pers", "0"), A0("flat", "false"), A0("dist", "0")), E("reflection", A0("type", "none")), E("softEdge", A0("type", "none"), A0("spread", "0")));
        static XElement SizeCalc() => E("szCalc", A0("mode", "scale"), A0("fillA", "tl"), A0("v", "1"), E("cropRect", A0("l", "0"), A0("t", "0"), A0("r", "0"), A0("b", "0")),
            E("currSz", A0("w", "0"), A0("h", "0")), E("lastSz", A0("w", "0"), A0("h", "0")));
        object[] Header(string name, string role, string internalId, bool showMasterShapes) =>
        [
            A0("g", NewId()), A0("verG", NewId()), A0("timeManagerVisibilityLocked", "true"), A0("typeName", ""), A0("id", "0"), A0("state", "2"),
            A0("showMasterSp", showMasterShapes ? "true" : "false"), A0("name", name), A0("role", role), A0("resetMode", "auto"), A0("layoutG", FormatLayoutG), A0("stateG", zero),
            A0("showPlay", "false"), A0("clrScheme", "def"), A0("isDrawingThemeUpgraded", "true"), A0("assetG", zero), A0("backVis", "trans"), A0("layoutType", "Content"),
            A0("hideToc", "false"), A0("internalG", internalId), A0("copyG", NewId()), A0("copyVersionG", NewId()), A0("useCnt", "0"),
        ];
        XElement Master(string name, string role, string internalId, params string[] layoutRels) => E("master", Header(name, role, internalId, false), A0("preserve", "false"),
            TimeProps(), Timing("3000"), E("sz", A0("w", "0"), A0("h", "0")), Background(E("solidFill", E("clr", E("schemeClr", A0("val", "lt1"))))),
            E("shapeLst"), E("trigLst"), E("trans", A0("dur", "PT0.5S"), E("none", A0("dur", "PT1S"))),
            E("clrLst", A0("name", "TramaRamo"), TramaRamoColours.Select(c => E(c.Name, E("srgbClr", A0("val", c.Rgb))))),
            E("note"), SizeCalc(), E("fonts", A0("name", TramaRamoFont), A0("major", TramaRamoFont), A0("minor", TramaRamoFont)), E("layoutIdLst", layoutRels.Select(rel => E("sldId", rel))));
        XElement Layout(string name, string role, string internalId, bool showMasterShapes, string? schemeFill = null) => E("layout", Header(name, role, internalId, showMasterShapes),
            TimeProps(), Timing("3000"), E("sz", A0("w", "0"), A0("h", "0")),
            Background(schemeFill == null ? null : E("solidFill", E("clr", E("schemeClr", A0("val", schemeFill))))), E("shapeLst"), E("trigLst"), E("trans", A0("dur", "PT0.5S")), E("note"), SizeCalc());

        var sceneName = options.SceneName.Trim(); var slideName = options.SlideName.Trim(); var author = options.Author.Trim(); var title = options.Title.Trim();
        var story = E("story", A0("id", projectId), A0("pG", sceneId), A0("defRadStyle", "style1"), A0("defChkStyle", "style1"), A0("renderingEngineType", "DirectWrite"),
            // New courses use modern font scaling, as Storyline 360's own new projects do (rounds 26-30).
            A0("UseNewAutofitDefaults", "false"), A0("UseNewFontScaling", "true"), A0("autofitUpgraded", "false"), A0("defaultGenerateCC", "false"),
            A0("useAlwaysOneReviewLayers", "false"), A0("useLegacyLmsTrackingDetection", "true"),
            E("varLst", BuiltInPlayerVariables.Select(v => E("var", A0("g", v.Id), A0("verG", NewId()), A0("name", v.Name), A0("dataType", "bool"), A0("val", "false"), A0("type", "builtIn"),
                A0("propPath", v.Path), A0("isRandom", "false"), A0("randomMin", "0"), A0("randomMax", "0"), A0("defaultEmptyIfZero", "false")))),
            E("mediaLst", E("mediaLst")),
            E("sceneLst", E("scene", A0("g", sceneId), A0("verG", NewId()), A0("name", sceneName), A0("desc", ""), A0("primaryId", zero), A0("sceneType", "scene"), A0("collapse", "false"),
                E("sldIdLst", E("sldId", slideRel)))),
            E("toc", A0("g", NewId()), A0("verG", NewId()), A0("projectId", projectId), E("entryLst",
                E("tocSceneEntry", A0("g", NewId()), A0("verG", NewId()), A0("refG", sceneId), A0("corG", NewId()), A0("expanded", "true"), E("entryLst",
                    E("tocSlideEntry", A0("g", NewId()), A0("verG", NewId()), A0("refG", slideId), A0("corG", NewId()), A0("expanded", "true"), E("entryLst"))))), E("deleted")),
            E("propLst", E("prop", A0("id", "15"), E("sz", A0("w", options.Width), A0("h", options.Height))), E("prop", A0("id", "18"), author), E("prop", A0("id", "23")),
                E("prop", A0("id", "24"), "1.0.0.0"), E("prop", A0("id", "38"), E("bool", A0("val", "true")))),
            E("defmgs", E("item", A0("key", "Content"), A0("value", contentMasterInternal)), E("item", A0("key", "Feedback"), A0("value", feedbackMasterInternal))),
            E("recLst", A0("selRecId", zero)),
            E("quizMgr", A0("g", NewId()), A0("verG", NewId()), A0("lmsResultSlideG", zero), A0("trackMode", "def"), A0("numView", "-1"), A0("type", "graded"), A0("showResult", "true"),
                A0("finishAction", "closeWnd"), A0("finishUrl", "http://"),
                E("bankLst", E("scene", A0("g", bankId), A0("verG", NewId()), A0("name", ""), A0("desc", "Default Question Bank"), A0("primaryId", zero), A0("sceneType", "scene"),
                    A0("collapse", "false"), A0("drawG", zero), E("sldIdLst"), E("bankProps", A0("g", NewId()), A0("verG", NewId()), A0("rand", "false"), A0("include", "-1")))),
                E("quizLst")),
            E("curCtx", A0("g", NewId()), A0("verG", NewId()), E("curLst")));
        var slide = NewBlankSlideSource(XNamespace.None, slideId, slideName, contentLayoutInternal, NewId);
        XNamespace rn = PackageRelationshipsNamespace; XNamespace tn = PackageContentTypesNamespace;
        XElement Rels(params (string Type, string Target, string Id)[] links) => new(rn + "Relationships",
            links.Select(l => new XElement(rn + "Relationship", new XAttribute("Type", l.Type), new XAttribute("Target", l.Target), new XAttribute("Id", l.Id))));

        var parts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        void Put(string part, XElement root, bool declaration = true) => parts.Add(part, new UTF8Encoding(false, true).GetBytes(
            (declaration ? "<?xml version=\"1.0\" encoding=\"utf-8\" standalone=\"yes\"?>" : "") + root.ToString(SaveOptions.DisableFormatting)));
        Put("[Content_Types].xml", new XElement(tn + "Types",
            new XElement(tn + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/story+xml")),
            new XElement(tn + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
            new XElement(tn + "Default", new XAttribute("Extension", "psmdcp"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.core-properties+xml")),
            new[] { ("/story/slides/slide.xml", "application/slide+xml"), ("/story/theme/theme.xml", "application/theme+xml"),
                ("/story/slideMasters/slideMaster.xml", "application/slideMaster+xml"), ("/story/slideMasters/slideMaster2.xml", "application/slideMaster+xml"),
                ("/story/slideLayouts/slideLayout.xml", "application/slideLayout+xml"), ("/story/slideLayouts/slideLayout2.xml", "application/slideLayout+xml"),
                ("/story/slideLayouts/slideLayout3.xml", "application/slideLayout+xml"),
                ("/docProps/app.xml", "application/extended-properties+xml"), ("/story/viewProps.xml", "application/viewProps+xml"),
                ("/story/defaultStyles.xml", "application/defaultStyles+xml"), ("/docProps/summary.xml", "application/summary+xml") }
                .Select(o => new XElement(tn + "Override", new XAttribute("PartName", o.Item1), new XAttribute("ContentType", o.Item2)))));
        Put("_rels/.rels", Rels(("main", "/story/story.xml", NewRel()), ("extended-properties", "/docProps/app.xml", NewRel()), ("metadata/summary", "/docProps/summary.xml", NewRel()),
            ("http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", "/" + corePart, NewRel())));
        Put("docProps/app.xml", E("Properties", E("Company"), E("Application", "TramaRamo"), E("AppVersion", "1.0.0.0"), E("BackupPath")), false);
        Put("docProps/summary.xml", E("summary",
            E("publish", A0("slidecount", "1"), A0("additionalstepcount", "-1"), A0("navigationcount", "1"),
                A0("startobjectpath", "_player." + ImageResourceStem(sceneId)![1..] + "." + ImageResourceStem(slideId)![1..]),
                A0("requiresplayertopbar", "false"), A0("requiresplayerbottombar", "false")),
            E("scenes", E("scene", A0("name", sceneName), A0("g", sceneId), E("slides", E("slide", A0("name", slideName), A0("g", slideId), A0("verG", slide.Attribute("verG")!.Value), A0("note", "")))),
                E("scene", A0("name", "Question Bank 1"), A0("g", bankId), E("slides")))), false);
        var now = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
        XNamespace dc = "http://purl.org/dc/elements/1.1/", dcterms = "http://purl.org/dc/terms/", xsi = "http://www.w3.org/2001/XMLSchema-instance",
            cp = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";
        Put(corePart, new XElement(cp + "coreProperties", new XAttribute(XNamespace.Xmlns + "dc", dc), new XAttribute(XNamespace.Xmlns + "dcterms", dcterms), new XAttribute(XNamespace.Xmlns + "xsi", xsi),
            new XElement(dcterms + "created", new XAttribute(xsi + "type", "dcterms:W3CDTF"), now), new XElement(dc + "creator", author), new XElement(dc + "identifier", "TramaRamo"),
            new XElement(cp + "lastModifiedBy", author), new XElement(dcterms + "modified", new XAttribute(xsi + "type", "dcterms:W3CDTF"), now),
            new XElement(cp + "revision", "1.0.0.0"), new XElement(dc + "title", title), new XElement(cp + "version", "1.0.0.0")));
        Put("story/story.xml", story);
        Put("story/_rels/story.xml.rels", Rels(("slide", "/story/slides/slide.xml", slideRel), ("theme", "/story/theme/theme.xml", themeRel),
            ("viewProps", "/story/viewProps.xml", viewRel), ("defaultStyles", "/story/defaultStyles.xml", stylesRel)));
        Put("story/slides/slide.xml", slide);
        Put("story/theme/theme.xml", E("theme", A0("g", NewId()), A0("verG", NewId()), A0("name", "TramaRamo"), A0("displayIdx", "0"), A0("appName", "TramaRamo"), A0("type", "internal"),
            A0("UseNewAutofitDefaults", "false"), A0("UseAlwaysOnReviewLayers", "false"), E("assetLst", E("mediaLst")), E("mstrIdLst", E("sldId", contentMasterRel), E("sldId", feedbackMasterRel))), false);
        Put("story/theme/_rels/theme.xml.rels", Rels(("slideMaster", "/story/slideMasters/slideMaster.xml", contentMasterRel), ("slideMaster", "/story/slideMasters/slideMaster2.xml", feedbackMasterRel)));
        Put("story/slideMasters/slideMaster.xml", Master("TramaRamo", "Content", contentMasterInternal, contentLayoutRel, creamLayoutRel), false);
        Put("story/slideMasters/_rels/slideMaster.xml.rels", Rels(("slideLayout", "/story/slideLayouts/slideLayout.xml", contentLayoutRel), ("slideLayout", "/story/slideLayouts/slideLayout3.xml", creamLayoutRel)));
        Put("story/slideMasters/slideMaster2.xml", Master("TramaRamo Feedback", "Feedback", feedbackMasterInternal, feedbackLayoutRel), false);
        Put("story/slideMasters/_rels/slideMaster2.xml.rels", Rels(("slideLayout", "/story/slideLayouts/slideLayout2.xml", feedbackLayoutRel)));
        Put("story/slideLayouts/slideLayout.xml", Layout("Blank", "Content", contentLayoutInternal, false), false);
        Put("story/slideLayouts/slideLayout2.xml", Layout("Blank", "Blank", feedbackLayoutInternal, true), false);
        // A second Content layout so Apply Layout has a choice in a new course: blank on TramaRamo cream.
        Put("story/slideLayouts/slideLayout3.xml", Layout("Blank, cream background", "Content", creamLayoutInternal, false, "lt2"), false);
        Put("story/viewProps.xml", E("viewPr", E("cSldViewPr", A0("showGrid", "false"), A0("snapToGrid", "true"), A0("snapToObjects", "true"), A0("showGuides", "false"),
            A0("showSmartGuides", "true"), A0("lockGuides", "false"), E("guideLst", E("vert", E("guide", A0("pos", "0"))), E("horz", E("guide", A0("pos", "0"))))),
            E("gridSpacing", A0("cx", "8"), A0("cy", "8"))), false);
        Put("story/defaultStyles.xml", E("defStyles"), false);
        return parts;
    }
}
