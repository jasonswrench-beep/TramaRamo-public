using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using TramaRamo.Core;

var output = Path.GetFullPath(args.Length > 0 ? args[0] : "layer-state-check-output");
Directory.CreateDirectory(output);
var results = new List<object>();
void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
string TextXml(string text) => new XElement("Document", new XElement("Content", new XElement("Block", new XElement("Span", new XAttribute("Text", text), new XElement("Style", new XAttribute("FontSize", "20")))))).ToString();
XElement Appearance(string id, string text) => new("btn", new XAttribute("g", id), new XAttribute("name", "State button"), new XAttribute("style", "pillFlat"), new XAttribute("autoFit", "shrink"), new XAttribute("wrap", "true"), new XAttribute("horzAlign", "c"), new XAttribute("vertAlign", "m"),
    new XElement("tmProps", new XAttribute("visible", "true")),
    new XElement("bG", new XElement("solidFill", new XElement("clr", new XElement("srgbClr", new XAttribute("val", "1888E7")))), new XElement("noLine"), new XElement("foreClr", new XElement("srgbClr", new XAttribute("val", "FFFFFF"))), new XElement("defaultFont", new XAttribute("style", "Bold"))),
    new XElement("loc", new XAttribute("l", "0"), new XAttribute("t", "0"), new XAttribute("r", "200"), new XAttribute("b", "50")),
    new XElement("prstGeom", new XElement("button")), new XElement("text", TextXml(text)), new XElement("plain", text));
XElement Button(string id, string initial, bool validReference = true) => new("btn", new XAttribute("g", id), new XAttribute("name", id), new XAttribute("initState", initial),
    new XElement("tmProps", new XAttribute("visible", "true")),
    new XElement("loc", new XAttribute("l", "30"), new XAttribute("t", "100"), new XAttribute("r", "230"), new XAttribute("b", "150")),
    new XElement("stateLst",
        new XElement("state", new XAttribute("g", id + "-normal-state"), new XAttribute("name", "Normal"), new XAttribute("defG", validReference ? id + "-normal" : "missing-root"), new XElement("shapeLst", Appearance(id + "-normal", "PLAY"))),
        new XElement("state", new XAttribute("g", id + "-hover-state"), new XAttribute("name", "Hover"), new XAttribute("defG", id + "-hover"), new XElement("shapeLst", Appearance(id + "-hover", "HOVER")))));

var fixtureStem = "initial-states-" + Guid.NewGuid().ToString("N");
var fixture = Path.Combine(output, fixtureStem + ".story");
var layer = new XElement("sldLayer", new XAttribute("g", "layer-1"), new XAttribute("name", "Overlay"), new XAttribute("hideAllInheritable", "true"), new XElement("shapeLst", Button("default", ""), Button("normal", "Normal"), Button("hidden", "Hidden"), Button("hover", "Hover"), Button("badref", "Normal", false), Button("unknown", "Unknown"), Appearance("direct", "Direct editable text")));
var slide = new XElement("sld", new XAttribute("g", "slide-1"), new XAttribute("name", "Fixture"), new XElement("shapeLst"), new XElement("sldLayerLst", layer));
using (var zip = ZipFile.Open(fixture, ZipArchiveMode.Create))
{
    void Part(string name, string content) { using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false)); writer.Write(content); }
    Part("story/story.xml", "<story><propLst><prop><sz w=\"960\" h=\"540\"/></prop></propLst><sceneLst><scene g=\"scene-1\" name=\"Fixture\"><sldIdLst><sldId>R1</sldId></sldIdLst></scene></sceneLst></story>");
    Part("story/_rels/story.xml.rels", "<Relationships><Relationship Id=\"R1\" Target=\"slides/slide.xml\"/></Relationships>");
    Part("story/slides/slide.xml", slide.ToString());
}
var fixtureHash = Hash(fixture);
var project = StoryProject.Open(fixture);
var parsed = project.Slides.Single().Layers.Single();
Require(parsed.HideBaseObjects, "Explicit layer base hiding was lost");
StoryObject Item(string id) => parsed.Objects.Single(item => item.Id == id);
foreach (var id in new[] { "default", "normal" })
{
    var item = Item(id); var visual = item.StateVisuals.Single();
    Require(visual.Id == id + "-normal" && visual.Text == "PLAY" && visual.Geometry == "pill" && visual.FillColor == "#FF1888E7", "Normal-state visual must use the referenced source shape");
    Require(!item.IsEditableText && visual.IsInherited && !visual.IsEditableText && !visual.CanEditBounds, "State visuals must remain read-only");
    Require(visual.X == 0 && visual.Y == 0 && item.X == 30 && item.Y == 100, "State visuals must keep local coordinates");
}
Require(!Item("hidden").IsVisible && Item("hidden").StateVisuals.Count == 0, "An explicit Hidden initial state must stay hidden");
Require(Item("hover").StateVisuals.Single().Text == "HOVER", "An explicitly selected initial state must not be replaced with Normal");
Require(Item("badref").StateVisuals.Count == 0 && Item("unknown").StateVisuals.Count == 0, "Missing state references must not invent a visual");
Require(Item("direct").IsEditableText && Item("direct").StateVisuals.Count == 0, "Ordinary directly authored button text must remain editable");
var copy = Path.Combine(output, fixtureStem + "-copy.story"); project.SaveCopy(copy);
Require(Hash(copy) == fixtureHash && Hash(fixture) == fixtureHash, "Reading state visuals changed saved source bytes");
results.Add(new { check = "Synthetic initial-state and read-only contracts", passed = true, cases = new[] { "default Normal", "explicit Normal", "explicit Hidden", "explicit Hover", "missing defG", "unknown state", "direct authored text", "local coordinates", "byte-identical no-op save" } });

if (args.Length > 1)
{
    var source = Path.GetFullPath(args[1]); var sourceHash = Hash(source);
    using var zip = ZipFile.OpenRead(source);
    using var stream = zip.GetEntry("story/slides/slide2.xml")!.Open();
    var xml = XDocument.Load(stream);
    var sourceLayer = xml.Root!.Element("sldLayerLst")!.Elements().Single(element => (string?)element.Attribute("g") == "e2f7db14-5c78-4db4-896a-b9ac7fd3314f");
    Require((string?)sourceLayer.Attribute("hideAllInheritable") == "true", "Actual-source fixture no longer has the observed layer-hiding flag");
    var actual = StoryProject.Open(source);
    var actualSlide = actual.Slides.Single(item => item.PartName == "story/slides/slide2.xml");
    var actualLayer = actualSlide.Layers.Single(item => item.Id == "e2f7db14-5c78-4db4-896a-b9ac7fd3314f");
    var play = actualLayer.Objects.Single(item => item.Id == "cb42af6a-9ffd-422d-8700-073f57c6a68e");
    var normal = play.StateVisuals.Single();
    Require(actualLayer.HideBaseObjects && normal.Id == "b5654d8c-b9a2-4f91-80c6-2c6aa4a29de0", "Actual layer/state references were not retained");
    Require(normal.Text == "PLAY" && normal.FillColor == "#FF1888E7" && normal.Geometry == "pill", "Actual blue PLAY pill appearance was lost");
    Require(normal.TextRuns.Single().FontSize == 20 && normal.TextRuns.Single().Bold && normal.TextRuns.Single().Color is "#FFFFFF" or "#FFFFFFFF", "Actual button inherited size/style/color did not resolve: " + JsonSerializer.Serialize(normal.TextRuns.Single()));
    Require(!play.IsEditableText && !normal.IsEditableText && normal.IsInherited && !normal.CanEditBounds, "Actual state visual unexpectedly became editable");
    Require(Hash(source) == sourceHash && !actual.IsDirty, "Actual source changed while rendering state models");
    results.Add(new { check = "Call Center Scenario 2 source", passed = true, actualLayer.HideBaseObjects, play.Id, child = normal.Id, normal.Text, normal.FillColor, normal.Geometry, font = normal.TextRuns.Single().FontFamily, size = normal.TextRuns.Single().FontSize, sourceSha256 = sourceHash });
}
CorpusPaths.WriteAllText(Path.Combine(output, "layer-state-check-results.json"), JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine(JsonSerializer.Serialize(results));
