using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using TramaRamo.Core;

var root = Path.GetFullPath(args.Length > 0 ? args[0] : Environment.CurrentDirectory);
var output = Path.Combine(root, "check-results", "text-v012"); Directory.CreateDirectory(output);
var cases = new List<object>(); var failures = 0; var corpus = new List<object>();
var corpusOutput = Path.Combine(Path.GetTempPath(), "StoryCanvasChecks", "text-v012", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(corpusOutput);
var fixture = Path.Combine(output, "fixture.story"); CreateFixture(fixture);
void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
void Check(string name, Action action)
{
    try { action(); cases.Add(new { name, passed = true }); }
    catch (Exception error) { failures++; cases.Add(new { name, passed = false, detail = error.ToString() }); }
}
void Reject(Action action) { try { action(); } catch (Exception e) when (e is ArgumentException or NotSupportedException or InvalidOperationException or System.Xml.XmlException) { return; } throw new Exception("Expected an explanatory rejection"); }
StoryObject Item(StoryProject p, string id) => p.Slides.SelectMany(s => s.Objects.Concat(s.Layers.SelectMany(l => l.Objects))).Single(o => o.Id == id);
string Save(StoryProject p, string name) { var path = Path.Combine(name.StartsWith("corpus-", StringComparison.Ordinal) || name.StartsWith("restored-", StringComparison.Ordinal) ? corpusOutput : output, name + ".story"); p.SaveCopy(path, true); return path; }
XElement Raw(string path, string id)
{
    using var z = ZipFile.OpenRead(path); using var stream = z.GetEntry("story/slides/slide.xml")!.Open();
    return XDocument.Load(stream).Descendants().Single(e => (string?)e.Attribute("g") == id);
}
string Canonical(XElement e)
{
    var text = e.Element("text")?.Value ?? "";
    if (!text.TrimStart().StartsWith('<')) return text;
    var rich = XDocument.Parse(text); return string.Join("\n", rich.Descendants().Where(n => n.Name.LocalName == "Block").Select(b => string.Concat(b.Descendants().Where(n => n.Name.LocalName == "Span").Select(s => (string?)s.Attribute("Text")))));
}
Check("Normal state label ownership and synchronized independent state text", () =>
{
    var p = StoryProject.Open(fixture); var button = Item(p, "button");
    Require(button.IsEditableText && button.CanEditFullText && button.TextSource == "Normal state label" && button.Text == "Start", "Normal state was not exposed for editing");
    p.UpdateTextRun(button, 0, "Begin <&>\nnow");
    var path = Save(p, "state-label");
    foreach (var id in new[] { "normal", "hover" })
    {
        var raw = Raw(path, id); Require(Canonical(raw) == "Begin <&>\nnow" && raw.Element("plain")!.Value == "Begin <&>\nnow", "Matching state did not synchronize");
    }
    Require(Raw(path, "button").Element("plain")!.Value == "Begin <&>\nnow", "Owning control mirror stale");
    Require(Raw(path, "down").Element("plain")!.Value == "Begin <&>\nnow", "Inherited delta-state mirror stale");
    Require(Canonical(Raw(path, "visited")) == "Finished", "Distinct custom state label was overwritten");
    var reopened = StoryProject.Open(path); Require(Item(reopened, "button").Text == "Begin <&>\nnow", "Label did not reopen");
    p.Undo(); Require(Item(p, "button").Text == "Start", "Undo did not restore Normal label");
    p.Redo(); Require(Item(p, "button").Text.Contains("Begin"), "Redo did not restore state edit");
});
Check("Whole text preserves mixed styles before and after a replacement", () =>
{
    var p = StoryProject.Open(fixture);
    p.UpdateText(Item(p, "mixed"), "Bold NEW italic\nSecond paragraph");
    var path = Save(p, "mixed-styles"); var rich = XDocument.Parse(Raw(path, "mixed").Element("text")!.Value);
    Require(Canonical(Raw(path, "mixed")) == "Bold NEW italic\nSecond paragraph", "Whole text content differs");
    var spans = rich.Descendants("Span").ToArray();
    Require(spans.Any(s => (string?)s.Attribute("Text") == "Bold " && (string?)s.Element("Style")?.Attribute("FontIsBold") == "True"), "Unchanged bold prefix lost its style");
    Require(spans.Any(s => ((string?)s.Attribute("Text"))?.Contains("italic") == true && (string?)s.Element("Style")?.Attribute("FontIsItalic") == "True"), "Italic suffix lost its style");
    var fmt = XDocument.Parse(Raw(path, "mixed").Element("fmtText")!.Value);
    Require(rich.Descendants("Span").Select(s => (string?)s.Attribute("Text")).SequenceEqual(fmt.Descendants("Span").Select(s => (string?)s.Attribute("Text"))), "Formatted text topology did not follow authored text");
    Require(Raw(path, "mixed").Element("unknown")!.ToString() == Raw(fixture, "mixed").Element("unknown")!.ToString(), "Unknown object content changed");
});
Check("Add, remove, clear and restore paragraphs with Unicode and XML characters", () =>
{
    var p = StoryProject.Open(fixture);
    foreach (var text in new[] { "New ÃƒÂ°Ã…Â¸Ã‹Å“Ã¢â€šÂ¬\nSecond\n\nFourth <&> \"", "One line", "", "Restored\nnext" })
    {
        p.UpdateText(Item(p, "mixed"), text);
        var path = Save(p, "paragraphs");
        Require(Item(StoryProject.Open(path), "mixed").Text == text, "Paragraph edit failed on save/reopen: " + text);
        Require(Canonical(Raw(path, "mixed")) == text, "Raw paragraphs differ");
    }
});
Check("Run edits still address the correct span after whole-object paragraph changes", () =>
{
    var p = StoryProject.Open(fixture); p.UpdateText(Item(p, "mixed"), "First\nSecond\nThird");
    var target = Item(p, "mixed"); var last = target.TextRuns.Last();
    p.UpdateTextRun(target, last.Index, "LAST");
    Require(Item(StoryProject.Open(Save(p, "whole-then-run")), "mixed").Text.EndsWith("LAST"), "Run indices stale after full edit");
});
Check("Plain labels and quiz choices remain editable after empty and multiline edits", () =>
{
    var p = StoryProject.Open(fixture);
    foreach (var id in new[] { "plain", "choice" })
    {
        Require(Item(p, id).IsEditableText, "Label read-only");
        p.UpdateText(Item(p, id), ""); p.UpdateText(Item(p, id), "Answer\r\n<&> ÃƒÂ°Ã…Â¸Ã‹Å“Ã¢â€šÂ¬");
    }
    var reopened = StoryProject.Open(Save(p, "choice"));
    Require(Item(reopened, "choice").Text.Replace("\r\n", "\n") == "Answer\n<&> ÃƒÂ°Ã…Â¸Ã‹Å“Ã¢â€šÂ¬", "Choice multiline lost");
});
Check("Invalid text, foreign models and mismatched mirrors do not change edits", () =>
{
    var p = StoryProject.Open(fixture); var other = StoryProject.Open(fixture);
    Reject(() => p.UpdateText(Item(other, "mixed"), "foreign"));
    Reject(() => p.UpdateTextRun(Item(p, "mixed"), 0, "bad\u0001"));
    Reject(() => p.UpdateText(Item(p, "stale"), "unsafe"));
    Require(!p.IsDirty && !p.CanUndo, "Rejected edits changed state");
});
Check("Multi-field transaction is one undo action and failed actions restore redo", () =>
{
    var p = StoryProject.Open(fixture);
    p.RunTransaction(() => { p.UpdateText(Item(p, "mixed"), "Combined"); p.UpdateBounds(Item(p, "mixed"), 30, 40, 100, 90); p.RenameSlide(p.Slides[0], "Renamed"); });
    p.Undo(); Require(!p.IsDirty && !p.CanUndo && p.CanRedo && p.Slides[0].Name == "Fixture" && Item(p, "mixed").X == 10, "Combined undo incomplete");
    Reject(() => p.RunTransaction(() => { p.UpdateText(Item(p, "mixed"), "Partial"); p.UpdateBounds(Item(p, "mixed"), 0, 0, -1, 10); }));
    Require(!p.IsDirty && !p.CanUndo && p.CanRedo && Item(p, "mixed").Text.StartsWith("Bold"), "Failed transaction changed history");
    p.Redo(); Require(p.Slides[0].Name == "Renamed" && Item(p, "mixed").X == 30 && Item(p, "mixed").Text == "Combined", "Combined redo incomplete");
});
Check("Find and replace crosses formatting boundaries and restores all replacements at once", () =>
{
    var p = StoryProject.Open(fixture); var all = p.FindText("old plain");
    Require(all.Count == 1 && all[0].ObjectId == "mixed", "Cross-run search failed");
    var result = p.ReplaceText("old plain", "etter styled");
    Require(result.Replaced == 1 && Item(p, "mixed").Text == "Better styled italic\nSecond paragraph", "Cross-run replacement incorrect");
    p.Undo(); Require(!p.IsDirty, "Replace undo did not restore exact baseline");
    var matchCount = p.FindText("a").Count(m => m.CanReplace);
    var many = p.ReplaceText("a", "AA"); Require(many.Replaced == matchCount && many.ObjectsChanged > 1, "Global replacement count incorrect");
    p.Undo(); Require(!p.IsDirty && !p.CanUndo, "Global replacements were not one undo transaction");
    Require(p.FindText("START", true).Count == 0 && p.FindText("START").Count == 1, "Case matching incorrect");
});
Check("Formatting changes preserve text and update authored and computed styles", () =>
{
    var p = StoryProject.Open(fixture);
    var before = Item(p, "mixed").Text;
    p.UpdateTextStyle(Item(p, "mixed"), 1, new StoryTextStyle(FontFamily: "Calibri", FontSize: 26, Bold: true, Underline: true, Color: "#123456"));
    var reopened = StoryProject.Open(Save(p, "formatting")); var run = Item(reopened, "mixed").TextRuns[1];
    Require(Item(reopened, "mixed").Text == before && run.FontFamily == "Calibri" && run.FontSize == 26 && run.Bold && run.Underline && run.Color == "#123456", "Formatted run differs after reopen");
    Require(Item(reopened, "mixed").TextRuns[0].Bold && !Item(reopened, "mixed").TextRuns[0].Underline, "Unselected run formatting changed");
    p.Undo(); Require(!p.CanUndo && Item(p, "mixed").TextRuns[1].FontSize == 20, "Formatting undo failed");
    p.UpdateTextStyle(Item(p, "button"), -1, new StoryTextStyle(FontSize: 30, Italic: true));
    Require(Item(StoryProject.Open(Save(p, "button-formatting")), "button").TextRuns.All(r => r.FontSize == 30 && r.Italic), "Normal-state font formatting did not reopen");
});
Check("Formatting validation and no-op formatting leave history intact", () =>
{
    var p = StoryProject.Open(fixture); var run = Item(p, "mixed").TextRuns[0];
    p.UpdateTextStyle(Item(p, "mixed"), 0, new StoryTextStyle(FontFamily: run.FontFamily, FontSize: run.FontSize, Bold: run.Bold));
    Reject(() => p.UpdateTextStyle(Item(p, "mixed"), 0, new StoryTextStyle(FontSize: double.NaN)));
    Reject(() => p.UpdateTextStyle(Item(p, "mixed"), 0, new StoryTextStyle(Color: "invalid")));
    Require(!p.IsDirty && !p.CanUndo, "Invalid/no-op formatting created edits");
});
Check("State artwork permits moving and refuses unsupported parent-only resizing", () =>
{
    var p = StoryProject.Open(fixture); var button = Item(p, "button");
    Require(button.CanEditBounds && !button.CanResizeBounds, "State bounds capabilities incorrect");
    Reject(() => p.UpdateBounds(button, button.X, button.Y, button.Width + 5, button.Height));
    p.UpdateBounds(button, 50, 60, button.Width, button.Height);
    Require(Item(StoryProject.Open(Save(p, "button-position")), "button").X == 50, "State button did not move");
});
Check("No-change operations and save preserve unknown package bytes", () =>
{
    var p = StoryProject.Open(fixture); p.UpdateText(Item(p, "mixed"), Item(p, "mixed").Text);
    p.ReplaceText("not found", "unused");
    var path = Save(p, "unchanged"); Require(Hash(path) == Hash(fixture) && !p.CanUndo, "No-op edit changed package/history");
    p.UpdateText(Item(p, "button"), "Updated"); path = Save(p, "preserved");
    using var before = ZipFile.OpenRead(fixture); using var after = ZipFile.OpenRead(path);
    foreach (var entry in before.Entries.Where(e => e.FullName != "story/slides/slide.xml"))
        Require(Bytes(entry).SequenceEqual(Bytes(after.GetEntry(entry.FullName)!)), "Untouched member changed: " + entry.FullName);
});

if (!args.Contains("--fixtures-only"))
{
    var baseline = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "docs", "corpus-v04-check-results.json")));
    foreach (var record in baseline.RootElement.GetProperty("cases").EnumerateArray().Where(c => c.GetProperty("Status").GetString() == "passed"))
    {
        var source = CorpusPaths.Resolve(record.GetProperty("File").GetString()!);
        Check("Corpus text authoring: " + Path.GetFileName(source), () =>
        {
            var before = Hash(source); var p = StoryProject.Open(source);
            var candidates = p.Slides.SelectMany(s => s.Objects.Concat(s.Layers.SelectMany(l => l.Objects)))
                .Where(o => o.IsEditableText && o.TextRuns.Count > 0)
                .GroupBy(o => o.TextSource == "Normal state label" ? o.Kind : "text")
                .SelectMany(g => g.Take(3)).Select(o => (o.PartName, o.LayerId, o.Id, o.Text, Full: o.CanEditFullText)).ToArray();
            var expected = new List<(string PartName, string LayerId, string Id, string Text)>();
            p.RunTransaction(() =>
            {
                foreach (var c in candidates)
                {
                    var item = p.Slides.Where(s => s.PartName == c.PartName).SelectMany(s => s.Objects.Concat(s.Layers.SelectMany(l => l.Objects))).Single(o => o.Id == c.Id && o.LayerId == c.LayerId);
                    if (c.Full) p.UpdateText(item, c.Text + "\n[StoryCanvas label <&> ÃƒÂ°Ã…Â¸Ã‹Å“Ã¢â€šÂ¬]");
                    else p.UpdateTextRun(item, 0, item.TextRuns[0].Text + " [label <&>]");
                    var updated = p.Slides.Where(s => s.PartName == c.PartName).SelectMany(s => s.Objects.Concat(s.Layers.SelectMany(l => l.Objects))).Single(o => o.Id == c.Id && o.LayerId == c.LayerId);
                    expected.Add((c.PartName, c.LayerId, c.Id, updated.Text));
                }
            });
            var path = Save(p, "corpus-" + corpus.Count.ToString("00")); var reopened = StoryProject.Open(path);
            foreach (var c in expected)
            {
                var actual = reopened.Slides.Where(s => s.PartName == c.PartName).SelectMany(s => s.Objects.Concat(s.Layers.SelectMany(l => l.Objects))).Single(o => o.Id == c.Id && o.LayerId == c.LayerId);
                Require(actual.Text == c.Text, "Saved/reopened text differs: " + actual.Name);
            }
            p.Undo(); Require(!p.CanUndo && p.CanRedo, "Corpus grouped undo incomplete");
            p.Redo(); Require(expected.All(c => p.Slides.Where(s => s.PartName == c.PartName).SelectMany(s => s.Objects.Concat(s.Layers.SelectMany(l => l.Objects))).Any(o => o.Id == c.Id && o.Text == c.Text)), "Corpus redo incomplete");
            Require(before == Hash(source), "Original project changed");
            using var original = ZipFile.OpenRead(source); using var saved = ZipFile.OpenRead(path);
            var changedParts = candidates.Select(c => c.PartName).ToHashSet();
            Require(original.Entries.Count == saved.Entries.Count, "Entry count changed");
            foreach (var entry in original.Entries.Where(e => !changedParts.Contains(e.FullName)))
                Require(Bytes(entry).SequenceEqual(Bytes(saved.GetEntry(entry.FullName)!)), "Unrelated package member changed");
            original.Dispose(); saved.Dispose(); File.Delete(path);
            corpus.Add(new { source, edited_objects = candidates.Length, normal_state_labels = candidates.Count(c => ItemById(p, c.Id, c.PartName).TextSource == "Normal state label"), source_unchanged = true });
        });
    }
}
var report = new { timestamp_utc = DateTimeOffset.UtcNow, core_sha256 = Hash(typeof(StoryProject).Assembly.Location), passed = cases.Count - failures, failed = failures, cases, corpus,
    limitations = "Native Storyline acceptance, playback and scoring are not established. Only supported source structures are edited; custom distinct state labels remain distinct." };
CorpusPaths.WriteAllText(Path.Combine(root, "docs", "text-authoring-v012-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine(JsonSerializer.Serialize(report)); Environment.ExitCode = failures > 0 ? 1 : 0;

static StoryObject ItemById(StoryProject p, string id, string part) => p.Slides.Where(s => s.PartName == part).SelectMany(s => s.Objects.Concat(s.Layers.SelectMany(l => l.Objects))).First(o => o.Id == id);
static byte[] Bytes(ZipArchiveEntry entry) { using var input = entry.Open(); using var output = new MemoryStream(); input.CopyTo(output); return output.ToArray(); }
static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
static void CreateFixture(string path)
{
    static string Rich(params (string Text, string Style)[][] blocks) => new XElement("Document", new XElement("Content", blocks.Select(b => new XElement("Block", new XElement("Style", new XAttribute("Justification", "Left")), b.Select(s => new XElement("Span", new XAttribute("Text", s.Text), XElement.Parse(s.Style))))))).ToString();
    var mixed = Rich([("Bold ", "<Style FontIsBold='True'/ >".Replace("/ >", "/>")), ("plain", "<Style FontSize='20'/ >".Replace("/ >", "/>")), (" italic", "<Style FontIsItalic='True'/ >".Replace("/ >", "/>"))], [("Second paragraph", "<Style ForegroundColor='Red'/ >".Replace("/ >", "/>"))]);
    XElement Shape(string kind, string id, string text, string plain) => new(kind, new XAttribute("g", id), new XAttribute("name", id), new XAttribute("zOrder", 0), new XElement("loc", new XAttribute("l", 10), new XAttribute("t", 20), new XAttribute("r", 210), new XAttribute("b", 120)), new XElement("text", text), new XElement("fmtText", text.StartsWith('<') ? text : ""), new XElement("plain", plain));
    XElement State(string name, string id, string? label)
    {
        var shape = label == null ? Shape("btn", id, "", "Start") : Shape("btn", id, Rich([(label, "<Style FontSize='24'/ >".Replace("/ >", "/>"))]), label);
        if (label == null) shape.Element("text")!.Remove();
        return new("state", new XAttribute("name", name), new XAttribute("defG", id), new XElement("shapeLst", shape));
    }
    var button = Shape("btn", "button", "", "Start"); button.Element("text")!.Remove();
    button.Add(new XElement("stateLst", State("Normal", "normal", "Start"), State("Hover", "hover", "Start"), State("Down", "down", null), State("Visited", "visited", "Finished")));
    var mixedShape = Shape("shape", "mixed", mixed, "Bold plain italic\nSecond paragraph"); mixedShape.Add(XElement.Parse("<unknown source='preserve'><payload>unaltered</payload></unknown>"));
    var stale = Shape("shape", "stale", Rich([("Authored", "<Style/> independently".Replace(" independently", ""))]), "Unmatched");
    var slide = new XElement("sld", new XAttribute("g", "slide-id"), new XAttribute("name", "Fixture"), new XElement("shapeLst", mixedShape, button, Shape("shape", "plain", "Plain label", "Plain label"), Shape("radio", "choice", Rich([("Choice A", "<Style FontSize='16'/ >".Replace("/ >", "/>"))]), "Choice A"), stale));
    var story = new XElement("story", new XElement("propLst", new XElement("sz", new XAttribute("w", 720), new XAttribute("h", 540))), new XElement("sceneLst", new XElement("scene", new XAttribute("g", "scene-id"), new XAttribute("name", "Scene"), new XElement("sldIdLst", new XElement("sldId", "rId1")))));
    var rels = "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rId1' Target='slides/slide.xml' Type='slide'/></Relationships>";
    using var file = File.Create(path);
    using var z = new ZipArchive(file, ZipArchiveMode.Create);
    void Add(string name, string text) { var e = z.CreateEntry(name); using var writer = new StreamWriter(e.Open(), new UTF8Encoding(false)); writer.Write(text); }
    Add("story/story.xml", story.ToString()); Add("story/_rels/story.xml.rels", rels); Add("story/slides/slide.xml", slide.ToString()); Add("unknown/member.bin", "Unknown\0payload");
}
