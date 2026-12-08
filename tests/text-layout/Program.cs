using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using TramaRamo.Core;

// Independent package inspection verifies both authored text and its computed style mirror.
var actualPath = args.Length > 0 ? Path.GetFullPath(args[0]) : CorpusPaths.Resolve(@"{articulate-projects}\Coronavirus Presentation - backup.story");
var output = Path.GetFullPath(args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "StoryCanvas-text-layout-" + Guid.NewGuid().ToString("N")));
Directory.CreateDirectory(output);
var assertions = 0;
var cases = new List<object>();
void Check(bool condition, string description) { assertions++; if (!condition) throw new InvalidOperationException(description); }
static string Hash(string path) { using var source = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(source)); }
static StoryObject Find(StoryProject project, string part, string id) => project.Slides.Single(s => s.PartName == part).Objects.Single(o => o.Id == id);
static XElement ReadShape(string path, string part, string id)
{
    using var zip = ZipFile.OpenRead(path);
    using var source = zip.GetEntry(part)!.Open();
    return XDocument.Load(source, LoadOptions.PreserveWhitespace).Descendants().Single(e => (string?)e.Attribute("g") == id);
}
static string? Inner(XElement shape, string name) => shape.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value;
static string? RawInner(string path, string part, string id, string name)
{
    using var zip = ZipFile.OpenRead(path);
    using var reader = new StreamReader(zip.GetEntry(part)!.Open(), Encoding.UTF8, true);
    var xml = reader.ReadToEnd();
    var shape = Regex.Match(xml, "<textBox\\b(?=[^>]*\\bg=\"" + Regex.Escape(id) + "\")[^>]*>(.*?)</textBox>", RegexOptions.Singleline);
    if (!shape.Success) throw new InvalidDataException("Independent raw shape extraction failed");
    var field = Regex.Match(shape.Groups[1].Value, "<" + name + "(?:\\s[^>]*)?>(.*?)</" + name + ">", RegexOptions.Singleline);
    return field.Success ? field.Groups[1].Value : null;
}
static string FirstSpan(string rich) => (string?)XDocument.Parse(rich).Descendants().First(e => e.Name.LocalName == "Span").Attribute("Text") ?? "";
static string MaskSpanText(string rich) => Regex.Replace(rich, "(<Span\\b[^>]*?\\bText\\s*=\\s*)([\"'])(.*?)\\2", "$1$2__TEXT__$2", RegexOptions.Singleline);
static string Normalize(string value) => value.Replace("\r\n", "\n").Replace('\r', '\n');
void AssertStyle(StoryObject item, string family, double size, string label)
{
    Check(item.TextRuns.Count > 0 && item.TextRuns[0].FontFamily == family, label + ": font family lost");
    Check(Math.Abs(item.TextRuns[0].FontSize - size) < .001, label + ": font size lost");
}

void Exercise(string sourcePath, string part, string id, string family, double size, string expectedInitial, bool matchingFormat, string label)
{
    var sourceHash = Hash(sourcePath);
    var sourceShape = ReadShape(sourcePath, part, id);
    var sourceAuthored = Inner(sourceShape, "text")!;
    var sourceFormatted = Inner(sourceShape, "fmtText");
    var sourcePlain = Inner(sourceShape, "plain")!;
    var project = StoryProject.Open(sourcePath);
    var item = Find(project, part, id);
    Check(item.TextRuns[0].Text == expectedInitial && item.IsEditableText, label + ": authored content not editable");
    AssertStyle(item, family, size, label + " initial");
    var replacement = "Updated <&> \" ' café Ω\nSecond line";
    project.UpdateTextRun(item, 0, replacement);
    item = Find(project, part, id);
    Check(item.TextRuns[0].Text == replacement && project.IsDirty && project.CanUndo, label + ": in-memory edit failed");
    AssertStyle(item, family, size, label + " edited");
    project.Undo();
    item = Find(project, part, id);
    Check(item.TextRuns[0].Text == expectedInitial && !project.IsDirty && project.PendingChanges == 0, label + ": undo failed");
    AssertStyle(item, family, size, label + " undone");
    var restoredPath = Path.Combine(output, label + "-restored.story");
    project.SaveCopy(restoredPath);
    Check(Hash(restoredPath) == sourceHash, label + ": undo did not restore original ZIP bytes");
    project.Redo();
    item = Find(project, part, id);
    Check(item.TextRuns[0].Text == replacement && project.IsDirty, label + ": redo failed");
    AssertStyle(item, family, size, label + " redone");
    var editedPath = Path.Combine(output, label + "-edited.story");
    project.SaveCopy(editedPath);
    var editedHash = Hash(editedPath);
    var savedShape = ReadShape(editedPath, part, id);
    var savedAuthored = Inner(savedShape, "text")!;
    var savedFormatted = Inner(savedShape, "fmtText");
    var isRich = sourceAuthored.TrimStart().StartsWith("<Document", StringComparison.Ordinal);
    Check((isRich ? FirstSpan(savedAuthored) : savedAuthored) == replacement, label + ": saved authored text differs");
    var expectedPlain = sourcePlain.Replace(expectedInitial, Normalize(replacement), StringComparison.Ordinal);
    Check(Normalize(Inner(savedShape, "plain")!) == Normalize(expectedPlain), label + ": plain mirror differs");
    if (sourceFormatted != null)
    {
        if (matchingFormat)
        {
            Check(savedFormatted != null && FirstSpan(savedFormatted) == replacement, label + ": formatted mirror not synchronized");
            var originalRaw = System.Net.WebUtility.HtmlDecode(RawInner(sourcePath, part, id, "fmtText")!);
            var editedRaw = System.Net.WebUtility.HtmlDecode(RawInner(editedPath, part, id, "fmtText")!);
            Check(MaskSpanText(editedRaw) == MaskSpanText(originalRaw), label + ": formatted XML outside Span.Text changed");
        }
        else Check(RawInner(editedPath, part, id, "fmtText") == RawInner(sourcePath, part, id, "fmtText"), label + ": stale/structurally different formatted mirror was changed");
    }
    else Check(savedFormatted == null, label + ": unexpected formatted mirror created");
    var reopened = StoryProject.Open(editedPath);
    item = Find(reopened, part, id);
    Check(item.TextRuns[0].Text == replacement, label + ": reopened content differs");
    AssertStyle(item, family, size, label + " reopened");
    // Repeated edits must update the same three slots atomically, including empty text.
    reopened.UpdateTextRun(item, 0, "");
    Check(Find(reopened, part, id).TextRuns[0].Text == "", label + ": empty edit failed");
    AssertStyle(Find(reopened, part, id), family, size, label + " empty");
    reopened.Undo();
    Check(Find(reopened, part, id).TextRuns[0].Text == replacement, label + ": undo empty failed");
    AssertStyle(Find(reopened, part, id), family, size, label + " undo empty");
    // Save a second edit to exercise synchronized fmtText as the next edit's starting state.
    item = Find(reopened, part, id);
    reopened.UpdateTextRun(item, 0, "Third & final <value>\nΩ");
    var repeatPath = Path.Combine(output, label + "-repeat.story");
    reopened.SaveCopy(repeatPath);
    var repeated = Find(StoryProject.Open(repeatPath), part, id);
    Check(repeated.TextRuns[0].Text == "Third & final <value>\nΩ", label + ": repeated edit/reopen failed");
    AssertStyle(repeated, family, size, label + " repeated");
    Check(Hash(sourcePath) == sourceHash && Hash(editedPath) == editedHash, label + ": opened source file was changed");
    cases.Add(new { label, status = "passed", family, size, matchingFormat });
    // Only remove this test's specifically created output files; leave sources intact.
    File.Delete(restoredPath); File.Delete(editedPath); File.Delete(repeatPath);
}

const string actualPart = "story/slides/slide27.xml";
const string actualId = "f5f97f28-7033-481d-ab29-111ddcf905bf";
var actual = ReadShape(actualPath, actualPart, actualId);
var actualAuthored = Inner(actual, "text")!;
var actualFormatted = Inner(actual, "fmtText")!;
var authoredSpan = XDocument.Parse(actualAuthored).Descendants("Span").Single();
Check(!authoredSpan.Elements("Style").Any(), "Actual Corona fixture no longer has style-less authored title");
var formatStyle = XDocument.Parse(actualFormatted).Descendants("Span").Single().Element("Style")!;
Check((string?)formatStyle.Attribute("FontFamily") == "Articulate Extrabold" && (string?)formatStyle.Attribute("FontSize") == "24", "Actual Corona computed style changed");
Exercise(actualPath, actualPart, actualId, "Articulate Extrabold", 24, (string)authoredSpan.Attribute("Text")!, true, "corona-title");

string MakeFixture(string kind)
{
    const string authored = "<Document>\n  <Content><Block><Span Text=\"Alpha\"><Style FontFamily='Arial' FontSize='13' /></Span></Block>\n<Block><Span Text=\"Beta\" /></Block></Content>\n</Document>";
    const string formatSpan = "<Span Text=\"Alpha\"><Style FontFamily='Courier New' FontSize='31' UnknownCacheAttribute='keep &amp; preserve'><Unknown Child='still here' /></Style></Span>";
    const string tail = "<Span Text=\"Beta\"><Style FontFamily='Courier New' FontSize='31'/></Span>";
    var formatted = "<Document Mystery='untouched'>\n  <Content><Block>" + formatSpan + "</Block>\n<Block>" + tail + "</Block></Content>\n</Document>";
    if (kind == "stale-text") formatted = formatted.Replace("Text=\"Alpha\"", "Text=\"Old cached value\"", StringComparison.Ordinal);
    if (kind == "different-blocks") formatted = "<Document Mystery='untouched'>\n<Content><Block>" + formatSpan + tail + "</Block></Content>\n</Document>";
    var text = kind == "plain-label" ? "Alpha" : authored;
    var shape = new XElement("textBox", new XAttribute("g", "fixture-text"), new XAttribute("name", "Independent style mirror fixture"),
        new XElement("loc", new XAttribute("l", "0"), new XAttribute("t", "0"), new XAttribute("r", "300"), new XAttribute("b", "200")),
        new XElement("defaults", new XAttribute("font", "Arial"), new XAttribute("sz", "13")),
        new XElement("text", text), kind is "no-format" or "plain-label" ? null : new XElement("fmtText", formatted),
        new XElement("plain", kind == "plain-label" ? "Alpha" : "Alpha\nBeta"));
    var slide = new XElement("sld", new XAttribute("g", "fixture-slide"), new XAttribute("name", "Text fixture"), new XElement("shapeLst", shape));
    var path = Path.Combine(output, kind + "-source.story");
    using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
    void Add(string name, string content) { using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false)); writer.Write(content); }
    Add("story/story.xml", "<story><sceneLst /></story>");
    Add("story/slides/slide.xml", slide.ToString(SaveOptions.DisableFormatting));
    Add("custom/untouched.xml", "<unknown val='preserve'/>");
    return path;
}
foreach (var kind in new[] { "matching-unknown-style", "stale-text", "different-blocks", "no-format", "plain-label" })
{
    var source = MakeFixture(kind);
    var matching = kind == "matching-unknown-style";
    Exercise(source, "story/slides/slide.xml", "fixture-text", matching ? "Courier New" : "Arial", matching ? 31 : 13, "Alpha", matching, kind);
    File.Delete(source);
}
var result = JsonSerializer.Serialize(new { passed = true, assertions, actualSource = actualPath, sourceUnchanged = true, cases }, new JsonSerializerOptions { WriteIndented = true });
File.WriteAllText(Path.Combine(output, "text-layout-results.json"), result);
Console.WriteLine(result);
