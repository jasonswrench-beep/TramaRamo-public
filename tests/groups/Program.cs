using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using TramaRamo.Core;

var root = Path.GetFullPath(args.Length > 0 ? args[0] : Environment.CurrentDirectory);
var output = Path.Combine(root, "check-results", "groups-v012"); Directory.CreateDirectory(output);
var temporaryParent = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "StoryCanvasGroupChecks"));
var temporary = Path.Combine(temporaryParent, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(temporary);
var fixture = Path.Combine(output, "fixture.story"); Fixture(fixture);
var cases = new List<object>(); var inventory = new List<object>(); var failures = 0;
void Require(bool value, string message) { if (!value) throw new InvalidDataException(message); }
void Check(string name, Action action) { try { action(); cases.Add(new { name, passed = true }); } catch (Exception error) { failures++; cases.Add(new { name, passed = false, detail = error.ToString() }); } }
void Reject(Action action) { try { action(); } catch (Exception error) when (error is ArgumentException or NotSupportedException or InvalidOperationException) { return; } throw new InvalidDataException("Expected rejection"); }
void Near(double a, double b) => Require(Math.Abs(a-b) < .000001, $"Expected {b}, observed {a}");
StoryObject Item(StoryProject p, string id) => p.Slides[0].Objects.Single(o => o.Id == id);
StoryGroup Group(StoryProject p) => p.Slides[0].Groups.Single(g => g.Id == "G");
StoryObject[] Members(StoryProject p) => Group(p).MemberIds.Select(id => Item(p, id)).ToArray();
string Save(StoryProject p, string name) { var path = Path.Combine(temporary, name + ".story"); p.SaveCopy(path, true); return path; }

Check("Top-level and nested group ownership map to complete visible and hidden leaf identities", () =>
{
    var p = StoryProject.Open(fixture); var group = Group(p);
    Require(group.CanMove && group.MemberIds.SequenceEqual(new[] { "A", "B", "C" }), "Nested/hidden member ownership wrong: " + group.UnsupportedReason);
    Require(p.FindContainingGroup(Item(p, "B"))?.Id == "G" && p.FindContainingGroup(Item(p, "U")) == null, "Containing group identity wrong");
    Require(Members(p).All(o => !o.CanEditBounds) && p.CanMoveObjects(Members(p)), "Partial member mutability was enabled or complete movement unavailable");
    Require(!p.CanMoveObjects([Item(p, "A"), Item(p, "B")]), "Incomplete group could move");
    Require(p.Slides[0].Layers[0].Groups.Single().MemberIds.SequenceEqual(new[] { "L" }), "Layer group ownership missing");
});
Check("One movement translates every group/member bound once while preserving local state artwork", () =>
{
    var p = StoryProject.Open(fixture); var before = Raw(fixture); var sourceHash = Hash(fixture);
    p.MoveObjects(Members(p), 13.5, -7); var saved = Save(p, "moved"); var after = Raw(saved);
    AssertDelta(before, after, new[] { "G", "A", "N", "B", "C" }, 13.5, -7);
    Require(StateXml(before, "B") == StateXml(after, "B"), "Local state artwork changed during slide-coordinate translation");
    Require(Node(before, "U").ToString() == Node(after, "U").ToString(), "Unselected object changed");
    Require(Node(before, "G").Element("trigLst")!.ToString() == Node(after, "G").Element("trigLst")!.ToString(), "Group triggers changed");
    Require(Item(p, "A").FlipX && Item(p, "A").Width == 120 && !Item(p, "C").IsVisible, "Translation lost flip/hidden metadata");
    var reopened = StoryProject.Open(saved); Near(Group(reopened).X, 113.5); Near(Item(reopened, "B").Y, 93);
    Require(Hash(fixture) == sourceHash, "Original fixture changed");
    p.Undo(); Require(p.PendingChanges == 0 && !p.CanUndo && Hash(Save(p, "restored")) == sourceHash, "One Undo did not restore exact package bytes");
    p.Redo(); Near(Item(p, "C").X, 433.5);
});
Check("Absolute group position resolves stale models and mixed selections remain one transaction", () =>
{
    var p = StoryProject.Open(fixture); var stale = Group(p);
    p.UpdateGroupPosition(stale, 150, 130); p.UpdateGroupPosition(stale, 160, 140);
    Near(Group(p).X, 160); Near(Item(p, "B").X, 360); Near(Item(p, "B").Y, 140);
    p.Undo(); Near(Group(p).X, 150); p.Undo(); Require(!p.IsDirty, "Stale group position did not undo");
    p.MoveObjects(Members(p).Append(Item(p, "U")), 4, 5); Near(Group(p).X, 104); Near(Item(p, "U").X, 604);
    p.Undo(); Require(!p.IsDirty && !p.CanUndo, "Mixed group/simple movement was not atomic");
});
Check("Primitive shapes and feedback/input controls retain their local payload while translating", () =>
{
    foreach(var kind in new[]{"rect","roundRect","freeForm","triangle","trapezoid","cloudCallout","moon","blockArc","roundRectCallout","ovalCallout","importedVector","textEntry","feedbackTextBox","feedBackBtn","pic"})
    {
        var path=Path.Combine(output,"kind-"+kind+".story"); Fixture(path,doc=>{var node=Node(doc,"A"); node.Name=kind; node.Add(new XElement("unknownLocalPayload",new XAttribute("kind",kind),"preserve"));});
        var p=StoryProject.Open(path); Require(Group(p).CanMove,"Mapped visual kind rejected: "+kind); p.MoveObjects(Members(p),3,4);
        var saved=Save(p,"kind-"+kind); var after=Raw(saved); AssertDelta(Raw(path),after,new[]{"G","N","A","B","C"},3,4);
        Require(Node(after,"A").Element("unknownLocalPayload")!.ToString()==Node(Raw(path),"A").Element("unknownLocalPayload")!.ToString(),"Local payload changed: "+kind);
    }
});
Check("Geometry edits set explicit native ownership flags without losing other bits or state-local data", () =>
{
    var path=Path.Combine(output,"native-flags.story"); Fixture(path,doc=>
    {
        foreach(var id in new[]{"G","N","A","B","C","U"}) Node(doc,id).SetAttributeValue("state",0x40000007);
        Node(doc,"state-B").SetAttributeValue("state",32775);
    });
    var p=StoryProject.Open(path); p.MoveObjects(Members(p),2,3); var saved=Save(p,"native-flags-moved");
    foreach(var id in new[]{"G","N","A","B","C"}) Require((uint)Node(Raw(saved),id).Attribute("state")! == 0x40000207u,"Group move did not preserve unknown flags and set location: "+id);
    Require((uint)Node(Raw(saved),"state-B").Attribute("state")! == 32775,"Group movement made local state geometry explicit");
    p.UpdateBounds(Item(p,"U"),610,110,60,50); saved=Save(p,"native-flags-resized");
    Require((uint)Node(Raw(saved),"U").Attribute("state")! == 0x40000307u,"Position/size flags not set together");
    p.Undo(); p.Undo(); Require(p.PendingChanges==0 && Hash(Save(p,"native-flags-restored"))==Hash(path),"Flag changes did not undo exactly");
    var invalid=Path.Combine(output,"unsupported-flags.story"); Fixture(invalid,doc=>Node(doc,"A").SetAttributeValue("state","unmapped"));
    p=StoryProject.Open(invalid); Require(!Group(p).CanMove,"Unmapped flags enabled group mutation"); Reject(()=>p.UpdateGroupPosition(Group(p),20,20)); Require(!p.IsDirty,"Unmapped flags partly changed group");
});
Check("Incomplete, foreign, duplicate, cross-layer and out-of-range groups cannot partly mutate", () =>
{
    var p = StoryProject.Open(fixture); var other = StoryProject.Open(fixture);
    Reject(() => p.MoveObjects([Item(p, "U"), Item(p, "A")], 5, 5));
    Reject(() => p.MoveObjects(Members(p).Append(Item(p, "A")), 5, 5));
    Reject(() => p.MoveObjects(Members(p).Append(p.Slides[0].Layers[0].Objects.Single()), 5, 5));
    Reject(() => p.UpdateGroupPosition(Group(other), 50, 50));
    Reject(() => p.MoveObjects(Members(p).Append(Item(other, "U")), 5, 5));
    Reject(() => p.UpdateGroupPosition(Group(p), double.NaN, 0));
    Reject(() => p.UpdateGroupPosition(Group(p), 99999, 0));
    Require(!p.IsDirty && !p.CanUndo && !p.CanRedo && Item(p, "U").X == 600, "Rejected group command partly changed state");
});
Check("Ambiguous references, missing/repeated children and cycles remain read-only", () =>
{
    foreach (var mutation in new[] { "missing", "mismatch", "unlisted", "shared", "duplicate", "cycle" })
    {
        var path = Path.Combine(output, mutation + ".story"); Fixture(path, doc =>
        {
            var group = Node(doc, "G"); var a = Node(doc, "A");
            if (mutation == "missing") group.Element("childLst")!.Add(new XElement("g", "missing"));
            if (mutation == "mismatch") a.SetAttributeValue("parentG", "other");
            if (mutation == "unlisted") group.Element("childLst")!.Elements().First().Remove();
            if (mutation == "shared") doc.Root!.Element("shapeLst")!.Add(new XElement("group", new XAttribute("g", "other"), new XAttribute("name", "Other"), Loc(0,0,720,540), new XElement("childLst", new XElement("g", "A"))));
            if (mutation == "duplicate") group.Element("childLst")!.Add(new XElement("g", "A"));
            if (mutation == "cycle") Node(doc, "N").Element("childLst")!.Add(new XElement("g", "G"));
        });
        var p = StoryProject.Open(path); Require(!Group(p).CanMove && Group(p).UnsupportedReason.Length > 0, mutation + " was not marked read-only");
        Reject(() => p.UpdateGroupPosition(Group(p), 200, 200)); Require(!p.IsDirty && !p.CanUndo, mutation + " changed history");
    }
});
Check("Unmapped transforms, embedded/composite children and unsupported coordinates are preserved", () =>
{
    foreach (var mutation in new[] { "rotated", "mirrored", "embedded", "stateful-group", "composite", "local-child", "incomplete", "unknown" })
    {
        var path = Path.Combine(output, mutation + ".story"); Fixture(path, doc =>
        {
            var g = Node(doc, "G"); var a = Node(doc, "A");
            if (mutation == "rotated") g.SetAttributeValue("rot", 45);
            if (mutation == "mirrored") g.Element("loc")!.SetAttributeValue("r", 50);
            if (mutation == "embedded") g.Add(new XElement("shapeLst", new XElement("shape")));
            if (mutation == "stateful-group") g.Add(new XElement("stateLst", new XElement("state")));
            if (mutation == "composite") a.Add(new XElement("childLst", new XElement("g", "U")));
            if (mutation == "local-child") a.Element("loc")!.ReplaceWith(Loc(0,0,120,60));
            if (mutation == "incomplete") a.Element("loc")!.Attribute("t")!.Remove();
            if (mutation == "unknown") a.Name = "unknownGraphic";
        });
        var p = StoryProject.Open(path); Require(!Group(p).CanMove, mutation + " was unexpectedly enabled");
        Reject(() => p.UpdateGroupPosition(Group(p), 150, 150)); Require(!p.IsDirty && Hash(Save(p, "invalid-"+mutation)) == Hash(path), mutation + " changed package bytes");
    }
});
Check("No-op movement and failed transactions retain clean history and prior redo", () =>
{
    var p = StoryProject.Open(fixture); p.MoveObjects(Members(p), 0, 0); p.UpdateGroupPosition(Group(p), 100, 100);
    Require(!p.IsDirty && !p.CanUndo, "No-op group movement created history");
    p.MoveObjects(Members(p), 5, 5); p.Undo();
    Reject(() => p.RunTransaction(() => { p.MoveObjects(Members(p), 7, 0); p.MoveObjects([Item(p, "A")], 5, 0); }));
    Require(!p.IsDirty && !p.CanUndo && p.CanRedo, "Failed transaction lost redo or retained partial group coordinates");
    p.Redo(); Near(Group(p).X, 105);
});
Check("Layer groups move without touching base-group geometry or unknown ZIP content", () =>
{
    var p = StoryProject.Open(fixture); var layer = p.Slides[0].Layers[0];
    p.MoveObjects(layer.Objects, 10, 20); var saved = Save(p, "layer");
    Near(p.Slides[0].Layers[0].Groups[0].X, 60); Near(Group(p).X, 100);
    using var before = ZipFile.OpenRead(fixture); using var after = ZipFile.OpenRead(saved);
    foreach (var entry in before.Entries.Where(e => e.FullName != "story/slides/slide.xml")) Require(Bytes(entry).SequenceEqual(Bytes(after.GetEntry(entry.FullName)!)), "Unrelated package member changed");
});
Check("State-free mapped groups resize every owned base geometry and preserve flipped orientation", () =>
{
    var path = Path.Combine(output, "state-free-resize.story");
    Fixture(path, doc => doc.Descendants().Where(element => element.Name.LocalName == "stateLst").Remove());
    var sourceHash = Hash(path); var p = StoryProject.Open(path); var stale = Group(p);
    Require(p.CanResizeGroup(stale), "Closed state-free group was not resize-capable");
    p.UpdateGroupBounds(stale, 50, 50, 800, 400);
    var saved = Save(p, "state-free-resized"); var xml = Raw(saved);
    void Bounds(string id, double l, double t, double r, double b)
    {
        var loc = Node(xml, id).Elements().Single(element => element.Name.LocalName == "loc");
        Near(double.Parse(loc.Attribute("l")!.Value, CultureInfo.InvariantCulture), l);
        Near(double.Parse(loc.Attribute("t")!.Value, CultureInfo.InvariantCulture), t);
        Near(double.Parse(loc.Attribute("r")!.Value, CultureInfo.InvariantCulture), r);
        Near(double.Parse(loc.Attribute("b")!.Value, CultureInfo.InvariantCulture), b);
    }
    Bounds("G", 50, 50, 850, 450); Bounds("A", 290, 50, 50, 170);
    Bounds("N", 450, 50, 850, 450); Bounds("B", 450, 50, 650, 130); Bounds("C", 690, 290, 850, 450);
    Require(Node(xml, "A").Element("unknownLocalPayload") == null, "Unexpected fixture data appeared");
    Require(Node(xml, "G").Element("trigLst")!.ToString() == Node(Raw(path), "G").Element("trigLst")!.ToString(), "Group triggers changed");
    Require(Node(xml, "G").Element("unknown")!.ToString() == Node(Raw(path), "G").Element("unknown")!.ToString(), "Unknown group data changed");
    Require(Item(p, "A").FlipX && Item(p, "A").Width == 240, "Flipped member orientation or scaled size was lost");
    var reopened = StoryProject.Open(saved); Require(reopened.CanResizeGroup(Group(reopened)), "Saved group lost resize capability");
    Near(Group(reopened).X, 50); Near(Group(reopened).Width, 800); Near(Item(reopened, "C").Height, 160);
    Require(Hash(path) == sourceHash, "Original resize fixture changed");
    p.Undo(); Require(p.IsDirty && p.PendingChanges == 0 && !p.CanUndo && p.CanRedo && Hash(Save(p, "state-free-resize-restored")) == sourceHash, "Resize did not undo exactly");
    p.Redo(); Near(Group(p).Width, 800);
});
Check("Group resize rejects stateful, rotated, foreign and invalid ownership without partial edits", () =>
{
    var p = StoryProject.Open(fixture); var foreign = StoryProject.Open(fixture);
    Require(!p.CanResizeGroup(Group(p)), "Stateful group was resize-capable");
    Reject(() => p.UpdateGroupBounds(Group(p), 50, 50, 800, 400));
    Reject(() => p.UpdateGroupBounds(Group(foreign), 50, 50, 800, 400));
    Reject(() => p.UpdateGroupBounds(Group(p), 0, 0, double.NaN, 100));
    Reject(() => p.UpdateGroupBounds(Group(p), 0, 0, 0, 100));
    Require(!p.IsDirty && !p.CanUndo && !p.CanRedo, "Rejected resize changed project history");
    var rotated = Path.Combine(output, "rotated-member-resize.story");
    Fixture(rotated, doc => { doc.Descendants().Where(element => element.Name.LocalName == "stateLst").Remove(); Node(doc, "B").SetAttributeValue("rot", 15); });
    p = StoryProject.Open(rotated); Require(!p.CanResizeGroup(Group(p)), "Rotated member was resize-capable");
    Reject(() => p.UpdateGroupBounds(Group(p), 50, 50, 800, 400)); Require(!p.IsDirty, "Rotated-member rejection mutated the project");
});
Check("Group resize no-op preserves redo and native geometry flags are set without losing unknown bits", () =>
{
    var path = Path.Combine(output, "state-free-resize-flags.story");
    Fixture(path, doc =>
    {
        doc.Descendants().Where(element => element.Name.LocalName == "stateLst").Remove();
        foreach (var id in new[] { "G", "N", "A", "B", "C" }) Node(doc, id).SetAttributeValue("state", 0x40000007);
    });
    var p = StoryProject.Open(path); p.UpdateGroupBounds(Group(p), 50, 50, 800, 400); p.Undo();
    p.UpdateGroupBounds(Group(p), 100, 100, 400, 200);
    Require(!p.IsDirty && !p.CanUndo && p.CanRedo, "No-op resize created history or lost redo");
    p.Redo(); var saved = Save(p, "state-free-resize-flags-saved");
    foreach (var id in new[] { "G", "N", "A", "B", "C" })
        Require((uint)Node(Raw(saved), id).Attribute("state")! == 0x40000307u, "Resize flags did not preserve unknown bits: " + id);
});

if (!args.Contains("--fixtures-only"))
{
    using var baseline = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "docs/corpus-v05-check-results.json"), Encoding.UTF8));
    foreach (var sourceCase in baseline.RootElement.GetProperty("cases").EnumerateArray().Where(c => c.GetProperty("Status").GetString() == "passed"))
    {
        var source = CorpusPaths.Resolve(sourceCase.GetProperty("File").GetString()!);
        Check("Corpus groups: " + Path.GetFileName(source), () =>
        {
            var hash = Hash(source); var p = StoryProject.Open(source);
            var scopes = p.Slides.SelectMany(s => new[] { (Slide: s, Layer: "", Groups: s.Groups, Objects: s.Objects) }
                .Concat(s.Layers.Select(l => (Slide: s, Layer: l.Id, Groups: l.Groups, Objects: l.Objects)))).ToArray();
            var supported = scopes.SelectMany(s => s.Groups.Where(g => g.CanMove).Select(g => (Scope: s, Group: g))).ToArray();
            var moved = 0;
            foreach (var candidate in supported.Take(3))
            {
                var group = candidate.Group; var part = group.PartName;
                var before = Raw(source, part); var locIds = new List<string>();
                void Collect(string id) { locIds.Add(id); var n = Node(before,id); if(n.Name.LocalName == "group") foreach(var c in n.Elements().First(e=>e.Name.LocalName=="childLst").Elements()) Collect(c.Value.Trim()); }
                Collect(group.Id);
                var objects = candidate.Scope.Objects.Where(o => group.MemberIds.Contains(o.Id)).ToArray();
                Require(objects.Length == group.MemberIds.Count && p.CanMoveObjects(objects), "Corpus complete selection rejected");
                p.MoveObjects(objects, 7, -3);
                var saved = Save(p, "corpus"); var after = Raw(saved, part); AssertDelta(before, after, locIds, 7, -3);
                foreach(var id in group.MemberIds) Require(StateXml(before,id) == StateXml(after,id), "Corpus local state artwork changed");
                var reopened = StoryProject.Open(saved); var slide = reopened.Slides.Single(s=>s.PartName==part);
                var reopenedGroup = (group.LayerId.Length==0 ? slide.Groups : slide.Layers.Single(l=>l.Id==group.LayerId).Groups).Single(g=>g.Id==group.Id);
                Require(reopenedGroup.CanMove && reopenedGroup.MemberIds.SequenceEqual(group.MemberIds), "Saved group ownership changed");
                Near(reopenedGroup.X, group.X+7); p.Undo(); Require(p.PendingChanges == 0 && !p.CanUndo, "Corpus group move needed multiple undos");
                File.Delete(saved); moved++;
            }
            Require(Hash(source) == hash, "Corpus source changed");
            inventory.Add(new { file = source, root_groups = scopes.Sum(s=>s.Groups.Count), movable_groups = supported.Length, moved,
                unsupported = scopes.SelectMany(s=>s.Groups).Where(g=>!g.CanMove).GroupBy(g=>g.UnsupportedReason).ToDictionary(g=>g.Key,g=>g.Count()), source_sha256 = hash });
        });
    }
}
var report = new { timestamp_utc = DateTimeOffset.UtcNow, core_sha256 = Hash(typeof(StoryProject).Assembly.Location), passed = cases.Count-failures, failed = failures, cases, corpus = inventory,
    limitations = "Existing top-level source groups with unique matching child/parent references and supported slide-coordinate bounds only. Translation preserves local state artwork. Coordinated resize is limited to state-free non-inherited mapped members without rotated or embedded ownership; stateful resize, grouping/ungrouping, native acceptance and OS input remain separate work." };
CorpusPaths.WriteAllText(Path.Combine(root, "docs/group-geometry-v012-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8);
Console.WriteLine(JsonSerializer.Serialize(new { report.passed, report.failed, errors = cases.Where(c=>!(bool)c.GetType().GetProperty("passed")!.GetValue(c)!), corpus_projects = inventory.Count }));
if (failures == 0)
{
    if (!Path.GetFullPath(temporary).StartsWith(temporaryParent+Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("Unsafe group test cleanup target");
    Directory.Delete(temporary, true);
}
return failures == 0 ? 0 : 1;

static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
static byte[] Bytes(ZipArchiveEntry entry) { using var s=entry.Open(); using var m=new MemoryStream(); s.CopyTo(m); return m.ToArray(); }
static XDocument Raw(string path,string part="story/slides/slide.xml") { using var z=ZipFile.OpenRead(path); using var s=z.GetEntry(part)!.Open(); return XDocument.Load(s); }
static XElement Node(XDocument doc,string id) => doc.Descendants().Single(e=>(string?)e.Attribute("g")==id);
static string StateXml(XDocument doc,string id) => Node(doc,id).Elements().FirstOrDefault(e=>e.Name.LocalName=="stateLst")?.ToString() ?? "";
static void AssertDelta(XDocument before,XDocument after,IEnumerable<string> ids,double dx,double dy)
{
    foreach(var id in ids)
    {
        var a=Node(before,id).Elements().Single(e=>e.Name.LocalName=="loc"); var b=Node(after,id).Elements().Single(e=>e.Name.LocalName=="loc");
        foreach(var key in new[]{"l","t","r","b"})
            if(Math.Abs(double.Parse(b.Attribute(key)!.Value,CultureInfo.InvariantCulture)-double.Parse(a.Attribute(key)!.Value,CultureInfo.InvariantCulture)-(key is "l" or "r" ? dx : dy))>.000001) throw new InvalidDataException("Wrong translated coordinate: "+id+"/"+key);
    }
}
static XElement Loc(double l,double t,double r,double b)=>new("loc",new XAttribute("l",l),new XAttribute("t",t),new XAttribute("r",r),new XAttribute("b",b));
static void Fixture(string path,Action<XDocument>? mutate=null)
{
    XElement Shape(string kind,string id,XElement loc,string text)=>new(kind,new XAttribute("g",id),new XAttribute("name",id),new XAttribute("zOrder",0),loc,new XElement("text",text),new XElement("plain",text));
    XElement Group(string id,XElement loc,params string[] children)=>new("group",new XAttribute("g",id),new XAttribute("name",id+" group"),new XAttribute("zOrder",0),new XAttribute("rot",-1),loc,new XElement("childLst",children.Select(c=>new XElement("g",c))));
    var g=Group("G",Loc(100,100,500,300),"A","N"); g.Add(new XElement("trigLst",new XElement("trig",new XAttribute("action","preserve"))),new XElement("unknown","retained"));
    var a=Shape("shape","A",Loc(220,100,100,160),"First"); a.SetAttributeValue("parentG","G");
    var n=Group("N",Loc(300,100,500,300),"B","C"); n.SetAttributeValue("parentG","G");
    var b=Shape("btn","B",Loc(300,100,400,140),"Button"); b.SetAttributeValue("parentG","N");
    b.Add(new XElement("stateLst",new XElement("state",new XAttribute("name","Normal"),new XAttribute("defG","state-B"),new XElement("shapeLst",Shape("btn","state-B",Loc(0,0,100,40),"Button")))));
    var c=Shape("shape","C",Loc(420,220,500,300),"Hidden"); c.SetAttributeValue("parentG","N"); c.SetAttributeValue("initState","Hidden");
    var layerShape=Shape("shape","L",Loc(60,60,120,100),"Layer"); layerShape.SetAttributeValue("parentG","LG");
    var slide=new XDocument(new XElement("sld",new XAttribute("g","slide"),new XAttribute("name","Groups"),new XElement("shapeLst",g,a,n,b,c,Shape("shape","U",Loc(600,100,640,140),"Independent")),new XElement("sldLayerLst",new XElement("sldLayer",new XAttribute("g","layer"),new XAttribute("name","Layer"),new XElement("shapeLst",Group("LG",Loc(50,50,200,150),"L"),layerShape)))));
    mutate?.Invoke(slide);
    using var file=File.Create(path); using var z=new ZipArchive(file,ZipArchiveMode.Create);
    void Add(string name,string text) { var e=z.CreateEntry(name); using var w=new StreamWriter(e.Open(),new UTF8Encoding(false)); w.Write(text); }
    Add("story/story.xml","<story><propLst><sz w='720' h='540'/></propLst><sceneLst><scene g='scene' name='Scene'><sldIdLst><sldId>rId1</sldId></sldIdLst></scene></sceneLst></story>");
    Add("story/_rels/story.xml.rels","<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rId1' Target='slides/slide.xml' Type='slide'/></Relationships>");
    Add("story/slides/slide.xml",slide.ToString()); Add("unknown.bin","Unchanged\0member");
}
