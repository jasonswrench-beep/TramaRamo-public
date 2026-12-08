using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using TramaRamo.Core;

var root = Path.GetFullPath(args.Length > 0 ? args[0] : Environment.CurrentDirectory);
var output = Path.Combine(root, "check-results", "arrangement-v012"); Directory.CreateDirectory(output);
var corpusOutput = Path.Combine(Path.GetTempPath(), "StoryCanvasChecks", "arrangement-v012", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(corpusOutput);
var fixture = Path.Combine(output, "fixture.story"); Fixture(fixture);
var cases = new List<object>(); var corpus = new List<object>(); var failures = 0;
void Require(bool value, string message) { if (!value) throw new InvalidDataException(message); }
void Check(string name, Action action) { try { action(); cases.Add(new { name, passed = true }); } catch (Exception e) { failures++; cases.Add(new { name, passed = false, detail = e.ToString() }); } }
void Reject(Action action) { try { action(); } catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException) { return; } throw new InvalidDataException("Expected a supported rejection"); }
StoryObject Item(StoryProject p, string id) => p.Slides[0].Objects.Concat(p.Slides[0].Layers.SelectMany(l => l.Objects)).Single(o => o.Id == id);
StoryObject[] ABC(StoryProject p) => new[] { "A", "B", "C" }.Select(id => Item(p, id)).ToArray();
string Save(StoryProject p, string name) { var path = Path.Combine(name.StartsWith("corpus-", StringComparison.Ordinal) || name.StartsWith("restored-", StringComparison.Ordinal) ? corpusOutput : output, name + ".story"); p.SaveCopy(path, true); return path; }
void Near(double a, double b) => Require(Math.Abs(a - b) < .000001, $"Expected {b}, observed {a}");

Check("Multi-object movement is atomic, reversible and ignores stale model coordinates", () =>
{
    var p = StoryProject.Open(fixture); var stale = ABC(p); p.MoveObjects(stale, 12.5, -7);
    Near(Item(p, "A").X, 22.5); Near(Item(p, "C").Y, 153);
    p.MoveObjects(stale, 2, 3); Near(Item(p, "A").X, 24.5); Near(Item(p, "C").Y, 156);
    p.Undo(); Near(Item(p, "A").X, 22.5); p.Undo(); Require(!p.IsDirty && !p.CanUndo, "Movement undo did not restore exact baseline");
    p.Redo(); var reopened = StoryProject.Open(Save(p, "moved")); Near(Item(reopened, "C").X, 202.5);
});
Check("Six selection alignments use farthest edges and the selection center", () =>
{
    foreach (var alignment in Enum.GetValues<StoryAlignment>())
    {
        var p = StoryProject.Open(fixture); p.AlignObjects(ABC(p), alignment);
        foreach (var o in ABC(p))
        {
            if (alignment == StoryAlignment.Left) Near(o.X, 10);
            if (alignment == StoryAlignment.Center) Near(o.X + o.Width / 2, 105);
            if (alignment == StoryAlignment.Right) Near(o.X + o.Width, 200);
            if (alignment == StoryAlignment.Top) Near(o.Y, 20);
            if (alignment == StoryAlignment.Middle) Near(o.Y + o.Height / 2, 110);
            if (alignment == StoryAlignment.Bottom) Near(o.Y + o.Height, 200);
        }
        p.Undo(); Require(!p.IsDirty && !p.CanUndo, "Alignment required more than one undo");
    }
});
Check("Slide alignment and matching dimensions use explicit reference rules", () =>
{
    var p = StoryProject.Open(fixture); p.AlignObjects(ABC(p), StoryAlignment.Right, StoryAlignmentReference.Slide);
    Require(ABC(p).All(o => o.X + o.Width == 720), "Slide right alignment wrong"); p.Undo();
    p.MatchObjectSize([Item(p, "A"), Item(p, "C"), Item(p, "B")], StoryMatchSize.Both);
    Require(ABC(p).All(o => o.Width == 30 && o.Height == 20), "Last selected object did not supply the target size");
    p.Undo(); Require(!p.IsDirty && !p.CanUndo, "Match size was not one transaction");
});
Check("Horizontal and vertical distribution preserve the outer objects and equal edge gaps", () =>
{
    foreach (var direction in Enum.GetValues<StoryDistribution>())
    {
        var p = StoryProject.Open(fixture); p.DistributeObjects([Item(p, "C"), Item(p, "A"), Item(p, "B")], direction);
        var a = Item(p, "A"); var b = Item(p, "B"); var c = Item(p, "C");
        if (direction == StoryDistribution.Horizontal) { Near(a.X, 10); Near(c.X, 190); Near(b.X - a.X - a.Width, c.X - b.X - b.Width); }
        else { Near(a.Y, 20); Near(c.Y, 160); Near(b.Y - a.Y - a.Height, c.Y - b.Y - b.Height); }
        var reopened = StoryProject.Open(Save(p, "distribution-" + direction)); Near(Item(reopened, "B").X, b.X); Near(Item(reopened, "B").Y, b.Y);
    }
});
Check("Invalid, cross-layer, foreign, duplicate and read-only selections do not partly mutate", () =>
{
    var p = StoryProject.Open(fixture); var other = StoryProject.Open(fixture);
    Reject(() => p.MoveObjects(ABC(p), 99950, 0));
    Reject(() => p.MoveObjects([Item(p, "A"), Item(p, "child")], 5, 5));
    Reject(() => p.MoveObjects([Item(p, "A"), Item(p, "layer-object")], 5, 5));
    Reject(() => p.MoveObjects([Item(p, "A"), Item(other, "B")], 5, 5));
    Reject(() => p.MoveObjects([Item(p, "A"), Item(p, "A")], 5, 5));
    Reject(() => p.AlignObjects(ABC(p), (StoryAlignment)999));
    Reject(() => p.DistributeObjects([Item(p, "A"), Item(p, "B")], StoryDistribution.Horizontal));
    Require(!p.IsDirty && !p.CanUndo && !p.CanRedo && Item(p, "A").X == 10, "Rejected batch left a partial change");
});
Check("All stacking commands preserve selected and unselected relative order", () =>
{
    foreach (var order in Enum.GetValues<StoryObjectOrder>())
    {
        var p = StoryProject.Open(fixture);
        var before = RootOrder(fixture);
        p.ReorderObjects([Item(p, "C"), Item(p, "A")], order);
        var path = Save(p, "order-" + order); var after = RootOrder(path);
        Require(after.Where(x => x is "A" or "C").SequenceEqual(new[] { "A", "C" }), "Selected relative order changed");
        Require(after.Where(x => x is not ("A" or "C")).SequenceEqual(before.Where(x => x is not ("A" or "C"))), "Unselected order changed");
        if (order == StoryObjectOrder.Front) Require(after.TakeLast(2).SequenceEqual(new[] { "A", "C" }), "Bring to front incorrect");
        if (order == StoryObjectOrder.Back) Require(after.Take(2).SequenceEqual(new[] { "A", "C" }), "Send to back incorrect");
        if (order == StoryObjectOrder.Forward) Require(after.Take(4).SequenceEqual(new[] { "B", "A", "hidden", "C" }), "Bring forward incorrect");
        if (order == StoryObjectOrder.Backward) Require(after.Take(3).SequenceEqual(new[] { "A", "C", "B" }), "Send backward incorrect");
        var reopened = StoryProject.Open(path); var actual = reopened.Slides[0].Objects.Select(o => o.Id).Where(id => id is "A" or "B" or "C" or "hidden" or "button" or "locked").ToArray();
        Require(actual.SequenceEqual(after.Where(id => id != "group")), "Reader/display order differs from independently sorted XML");
        Require(Raw(path, "child").ToString() == Raw(fixture, "child").ToString(), "Grouping-owned child metadata changed during top-level order edit");
        p.Undo(); Require(!p.CanUndo && p.CanRedo, "Order command needed multiple undos"); Require(Hash(Save(p, "order-restored")) == Hash(fixture), "Undo did not restore every original byte");
    }
});
Check("Mirrored bounds retain orientation and rotated objects remain protected from approximate alignment", () =>
{
    var mirror = Path.Combine(output, "mirrored.story"); Fixture(mirror, flipFirst: true);
    var p = StoryProject.Open(mirror); p.MoveObjects(ABC(p), 5, 8);
    var saved = Save(p, "mirrored-moved"); var loc = Raw(saved, "A").Element("loc")!;
    Near(N(loc, "l"), 35); Near(N(loc, "r"), 15); Require(Item(StoryProject.Open(saved), "A").FlipX, "Movement lost mirrored orientation");
    var rotated = Path.Combine(output, "rotated.story"); Fixture(rotated, rotatedFirst: true); p = StoryProject.Open(rotated);
    Reject(() => p.AlignObjects(ABC(p), StoryAlignment.Left));
    Reject(() => p.DistributeObjects(ABC(p), StoryDistribution.Horizontal));
    Require(!p.IsDirty && !p.CanUndo, "Rotated alignment rejection changed history");
    p.MoveObjects(ABC(p), 5, 0); Near(Item(p, "A").X, 15); Near(Item(p, "A").Rotation, 45);
});
Check("No-op commands and unmapped stacking containers keep clean history", () =>
{
    var p = StoryProject.Open(fixture); p.MoveObjects(ABC(p), 0, 0); p.ReorderObjects([Item(p, "locked")], StoryObjectOrder.Front);
    Require(!p.IsDirty && !p.CanUndo, "No-op created history");
    Reject(() => p.ReorderObjects([Item(p, "child")], StoryObjectOrder.Front));
    var bad = Path.Combine(output, "unsupported-order.story"); Fixture(bad, true); var malformed = StoryProject.Open(bad);
    Reject(() => malformed.ReorderObjects([Item(malformed, "A")], StoryObjectOrder.Front));
    Require(!malformed.IsDirty, "Unmapped stacking metadata was modified");
    var referenceOnly = Path.Combine(output, "reference-only-child.story"); Fixture(referenceOnly, referenceOnlyChild: true); var composite = StoryProject.Open(referenceOnly);
    Reject(() => composite.ReorderObjects([Item(composite, "A")], StoryObjectOrder.Front));
    Require(!composite.IsDirty && !Item(composite, "A").CanReorder, "A reference-only group child was treated as an independent stacking root");
});
Check("Mixed batch actions retain redo on rollback and preserve unknown package members", () =>
{
    var p = StoryProject.Open(fixture); p.MoveObjects(ABC(p), 5, 8); p.Undo();
    Reject(() => p.RunTransaction(() => { p.ReorderObjects([Item(p, "A")], StoryObjectOrder.Front); p.MoveObjects([Item(p, "child")], 3, 0); }));
    Require(!p.CanUndo && p.CanRedo && !p.IsDirty, "Failed transaction changed undo/redo");
    p.Redo(); var path = Save(p, "unknown-preservation");
    Require(Raw(path, "A").Element("unknown")!.ToString() == Raw(fixture, "A").Element("unknown")!.ToString(), "Unknown XML changed");
    using var before = ZipFile.OpenRead(fixture); using var after = ZipFile.OpenRead(path);
    foreach (var e in before.Entries.Where(e => e.FullName != "story/slides/slide.xml")) Require(Bytes(e).SequenceEqual(Bytes(after.GetEntry(e.FullName)!)), "Unrelated member changed");
});

if (!args.Contains("--fixtures-only"))
{
    var baseline = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "docs", "corpus-v05-check-results.json")));
    foreach (var sourceCase in baseline.RootElement.GetProperty("cases").EnumerateArray().Where(c => c.GetProperty("Status").GetString() == "passed"))
    {
        var source = CorpusPaths.Resolve(sourceCase.GetProperty("File").GetString()!);
        Check("Corpus arrangement: " + Path.GetFileName(source), () =>
        {
            var hash = Hash(source); var p = StoryProject.Open(source);
            var owners = p.Slides.SelectMany(s => new[] { s.Objects }.Concat(s.Layers.Select(l => l.Objects)));
            var candidates = owners.Select(os => os.Where(o => o.CanEditBounds && !o.IsVisualContainer && Math.Abs(o.Rotation) < .00000001).Take(3).ToArray()).OrderByDescending(os => os.Length).First(os => os.Length > 0);
            var identity = candidates.Select(o => o.Id).ToArray(); var part = candidates[0].PartName; var layer = candidates[0].LayerId;
            StoryObject[] Current() => p.Slides.Where(s => s.PartName == part).SelectMany(s => layer.Length == 0 ? s.Objects : s.Layers.Single(l => l.Id == layer).Objects).Where(o => identity.Contains(o.Id)).ToArray();
            p.MoveObjects(Current(), 2, 3); p.AlignObjects(Current(), StoryAlignment.Top);
            if (candidates.Length >= 3) p.DistributeObjects(Current(), StoryDistribution.Horizontal);
            string? orderingLimit = null; var orderedObjects = 0;
            try { var reorder = Current().Where(o => o.CanReorder).ToArray(); if (reorder.Length > 0) { p.ReorderObjects(reorder, StoryObjectOrder.Front); orderedObjects = reorder.Length; } else orderingLimit = "Stacking is not supported for this source owner."; }
            catch (NotSupportedException e) { orderingLimit = e.Message; }
            var expected = Current().Select(o => (o.Id, o.X, o.Y, o.Width, o.Height)).ToArray();
            var path = Save(p, "corpus-" + corpus.Count.ToString("00")); var reopened = StoryProject.Open(path);
            foreach (var item in expected)
            {
                var raw = Raw(path, item.Id, part); var loc = raw.Elements().Single(e => e.Name.LocalName == "loc");
                Near(Math.Min(N(loc, "l"), N(loc, "r")), item.X); Near(Math.Min(N(loc, "t"), N(loc, "b")), item.Y);
                var actual = reopened.Slides.Single(s => s.PartName == part).Objects.Concat(reopened.Slides.Single(s => s.PartName == part).Layers.SelectMany(l => l.Objects)).Single(o => o.Id == item.Id);
                Near(actual.X, item.X); Near(actual.Y, item.Y);
            }
            using (var z1 = ZipFile.OpenRead(source)) using (var z2 = ZipFile.OpenRead(path))
                foreach (var entry in z1.Entries.Where(e => e.FullName != part)) Require(Bytes(entry).SequenceEqual(Bytes(z2.GetEntry(entry.FullName)!)), "Untouched member changed");
            while (p.CanUndo) p.Undo(); var restoredPath = Save(p, "restored-" + corpus.Count.ToString("00")); Require(Hash(restoredPath) == hash, "Batch undo failed exact package restoration");
            Require(Hash(source) == hash, "Original project changed");
            File.Delete(path); File.Delete(restoredPath);
            corpus.Add(new { source, moved_objects = candidates.Length, ordered_objects = orderedObjects, ordering_limit = orderingLimit, source_unchanged = true });
        });
    }
}
var report = new { timestamp_utc = DateTimeOffset.UtcNow, core_sha256 = Hash(typeof(StoryProject).Assembly.Location), passed = cases.Count - failures, failed = failures, cases, corpus,
    limitations = "Source-backed object arrangement and package checks only. Native Storyline acceptance, full group/state transforms, pointer behavior and runtime interactions remain separate gates." };
CorpusPaths.WriteAllText(Path.Combine(root, "docs", "object-arrangement-v012-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine(JsonSerializer.Serialize(report)); Environment.ExitCode = failures == 0 ? 0 : 1;

static double N(XElement e, string a) => double.Parse(e.Attribute(a)!.Value, System.Globalization.CultureInfo.InvariantCulture);
static XElement Raw(string path, string id, string part = "story/slides/slide.xml") { using var z = ZipFile.OpenRead(path); using var stream = z.GetEntry(part)!.Open(); return XDocument.Load(stream).Descendants().Single(e => (string?)e.Attribute("g") == id); }
static string[] RootOrder(string path) { using var z = ZipFile.OpenRead(path); using var stream = z.GetEntry("story/slides/slide.xml")!.Open(); return XDocument.Load(stream).Root!.Element("shapeLst")!.Elements().Where(e => e.Attribute("parentG") == null).OrderBy(e => N(e, "zOrder")).Select(e => (string)e.Attribute("g")!).ToArray(); }
static byte[] Bytes(ZipArchiveEntry entry) { using var s = entry.Open(); using var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); }
static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
static void Fixture(string path, bool unsupported = false, bool flipFirst = false, bool rotatedFirst = false, bool referenceOnlyChild = false)
{
    XElement Shape(string id, double x, double y, double w, double h, int z) => new("shape", new XAttribute("g", id), new XAttribute("name", id), new XAttribute("zOrder", z), new XElement("loc", new XAttribute("l", x), new XAttribute("t", y), new XAttribute("r", x + w), new XAttribute("b", y + h)), new XElement("text", id), new XElement("plain", id));
    var a = Shape("A", 10, 20, 20, 10, 0); a.Add(XElement.Parse("<unknown preserve='yes'><value>original</value></unknown>"));
    if (flipFirst) { a.Element("loc")!.SetAttributeValue("l", 30); a.Element("loc")!.SetAttributeValue("r", 10); }
    if (rotatedFirst) a.SetAttributeValue("rot", 45);
    var hidden = Shape("hidden", 45, 85, 20, 20, 15); hidden.SetAttributeValue("initState", "Hidden");
    var group = new XElement("group", new XAttribute("g", "group"), new XAttribute("name", "Group"), new XAttribute("zOrder", 20), new XElement("childLst", new XElement("g", "child")));
    var child = Shape("child", 30, 40, 10, 10, 21); if (!referenceOnlyChild) child.SetAttributeValue("parentG", "group");
    var button = Shape("button", 240, 20, 100, 40, 30); button.Name = "btn";
    var locked = new XElement("shape", new XAttribute("g", "locked"), new XAttribute("name", "No geometry"), new XAttribute("zOrder", 40), new XElement("text", "Locked"));
    if (unsupported) locked.Attribute("zOrder")!.Remove();
    var slide = new XElement("sld", new XAttribute("g", "slide"), new XAttribute("name", "Arrangement fixture"), new XElement("shapeLst", a, Shape("B", 70, 70, 30, 20, 5), Shape("C", 190, 160, 10, 40, 10), hidden, group, child, button, locked), new XElement("sldLayerLst", new XElement("sldLayer", new XAttribute("g", "layer"), new XAttribute("name", "Layer"), new XElement("shapeLst", Shape("layer-object", 50, 40, 10, 20, 0)))));
    var story = new XElement("story", new XElement("propLst", new XElement("sz", new XAttribute("w", 720), new XAttribute("h", 540))), new XElement("sceneLst", new XElement("scene", new XAttribute("g", "scene"), new XAttribute("name", "Scene"), new XElement("sldIdLst", new XElement("sldId", "rId1")))));
    using var file = File.Create(path); using var z = new ZipArchive(file, ZipArchiveMode.Create);
    void Add(string name, string content) { var entry = z.CreateEntry(name); using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false)); writer.Write(content); }
    Add("story/story.xml", story.ToString()); Add("story/_rels/story.xml.rels", "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rId1' Target='slides/slide.xml' Type='slide'/></Relationships>"); Add("story/slides/slide.xml", slide.ToString()); Add("opaque.bin", "preserved\0bytes");
}
