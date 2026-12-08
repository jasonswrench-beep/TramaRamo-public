using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using TramaRamo.Core;

var projectRoot = Path.GetFullPath(args[0]);
var temporary = Path.Combine(Path.GetTempPath(), "StoryCanvasSlideCreationChecks", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(temporary);
var cases = new List<object>(); var corpus = new List<object>(); var failures = 0; var serial = 0;
const string SceneId = "11111111-1111-4111-8111-111111111111", EmptyId = "22222222-2222-4222-8222-222222222222", LayoutId = "33333333-3333-4333-8333-333333333333";
const string Story = "story/story.xml", Rels = "story/_rels/story.xml.rels", Types = "[Content_Types].xml", SourceSlide = "story/slides/one.xml", LayoutPart = "story/slideLayouts/blank.xml", MasterPart = "story/slideMasters/base.xml";
const string RootXml = "<?xml version='1.0' encoding='utf-8'?>\r\n<story pG='11111111-1111-4111-8111-111111111111' keep = 'exact'><propLst><sz w='960' h='540'/></propLst><sceneLst><scene g='11111111-1111-4111-8111-111111111111' name='First scene'><sldIdLst><sldId>r1</sldId><!--keep--></sldIdLst></scene><scene g='22222222-2222-4222-8222-222222222222' name='Empty scene'><sldIdLst /></scene></sceneLst><opaque><![CDATA[unknown <source>]]></opaque></story>";
byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
string Hash(string path) { using var stream = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(stream)); }
void Require(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
void Reject(Action action) { try { action(); } catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException or IOException or System.Xml.XmlException) { return; } throw new Exception("Expected rejection"); }
void Check(string name, Action action) { try { action(); cases.Add(new { name, passed = true }); } catch (Exception e) { failures++; cases.Add(new { name, passed = false, detail = e.ToString() }); } }
StoryProject Open(Dictionary<string, byte[]>? extras = null, string? remove = null, string ns = "")
{
    var parts = new Dictionary<string, byte[]> {
        [Story] = Bytes(RootXml),
        [Rels] = Bytes("<?xml version='1.0' encoding='utf-8'?><Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships' keep = 'relationships'><Relationship Id='r1' Type='slide' Target='slides/one.xml'/><Relationship Id='theme' Type='theme' Target='theme/theme.xml'/><!--retain--></Relationships>"),
        [Types] = Bytes("<?xml version='1.0' encoding='utf-8'?><Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types' keep = 'types'><Default Extension='xml' ContentType='application/xml'/><Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/><Default Extension='bin' ContentType='application/octet-stream'/><Override PartName='/story/slides/one.xml' ContentType='application/slide+xml'/><!--retain--></Types>"),
        [SourceSlide] = Bytes("<sld g='44444444-4444-4444-8444-444444444444' name='Original' layoutG='33333333-3333-4333-8333-333333333333'><shapeLst/><opaque keep = 'original slide'/></sld>"),
        ["story/theme/theme.xml"] = Bytes("<theme name='Theme'><mstrIdLst><sldId>master</sldId></mstrIdLst></theme>"),
        ["story/theme/_rels/theme.xml.rels"] = Bytes("<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='master' Type='slideMaster' Target='../slideMasters/base.xml'/></Relationships>"),
        [MasterPart] = Bytes("<master role='Content' name='Base master'><shapeLst/></master>"),
        ["story/slideMasters/_rels/base.xml.rels"] = Bytes("<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='layout' Type='slideLayout' Target='../slideLayouts/blank.xml'/></Relationships>"),
        [LayoutPart] = Bytes("<layout g='55555555-5555-4555-8555-555555555555' internalG='33333333-3333-4333-8333-333333333333' role='Content' name='Blank'><shapeLst/><trigLst/></layout>"),
        ["unknown.bin"] = [0, 255, 42]
    };
    if (ns.Length > 0) foreach (var (part, tag) in new[] { (Story, "story"), (SourceSlide, "sld"), ("story/theme/theme.xml", "theme"), (MasterPart, "master"), (LayoutPart, "layout") })
        parts[part] = Bytes(Encoding.UTF8.GetString(parts[part]).Replace("<" + tag + " ", "<" + tag + " xmlns='" + ns + "' "));
    if (extras != null) foreach (var p in extras) parts[p.Key] = p.Value;
    if (remove != null) parts.Remove(remove);
    var path = Path.Combine(temporary, "source-" + (++serial) + ".story");
    using (var zip = ZipFile.Open(path, ZipArchiveMode.Create)) foreach (var p in parts) { using var stream = zip.CreateEntry(p.Key, CompressionLevel.NoCompression).Open(); stream.Write(p.Value); }
    return StoryProject.Open(path);
}
StoryScene Scene(StoryProject p, string id = SceneId) => p.Scenes.Single(s => s.Id == id);
string Save(StoryProject p) { var path = Path.Combine(temporary, "saved-" + (++serial) + ".story"); p.SaveCopy(path); return path; }
void Exact(StoryProject p) => Require(Hash(Save(p)) == Hash(p.FilePath), "Undo did not restore every original package byte");
XDocument Xml(StoryProject p, string part) => XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)));
void VerifySourceAndGraph(StoryProject p, StorySlide added, string output)
{
    using var before = ZipFile.OpenRead(p.FilePath); using var after = ZipFile.OpenRead(output);
    var mutable = new[] { Story, Rels, Types }.ToHashSet(StringComparer.Ordinal);
    Require(after.Entries.Count == before.Entries.Count + 1 && after.GetEntry(added.PartName) != null, "New slide added unexpected resource parts");
    foreach (var entry in before.Entries.Where(e => !mutable.Contains(e.FullName))) { using var a = entry.Open(); using var b = after.GetEntry(entry.FullName)!.Open(); Require(SHA256.HashData(a).SequenceEqual(SHA256.HashData(b)), "Unrelated source part changed: " + entry.FullName); }
    using var rr = after.GetEntry(Rels)!.Open(); var rels = XDocument.Load(rr).Root!; var link = rels.Elements().Single(e => e.Attribute("Target")?.Value == added.PartName[6..]);
    Require(link.Attribute("Type")!.Value == "slide" && link.Attribute("TargetMode") == null, "New slide link is not internal");
    using var sr = after.GetEntry(Story)!.Open(); var story = XDocument.Load(sr); Require(story.Descendants().Count(e => e.Name.LocalName == "sldId" && e.Value == link.Attribute("Id")!.Value) == 1, "New slide is not uniquely assigned");
    using var tr = after.GetEntry(Types)!.Open(); var types = XDocument.Load(tr); Require(types.Root!.Elements().Single(e => e.Attribute("PartName")?.Value == "/" + added.PartName).Attribute("ContentType")!.Value == "application/slide+xml", "New slide content type wrong");
}

Check("Blank-layout discovery proves theme/master ownership and makes no history", () =>
{
    var p = Open(); var choice = p.GetBlankSlideLayouts().Single(); Require(choice.Id == LayoutId && choice.Name == "Blank" && choice.MasterName == "Base master" && p.CanCreateBlankSlide(Scene(p)) && p.CanCreateScene() && !p.CanUndo && !p.IsDirty, "Layout eligibility or source ownership wrong"); Exact(p);
});
Check("New blank slide has independent identity, explicit package links and white empty content", () =>
{
    var p = Open(); var count = p.EntryCount; var added = p.CreateBlankSlide(Scene(p), new() { Name = "  New & <slide>  ", Index = 0 });
    Require(added.Name == "New & <slide>" && Scene(p).Slides[0].Id == added.Id && Guid.TryParse(added.Id, out _) && added.PartName != SourceSlide && p.EntryCount == count + 1, "Slide identity/order/catalog wrong");
    Require(added.Objects.Count == 0 && added.Layers.Count == 0 && added.Triggers.Count == 0 && added.InheritedObjects.Count == 0 && added.BackgroundColor == "#FFFFFFFF", "Blank slide inherited content/actions");
    var node = Xml(p, added.PartName).Root!; Require(node.Attribute("layoutG")!.Value == LayoutId && node.Element("tmProps")!.Attribute("min")!.Value == "5000" && node.Element("navData")!.Attribute("next")!.Value == "false", "Source defaults wrong");
    var ids = node.DescendantsAndSelf().Attributes().Where(a => a.Name.LocalName is "g" or "verG").Select(a => a.Value).ToArray(); Require(ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() == ids.Length && ids.All(s => Guid.TryParse(s, out var id) && id != Guid.Empty), "Owned timing IDs reused");
    var saved = Save(p); VerifySourceAndGraph(p, added, saved); Require(StoryProject.Open(saved).Slides.Any(s => s.Id == added.Id && s.Name == added.Name), "Created slide did not reopen");
    p.Undo(); Require(!p.CanUndo && p.EntryCount == count && p.Slides.Count == 1, "Creation has multiple Undo steps"); Exact(p); p.Redo(); Require(p.Slides.Any(s => s.Id == added.Id && s.PartName == added.PartName), "Redo changed identity");
});
Check("Objects created on new slides remain independently editable and survive reopen", () =>
{
    var p = Open(); var added = p.CreateBlankSlide(Scene(p), new() { Name = "Editable" });
    var text = p.CreateObject(added, new() { Text = "New content" }); p.UpdateText(text, "Revised content");
    var reopened = StoryProject.Open(Save(p)); Require(reopened.Slides.Single(s => s.Id == added.Id).Objects.Single().Text == "Revised content", "New slide content not editable/persistent");
    p.Undo(); p.Undo(); Require(p.Slides.Single(s => s.Id == added.Id).Objects.Count == 0, "Object history consumed slide creation"); p.Undo(); Exact(p);
});
Check("Created source satisfies records verified by Storyline 360 native acceptance", () =>
{
    var p = Open(); var added = p.CreateBlankSlide(Scene(p), new());
    foreach (var kind in Enum.GetValues<StoryNewObjectType>()) p.CreateObject(p.Slides.Single(s => s.Id == added.Id), new() { Type = kind, Text = "Native record regression" });
    var node = Xml(p, added.PartName).Root!;
    Require(node.Attribute("isDrawingThemeUpgraded")?.Value == "true" && node.Attribute("zoomTransDur") != null && node.Attribute("useNextTrans") != null, "Required native slide attributes absent");
    var nav = node.Element("navData")!;
    foreach (var attribute in new[] { "default", "prev", "next", "prevGesture", "nextGesture", "submit", "menu", "res", "glos", "notes", "seek", "replay", "play", "search", "ltBxClse" })
        Require(bool.TryParse(nav.Attribute(attribute)?.Value, out _), "Incomplete native navigation record: " + attribute);
    Require(node.Element("trans") != null && !node.Element("trans")!.HasAttributes, "Blank transition must use the native empty declaration");
    foreach (var appearance in node.Descendants().Where(e => e.Name.LocalName is "bg" or "bG"))
        Require(appearance.Element("lineStyle")?.Element("arrow") is { } arrow && arrow.Element("begin") != null && arrow.Element("end") != null, "Incomplete native line appearance");
    var reopened = StoryProject.Open(Save(p)); Require(reopened.Slides.Single(s => s.Id == added.Id).Objects.Count == 4, "Native metadata broke editing/save/reopen");
});
Check("New scenes own one fresh blank slide and undo both in one action", () =>
{
    var p = Open(); var count = p.EntryCount; var created = p.CreateScene("New & scene", new() { Name = "First new slide" }); var added = created.Slides.Single();
    Require(created.Id != SceneId && Guid.TryParse(created.Id, out _) && created.Name == "New & scene" && p.Scenes.Last().Id == created.Id && p.StartingSceneId == SceneId && p.EntryCount == count + 1, "Scene/slide ownership or start changed");
    var saved = Save(p); VerifySourceAndGraph(p, added, saved); Require(StoryProject.Open(saved).Scenes.Single(s => s.Id == created.Id).Slides.Single().Id == added.Id, "Scene factory failed reopen");
    p.Undo(); Require(!p.CanUndo && p.Scenes.Count == 2 && p.Slides.Count == 1, "Scene/first slide not atomic"); Exact(p); p.Redo(); Require(Scene(p, created.Id).Slides.Single().Id == added.Id, "Scene Redo lost source identities");
});
Check("Repeated insertion has fresh part/relationship/owned IDs and precise destination order", () =>
{
    var p = Open(); var a = p.CreateBlankSlide(Scene(p), new() { Name = "A" }); var b = p.CreateBlankSlide(Scene(p), new() { Name = "B", Index = 1 }); var c = p.CreateBlankSlide(Scene(p, EmptyId), new() { Name = "C" });
    Require(Scene(p).Slides.Select(s => s.Name).SequenceEqual(new[] { "Original", "B", "A" }) && Scene(p, EmptyId).Slides.Single().Id == c.Id, "Insertion crossed scene/order boundaries");
    Require(new[] { a.Id, b.Id, c.Id }.Distinct().Count() == 3 && new[] { a.PartName, b.PartName, c.PartName }.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 3, "Part or identity collision");
    var links = Xml(p, Rels).Root!.Elements().ToArray(); Require(links.Select(e => e.Attribute("Id")!.Value).Distinct().Count() == links.Length, "Relationship IDs reused");
    p.Undo(); p.Undo(); p.Undo(); Exact(p);
});
Check("Foreign, removed, question-bank and synthetic scenes cannot receive new slides", () =>
{
    var p = Open(); var foreign = StoryProject.Open(p.FilePath); Require(!p.CanCreateBlankSlide(Scene(foreign)), "Foreign target capability exposed"); Reject(() => p.CreateBlankSlide(Scene(foreign), new()));
    var empty = Scene(p, EmptyId); p.DeleteEmptyScene(empty); Reject(() => p.CreateBlankSlide(empty, new())); p.Undo(); Exact(p);
    var bank = Open(extras: new() { [Story] = Bytes(RootXml.Replace("<sldId>r1</sldId>", "").Replace("</story>", "<bankLst><scene g='bank' name='Bank'><sldIdLst><sldId>r1</sldId></sldIdLst></scene></bankLst></story>")) });
    Require(!bank.CanCreateBlankSlide(bank.Scenes.Single(s => s.IsQuestionBank)), "Question bank accepted");
    var unassigned = Open(extras: new() { [Story] = Bytes(RootXml.Replace("<sldId>r1</sldId>", "")) }); Require(!unassigned.CanCreateBlankSlide(unassigned.Scenes.Single(s => s.Id == "unassigned")), "Synthetic scene accepted");
});
Check("Current stale scene models resolve by identity after other source edits", () =>
{
    var p = Open(); var stale = Scene(p); p.RenameScene(stale, "Renamed"); var added = p.CreateBlankSlide(stale, new()); Require(added.SceneName == "Renamed" && Scene(p).Slides.Count == 2, "Stale target applied to the wrong scene"); p.Undo(); p.Undo(); Exact(p);
});
Check("Names, positions and unavailable layouts reject without disturbing Redo", () =>
{
    var p = Open(); p.RenameSlide(p.Slides[0], "Redo"); p.Undo();
    foreach (var name in new[] { "", "   ", "Bad\nname", new string('x', 256) }) { Reject(() => p.CreateBlankSlide(Scene(p), new() { Name = name })); Reject(() => p.CreateScene(name, new())); }
    foreach (var index in new[] { -2, 2 }) Reject(() => p.CreateBlankSlide(Scene(p), new() { Index = index }));
    Reject(() => p.CreateScene("Scene", new() { Index = 1 })); Reject(() => p.CreateBlankSlide(Scene(p), new() { LayoutId = Guid.NewGuid().ToString() }));
    Require(!p.IsDirty && p.PendingChanges == 0 && p.CanRedo && p.Slides.Count == 1, "Rejected creation changed source/history"); p.Redo(); Require(p.Slides[0].Name == "Redo", "Rejected creation lost Redo");
});
Check("Missing catalogs and unsupported content-type metadata disable creation", () =>
{
    var missing = Open(remove: Types); Require(!missing.CanCreateScene() && !missing.CanCreateBlankSlide(Scene(missing)), "Missing catalog accepted"); Reject(() => missing.CreateScene("Rejected", new()));
    foreach (var types in new[] { "<Types/>", "<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'><Default Extension='xml' ContentType='x'/><Default Extension='XML' ContentType='y'/></Types>", "<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'><Override PartName='/missing.xml' ContentType='x'/></Types>" })
    { var p = Open(extras: new() { [Types] = Bytes(types) }); Require(!p.CanCreateScene(), "Invalid catalog capability exposed"); Reject(() => p.CreateBlankSlide(Scene(p), new())); Require(!p.CanUndo, "Invalid catalog partly applied"); }
});
Check("Unregistered, externally linked and nonempty layouts are not blank choices", () =>
{
    var variants = new Dictionary<string, byte[]>[] {
        new() { ["story/theme/theme.xml"] = Bytes("<theme><mstrIdLst/></theme>") },
        new() { ["story/theme/_rels/theme.xml.rels"] = Bytes("<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='master' Type='slideMaster' Target='https://example.invalid/master.xml' TargetMode='External'/></Relationships>") },
        new() { [LayoutPart] = Bytes("<layout g='55555555-5555-4555-8555-555555555555' internalG='" + LayoutId + "' role='Content'><shapeLst><rect g='object' zOrder='0'><loc l='0' t='0' r='10' b='10'/></rect></shapeLst></layout>") },
        new() { [LayoutPart] = Bytes("<layout g='55555555-5555-4555-8555-555555555555' internalG='" + LayoutId + "' role='Content'><shapeLst/><trigLst><trig/></trigLst></layout>") }
    };
    foreach (var extra in variants) { var p = Open(extras: extra); Require(p.GetBlankSlideLayouts().Count == 0 && !p.CanCreateScene(), "Unsupported layout ownership/actions exposed"); Reject(() => p.CreateScene("Rejected", new())); Require(!p.CanUndo, "Unsupported layout partly applied"); }
});
Check("Duplicate layout identity or multiple content-master owners cannot be guessed", () =>
{
    var alias = Open(extras: new() { ["story/slideLayouts/alias.xml"] = Bytes("<layout g='66666666-6666-4666-8666-666666666666' internalG='" + LayoutId + "' role='Content'><shapeLst/></layout>") });
    Require(alias.GetBlankSlideLayouts().Count == 0 && !alias.CanCreateScene(), "Duplicate layout alias accepted");
    var duplicateOwner = Open(extras: new() {
        ["story/theme/theme.xml"] = Bytes("<theme><mstrIdLst><sldId>master</sldId><sldId>other</sldId></mstrIdLst></theme>"),
        ["story/theme/_rels/theme.xml.rels"] = Bytes("<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='master' Type='slideMaster' Target='../slideMasters/base.xml'/><Relationship Id='other' Type='slideMaster' Target='../slideMasters/other.xml'/></Relationships>"),
        ["story/slideMasters/other.xml"] = Bytes("<master role='Content' name='Other'><shapeLst/></master>"),
        ["story/slideMasters/_rels/other.xml.rels"] = Bytes("<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='layout' Type='slideLayout' Target='../slideLayouts/blank.xml'/></Relationships>") });
    Require(duplicateOwner.GetBlankSlideLayouts().Count == 0 && !duplicateOwner.CanCreateScene(), "Ambiguous parent master accepted");
});
Check("Creation retains inherited namespace ownership and immediate object editing", () =>
{
    var p = Open(ns: "urn:course"); var added = p.CreateScene("Namespaced", new()).Slides.Single();
    var doc = Xml(p, added.PartName); Require(doc.Root!.Name.NamespaceName == "urn:course" && doc.Descendants().All(e => e.Name.NamespaceName == "urn:course"), "Slide namespace ownership changed");
    p.CreateObject(added, new() { Text = "Owned text" }); Require(StoryProject.Open(Save(p)).Slides.Single(s => s.Id == added.Id).Objects.Single().Text == "Owned text", "Namespaced slide not editable/persistent"); p.Undo(); p.Undo(); Exact(p);
});
Check("UTF-16/BOM edited root/link/type documents retain their original encoding", () =>
{
    var template = Open(); var encoding = new UnicodeEncoding(false, true, true); var extra = new Dictionary<string, byte[]>();
    foreach (var part in new[] { Story, Rels, Types }) { var text = Encoding.UTF8.GetString(template.GetPackagePartBytes(part)).Replace("encoding='utf-8'", "encoding='utf-16'"); extra[part] = encoding.GetPreamble().Concat(encoding.GetBytes(text)).ToArray(); }
    var p = Open(extras: extra); var added = p.CreateBlankSlide(Scene(p), new() { Name = "Unicode \u03b1 slide" });
    foreach (var part in extra.Keys) Require(p.GetPackagePartBytes(part).AsSpan().StartsWith(new byte[] { 255, 254 }), "Source encoding normalized: " + part);
    Require(StoryProject.Open(Save(p)).Slides.Single(s => s.Id == added.Id).Name == "Unicode \u03b1 slide", "Unicode slide did not reopen"); p.Undo(); Exact(p);
});
Check("Outer transaction and incompatible-catalog failures preserve graph/history versions", () =>
{
    var p = Open(); var count = p.EntryCount; p.RenameSlide(p.Slides[0], "Redo"); p.Undo();
    Reject(() => p.RunTransaction(() => { var slide = p.CreateScene("Rollback", new()).Slides.Single(); p.CreateObject(slide, new() { Text = "Rollback text" }); throw new InvalidOperationException("Injected failure"); }));
    Require(p.EntryCount == count && p.Slides.Count == 1 && p.Scenes.Count == 2 && p.PendingChanges == 0 && !p.IsDirty && p.CanRedo, "Outer rollback leaked graph/identities/history"); p.Redo(); Require(p.Slides[0].Name == "Redo", "Redo was lost");
    var q = Open(extras: new() { ["unknown.unregistered"] = [1, 2, 3] }); q.RenameSlide(q.Slides[0], "Redo"); q.Undo();
    Reject(() => q.CreateBlankSlide(Scene(q), new())); Require(q.PendingChanges == 0 && q.CanRedo && q.Slides.Count == 1, "Downstream graph failure leaked additions");
});
Check("Unmapped scene-entry metadata and complex slide ownership reject insertion", () =>
{
    var p = Open(extras: new() { [Story] = Bytes(RootXml.Replace("name='First scene'", "primaryId='explicit' name='First scene'")) });
    Require(!p.CanCreateBlankSlide(Scene(p)), "Explicit entry metadata accepted"); Reject(() => p.CreateBlankSlide(Scene(p), new())); Require(!p.CanUndo, "Rejected scene target mutated history");
    var q = Open(extras: new() { [Story] = Bytes(RootXml.Replace("<sldId>r1</sldId>", "<sldId>r1</sldId><sldId>r1</sldId>")) }); Require(!q.CanCreateScene(), "Ambiguous source graph accepted");
});

if (!args.Contains("--fixtures-only"))
{
    using var baseline = JsonDocument.Parse(File.ReadAllText(Path.Combine(projectRoot, "docs/corpus-v05-check-results.json"), Encoding.UTF8));
    foreach (var item in baseline.RootElement.GetProperty("cases").EnumerateArray().Where(c => c.GetProperty("Status").GetString() == "passed"))
    {
        var source = CorpusPaths.Resolve(item.GetProperty("File").GetString()!);
        Check("Blank slide corpus: " + Path.GetFileName(source), () =>
        {
            var hash = Hash(source); var p = StoryProject.Open(source); var choices = p.GetBlankSlideLayouts(); var scene = p.Scenes.FirstOrDefault(s => p.CanCreateBlankSlide(s));
            if (choices.Count == 0 || scene == null) { Require(!p.CanCreateScene(), "Unsupported corpus project exposed new-scene creation"); Reject(() => p.CreateScene("Rejected", new())); Require(!p.CanUndo && Hash(source) == hash, "Rejected corpus mutation changed source"); corpus.Add(new { file = Path.GetFileName(source), created = false, reason = "No mapped empty content layout or source graph" }); return; }
            var count = p.EntryCount; var added = p.CreateBlankSlide(scene, new() { Name = "Created corpus slide", LayoutId = choices[0].Id }); var saved = Save(p); VerifySourceAndGraph(p, added, saved);
            Require(StoryProject.Open(saved).Slides.Single(s => s.Id == added.Id).Objects.Count == 0, "Corpus blank slide failed reopen"); p.Undo(); Require(p.EntryCount == count && !p.CanUndo, "Corpus Undo left parts"); Exact(p);
            var created = p.CreateScene("Created corpus scene", new() { LayoutId = choices[0].Id }); var first = created.Slides.Single(); p.CreateObject(first, new() { Text = "Created course content" });
            var reopened = StoryProject.Open(Save(p)); Require(reopened.Scenes.Single(s => s.Id == created.Id).Slides.Single().Objects.Single().Text == "Created course content", "Corpus scene content failed reopen");
            p.Undo(); p.Undo(); Exact(p); Require(Hash(source) == hash && !p.CanUndo, "Corpus original/history changed"); corpus.Add(new { file = Path.GetFileName(source), created = true, reason = "Blank slide and new scene save/reopen/content/Undo" });
        });
    }
}
var report = new { timestamp_utc = DateTimeOffset.UtcNow, core_sha256 = Hash(typeof(StoryProject).Assembly.Location), passed = cases.Count - failures, failed = failures, cases, corpus,
    limitations = "Existing uniquely owned empty content layouts only; original projects preserved. New slides have white background and no authored objects/actions. Native Storyline acceptance, standalone new-project creation and publishing remain separate gates." };
CorpusPaths.WriteAllText(Path.Combine(projectRoot, "docs/slide-creation-v014-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
Console.WriteLine(JsonSerializer.Serialize(new { report.passed, report.failed, errors = cases.Where(c => !(bool)c.GetType().GetProperty("passed")!.GetValue(c)!), samples = corpus.Count }));
if (failures == 0)
{
    var allowed = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "StoryCanvasSlideCreationChecks")) + Path.DirectorySeparatorChar;
    if (!Path.GetFullPath(temporary).StartsWith(allowed, StringComparison.OrdinalIgnoreCase)) throw new IOException("Unsafe slide-fixture cleanup");
    Directory.Delete(temporary, true);
}
return failures == 0 ? 0 : 1;
