using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using TramaRamo.Core;

// Expected references come directly from independent package XML, not Core's model or helpers.
var paths = args.Length > 0 ? args : new[]
{
    CorpusPaths.Resolve(@"{cmm125-2017}\M2\Module 2 Storyline.story"),
    CorpusPaths.Resolve(@"{cmm125-2017}\M1\Sample Quiz Module 1.story"),
    CorpusPaths.Resolve(@"{cmm125-2017}\M6\Sample Quiz Module 6.story"),
    CorpusPaths.Resolve(@"{cmm125-2017}\Graphics\Games\SL360-JEOPARDY.story"),
    CorpusPaths.Resolve(@"{cmm125-2017}\Graphics\Games\e-learning-battleship-game.story")
};
var reports = new List<object>();
var assertions = 0;
void Check(bool value, string message) { assertions++; if (!value) throw new Exception(message); }
static string Attr(XElement? element, string key) => element?.Attribute(key)?.Value ?? "";
static XElement? Child(XElement element, string key) => element.Elements().FirstOrDefault(e => e.Name.LocalName == key);
foreach (var path in paths)
{
    var before = SHA256.HashData(File.ReadAllBytes(path));
    var project = StoryProject.Open(path);
    var links = project.NavigationLinks;
    using var archive = ZipFile.OpenRead(path);
    var slideRoots = archive.Entries.Where(e => e.FullName.StartsWith("story/slides/") && e.FullName.EndsWith(".xml") && !e.FullName.Contains("/_rels/"))
        .Select(e => { using var stream = e.Open(); return XDocument.Load(stream).Root!; }).ToList();
    var ids = slideRoots.Select(r => Attr(r, "g")).ToHashSet(StringComparer.OrdinalIgnoreCase);
    var expected = slideRoots.SelectMany(r => r.Descendants().Where(e => e.Name.LocalName is "trig" or "elseTrigger")
        .Select(t => (Root: r, Trigger: t, Data: Child(t, "data"))))
        .Where(t => Attr(t.Data, "action") is "jumpToSlide" or "jumpToScene").ToList();
    Check(expected.Count == links.Count, "Missing/extra navigation actions in " + path);
    var positions = new Dictionary<string, int>();
    foreach (var e in expected)
    {
        var sourceId = Attr(e.Root, "g");
        var position = positions.GetValueOrDefault(sourceId);
        var matches = links.Where(l => l.SourceSlideId == sourceId).ToList();
        Check(position < matches.Count, "Source trigger missing");
        var link = matches[position];
        positions[sourceId] = position + 1;
        Check(link.TriggerId == Attr(e.Trigger, "g"), "Trigger identity/order not preserved");
        Check(link.Event == Attr(e.Data, "event"), "Trigger event changed");
        var isElse = e.Trigger.Name.LocalName == "elseTrigger";
        var parentTrigger = isElse ? e.Trigger.Ancestors().FirstOrDefault(a => a.Name.LocalName is "trig" or "elseTrigger") : null;
        Check(link.HasConditions == (isElse || (Child(e.Trigger, "condLst")?.Elements().Any() ?? false)), "Conditional/else status changed");
        Check(link.IsElseBranch == isElse && link.ParentTriggerId == Attr(parentTrigger, "g"), "Else parent relationship lost");
        var layer = e.Trigger.Ancestors().FirstOrDefault(a => a.Name.LocalName is "sldLayer" or "feedBackLayer");
        var owner = e.Trigger.Ancestors().FirstOrDefault(a => a.Parent?.Name.LocalName == "shapeLst");
        Check(link.LayerId == Attr(layer, "g") && link.ObjectId == Attr(owner, "g"), "Route layer/object ownership changed");
        Check(link.SourceObjectName == Attr(owner, "name") && link.SourceLayerName == Attr(layer, "name"), "Source object/layer names changed");
        if (!link.HasConditions) Check(link.ConditionSummary == "", "Unconditional action acquired a condition summary");
        if (isElse) Check(link.Summary.Contains("Else of trigger " + Attr(parentTrigger, "g"), StringComparison.Ordinal), "Else relationship not visible in summary");
        Check(link.IsEnabled == !string.Equals(Attr(e.Data, "enabled"), "false", StringComparison.OrdinalIgnoreCase), "Enabled status changed");
        var subtype = Attr(e.Data, "actSubType");
        var slideReference = Attr(Child(e.Data!, "slide"), "jumpG");
        var sceneReference = Attr(Child(e.Data!, "scene"), "jumpG");
        if (Attr(e.Data, "action") == "jumpToScene" || subtype == "spec" && slideReference.Length == 0 && sceneReference.Length > 0)
        {
            Check(link.TargetReference == sceneReference, "Raw scene GUID lost");
            Check(link.Kind == "Scene" && link.TargetSlideId == null && !link.IsTargetInferred, "Scene jump invented an entry slide");
        }
        else if (Attr(e.Data, "action") == "jumpToSlide" && subtype == "spec")
        {
            var reference = Attr(Child(e.Data!, "slide"), "jumpG");
            Check(link.TargetReference == reference, "Raw jump GUID lost");
            Check(link.TargetSlideId == (ids.Contains(reference) ? reference : null), "Exact jump target changed");
            Check(!link.IsTargetInferred && link.Kind == "Slide", "Explicit jump mislabeled");
        }
        else if (subtype == "prev") Check(link.TargetSlideId == null && link.Kind == "Previous", "History-dependent previous invented fixed target");
        else if (subtype == "next") Check(link.IsTargetInferred && link.Kind == "Next", "Relative next target presented as exact");
    }
    Check(!project.IsDirty, "Navigation inspection changed edit state");
    Check(before.SequenceEqual(SHA256.HashData(File.ReadAllBytes(path))), "Original project changed");
    if (links.Any(l => l.TriggerId == "409009af-acea-4adc-9b45-74a412c80ae8"))
    {
        var condition = links.Single(l => l.TriggerId == "807c37e6-a395-4b7b-9ba7-5d2d3d7d82af" && l.SourceSlideId == "0ed3b389-55ea-4953-9950-3f9c68af5f7d");
        var otherwise = links.Single(l => l.TriggerId == "409009af-acea-4adc-9b45-74a412c80ae8");
        Check(condition.ConditionSummary == "Scenario2BestChoice == 5", "Actual Call Center numeric condition not described faithfully");
        Check(otherwise.ConditionSummary == "Otherwise (parent condition: Scenario2BestChoice == 5)", "Actual Call Center else condition not described faithfully");
        Check(condition.SourceObjectName == otherwise.SourceObjectName && condition.SourceLayerName == otherwise.SourceLayerName, "Actual true/else ownership names differ");
    }
    reports.Add(new { file = Path.GetFileName(path), scenesTotal = project.Scenes.Count, regularScenes = project.Scenes.Count(s => !s.IsQuestionBank),
        questionBanks = project.Scenes.Count(s => s.IsQuestionBank), slides = project.Slides.Count, layers = project.Slides.Sum(s => s.Layers.Count),
        variables = project.Variables.Count, media = project.Media.Count,
        objectStates = project.Slides.SelectMany(s => s.Objects.Concat(s.Layers.SelectMany(l => l.Objects))).Sum(o => o.StateNames.Count), navigationTriggers = links.Count,
        exact = links.Count(l => l.Kind == "Slide" && l.TargetSlideId != null), inferredNext = links.Count(l => l.Kind == "Next"),
        historyPrevious = links.Count(l => l.Kind == "Previous"), conditional = links.Count(l => l.HasConditions),
        sceneRoutes = links.Count(l => l.Kind == "Scene"), unresolvedSceneReferences = links.Count(l => l.Kind == "Scene" && !project.Scenes.Any(s => s.Id == l.TargetReference)),
        elseBranches = links.Count(l => l.IsElseBranch),
        unresolvedSpecific = links.Count(l => l.Kind == "Slide" && l.TargetSlideId == null) });
}

// Independent fixture covers resolved scene identity without assuming its entry slide,
// conditional scene actions, dual references, and the existing explicit slide behavior.
var fixturePath = Path.Combine(Path.GetTempPath(), "StoryCanvas-navigation-" + Guid.NewGuid().ToString("N") + ".story");
try
{
    using (var zip = ZipFile.Open(fixturePath, ZipArchiveMode.Create))
    {
        void Add(string name, string value) { using var writer = new StreamWriter(zip.CreateEntry(name).Open()); writer.Write(value); }
        XElement Trigger(string id, string slideRef, string sceneRef, bool conditional, string action = "jumpToSlide") =>
            new("trig", new XAttribute("g", id), new XAttribute("type", "user"),
                new XElement("data", new XAttribute("action", action), new XAttribute("actSubType", "spec"), new XAttribute("event", "OnClick"), new XAttribute("enabled", "true"),
                    new XElement("slide", slideRef.Length > 0 ? new XAttribute("jumpG", slideRef) : null),
                    new XElement("scene", sceneRef.Length > 0 ? new XAttribute("jumpG", sceneRef) : null)),
                new XElement("condLst", conditional ? new XElement("cond", new XAttribute("value", "true")) : null));
        const string numId = "11111111-1111-4111-8111-111111111111";
        const string textId = "22222222-2222-4222-8222-222222222222";
        const string boolId = "33333333-3333-4333-8333-333333333333";
        var story = XElement.Parse("<story pG='source-scene'><sceneLst><scene g='source-scene' name='Source'><sldIdLst><sldId>sourceRel</sldId></sldIdLst></scene><scene g='target-scene' name='Known target' primaryId='other-target'><sldIdLst><sldId>targetRel</sldId><sldId>otherRel</sldId></sldIdLst></scene></sceneLst></story>");
        story.AddFirst(new XElement("varLst",
            new XElement("var", new XAttribute("g", numId), new XAttribute("name", "NumericValue"), new XAttribute("dataType", "num"), new XAttribute("val", "0")),
            new XElement("var", new XAttribute("g", textId), new XAttribute("name", "TextValue"), new XAttribute("dataType", "text"), new XAttribute("val", "")),
            new XElement("var", new XAttribute("g", boolId), new XAttribute("name", "BooleanValue"), new XAttribute("dataType", "bool"), new XAttribute("val", "false"))));
        Add("story/story.xml", story.ToString(SaveOptions.DisableFormatting));
        Add("story/_rels/story.xml.rels", "<Relationships><Relationship Id='sourceRel' Target='/story/slides/slide.xml'/><Relationship Id='targetRel' Target='/story/slides/slide2.xml'/><Relationship Id='otherRel' Target='/story/slides/slide3.xml'/></Relationships>");
        var guarded = Trigger("conditional-parent", "target", "", true);
        var alternate = new XElement("elseTrigger", new XAttribute("g", "conditional-else"), new XAttribute("type", "user"),
            new XElement("data", new XAttribute("action", "jumpToSlide"), new XAttribute("actSubType", "spec"),
                new XElement("slide", new XAttribute("jumpG", "other-target")), new XElement("scene")), new XElement("condLst"));
        guarded.Element("data")!.Add(alternate);
        XElement Equality(string id, string variable, string valueAttribute, string value)
        {
            var trigger = Trigger(id, "target", "", false);
            trigger.Element("condLst")!.Add(new XElement("trigCond", new XAttribute("op", "eq"), new XAttribute("dataType", "value"),
                new XAttribute("andOr", "and"), new XAttribute("varG", variable), new XAttribute("varG2", Guid.Empty), new XAttribute(valueAttribute, value)));
            return trigger;
        }
        var numeric = Equality("numeric-condition", numId, "floatVal1", "5.0");
        var text = Equality("text-condition", textId, "strVal1", "Ready & \"waiting\"\nnext");
        var boolean = Equality("bool-condition", boolId, "boolVal", "True");
        var compound = Equality("compound-condition", numId, "floatVal1", "5");
        var second = new XElement(compound.Element("condLst")!.Element("trigCond")!); second.SetAttributeValue("andOr", "or"); second.SetAttributeValue("floatVal1", "6");
        var third = new XElement(second); third.SetAttributeValue("andOr", "and"); third.SetAttributeValue("floatVal1", "7");
        compound.Element("condLst")!.Add(second, third);
        var allAnd = Equality("and-condition", numId, "floatVal1", "5");
        var andSecond = new XElement(allAnd.Element("condLst")!.Element("trigCond")!); andSecond.SetAttributeValue("op", "gte"); andSecond.SetAttributeValue("floatVal1", "2");
        allAnd.Element("condLst")!.Add(andSecond);
        // Round 72: an OR group as Storyline saves it (first condition "and", the next "or").
        var allOr = Equality("or-condition", numId, "floatVal1", "5");
        var orSecond = new XElement(allOr.Element("condLst")!.Element("trigCond")!); orSecond.SetAttributeValue("op", "lt"); orSecond.SetAttributeValue("floatVal1", "2"); orSecond.SetAttributeValue("andOr", "or");
        allOr.Element("condLst")!.Add(orSecond);
        var unknown = Equality("unknown-condition", numId, "floatVal1", "5"); unknown.Element("condLst")!.Element("trigCond")!.SetAttributeValue("op", "futureCompare");
        var source = new XElement("sld", new XAttribute("g", "source"), new XAttribute("name", "Source"),
            new XElement("trigLst", Trigger("scene-only", "", "target-scene", true), Trigger("slide-only", "target", "", false),
                Trigger("dual-reference", "target", "target-scene", true), Trigger("action-scene", "", "target-scene", false, "jumpToScene"), numeric, text, boolean, compound, allAnd, allOr, unknown),
            new XElement("sldLayerLst", new XElement("sldLayer", new XAttribute("g", "layer"), new XAttribute("name", "Test layer"),
                new XElement("shapeLst", new XElement("btn", new XAttribute("g", "choice"), new XAttribute("name", "Test choice"), new XElement("trigLst", guarded))))));
        Add("story/slides/slide.xml", source.ToString(SaveOptions.DisableFormatting));
        Add("story/slides/slide2.xml", "<sld g='target' name='First stored target'/>");
        Add("story/slides/slide3.xml", "<sld g='other-target' name='Primary reference target'/>");
    }
    var before = SHA256.HashData(File.ReadAllBytes(fixturePath));
    var fixture = StoryProject.Open(fixturePath);
    var links = fixture.NavigationLinks;
    Check(links.Count == 13, "Synthetic route actions missing/extra");
    var scene = links.Single(l => l.TriggerId == "scene-only");
    Check(scene.Kind == "Scene" && scene.TargetReference == "target-scene" && scene.TargetSlideId == null && scene.HasConditions, "Scene-only conditional route misread");
    Check(scene.Summary.Contains("Known target", StringComparison.Ordinal), "Known scene identity not shown");
    var explicitSlide = links.Single(l => l.TriggerId == "slide-only");
    Check(explicitSlide.Kind == "Slide" && explicitSlide.TargetSlideId == "target" && !explicitSlide.HasConditions, "Explicit slide route changed");
    var dual = links.Single(l => l.TriggerId == "dual-reference");
    Check(dual.Kind == "Slide" && dual.TargetReference == "target" && dual.TargetSlideId == "target" && dual.HasConditions, "Dual-reference compatibility target changed");
    Check(dual.Summary.Contains("target-scene", StringComparison.Ordinal) && dual.Summary.Contains("precedence unverified", StringComparison.Ordinal), "Dual-reference ambiguity lost");
    var directScene = links.Single(l => l.TriggerId == "action-scene");
    Check(directScene.Kind == "Scene" && directScene.TargetReference == "target-scene" && directScene.TargetSlideId == null, "Explicit scene action changed");
    var parent = links.Single(l => l.TriggerId == "conditional-parent");
    var otherwise = links.Single(l => l.TriggerId == "conditional-else");
    Check(parent.TargetSlideId == "target" && otherwise.TargetSlideId == "other-target" && parent.TargetSlideId != otherwise.TargetSlideId, "Opposite conditional targets missing");
    Check(parent.HasConditions && !parent.IsElseBranch && otherwise.HasConditions && otherwise.IsElseBranch && otherwise.ParentTriggerId == parent.TriggerId, "Else guard relationship changed");
    Check(otherwise.SourceSlideId == "source" && otherwise.LayerId == "layer" && otherwise.ObjectId == "choice", "Else source/layer/object ownership lost");
    Check(otherwise.Event == "" && otherwise.Summary.Contains("parent event: OnClick", StringComparison.Ordinal), "Else raw event replaced by parent event");
    Check(Array.IndexOf(links.ToArray(), parent) + 1 == Array.IndexOf(links.ToArray(), otherwise), "Else route XML order changed");
    Check(links.Single(l => l.TriggerId == "numeric-condition").ConditionSummary == "NumericValue == 5", "Numeric value condition not described faithfully");
    Check(links.Single(l => l.TriggerId == "text-condition").ConditionSummary == "TextValue == \"Ready & \\\"waiting\\\"\\nnext\"", "Text condition quoting changed");
    Check(links.Single(l => l.TriggerId == "bool-condition").ConditionSummary == "BooleanValue == true", "Boolean condition not described faithfully");
    Check(links.Single(l => l.TriggerId == "compound-condition").ConditionSummary == "Condition present (not evaluated)", "Unverified mixed AND/OR grouping was inferred");
    Check(links.Single(l => l.TriggerId == "and-condition").ConditionSummary == "NumericValue == 5 AND NumericValue >= 2", "An all-AND group was not described as its joined parts (round 71)");
    Check(links.Single(l => l.TriggerId == "or-condition").ConditionSummary == "NumericValue == 5 OR NumericValue < 2", "An all-OR group was not described as its joined parts (round 72)");
    Check(links.Single(l => l.TriggerId == "unknown-condition").ConditionSummary == "Condition present (not evaluated)", "Unknown comparison was invented");
    Check(parent.SourceObjectName == "Test choice" && otherwise.SourceObjectName == "Test choice" && otherwise.SourceLayerName == "Test layer", "Raw fixture ownership names lost");
    Check(!fixture.IsDirty && before.SequenceEqual(SHA256.HashData(File.ReadAllBytes(fixturePath))), "Scene route inspection changed fixture bytes");
    reports.Add(new { file = "synthetic-scene-reference-fixture", status = "passed", actions = links.Count });
}
finally { if (File.Exists(fixturePath)) File.Delete(fixturePath); }
Console.WriteLine(JsonSerializer.Serialize(new { passed = true, assertions, projects = reports }, new JsonSerializerOptions { WriteIndented = true }));
