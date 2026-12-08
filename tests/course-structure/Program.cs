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
Check("Slide copies preserve content, notes, background and media while replacing owned identities", () =>
{
    var p = Open(); var source = p.CreateBlankSlide(Scene(p), new() { Name = "Original content" });
    p.CreateObject(source, new() { Text = "Authored content", X = 40, Y = 70 });
    source = p.Slides.Single(s => s.Id == source.Id); var original = p.GetPackagePartBytes(source.PartName);
    var added = p.DuplicateSlide(source);
    Require(added.Name == "Original content copy" && added.Id != source.Id && added.PartName != source.PartName, "Copy identity/name wrong");
    Require(p.GetPackagePartBytes(source.PartName).SequenceEqual(original), "Duplication edited the source slide");
    Require(added.Objects.Single().Text == "Authored content" && added.Objects.Single().Id != source.Objects.Single().Id && added.Objects.Single().X == 40 && added.Objects.Single().Y == 70, "Content was lost or moved");
    var beforeIds = Xml(p, source.PartName).Descendants().Attributes().Where(a => a.Name.LocalName is "g" or "verG").Select(a => a.Value).ToHashSet();
    var afterIds = Xml(p, added.PartName).Descendants().Attributes().Where(a => a.Name.LocalName is "g" or "verG").Select(a => a.Value).ToArray();
    Require(afterIds.All(id => !beforeIds.Contains(id)) && afterIds.Distinct().Count() == afterIds.Length, "Owned IDs shared by duplicates");
    var reopened = StoryProject.Open(Save(p)); Require(reopened.Slides.Single(s => s.Id == added.Id).Objects.Single().Text == "Authored content", "Duplicate failed reopen");
    p.Undo(); Require(p.Slides.All(s => s.Id != added.Id), "Duplicate Undo failed"); p.Redo(); Require(p.Slides.Any(s => s.Id == added.Id), "Redo changed identity");
    while (p.CanUndo) p.Undo(); Exact(p);
});
Check("Default and explicit duplicate insertion positions stay within the chosen scene", () =>
{
    var p = Open(); var a = p.DuplicateSlide(p.Slides.Single()); var b = p.DuplicateSlide(p.Slides.First(), Scene(p, EmptyId), new() { Name = "Elsewhere", Index = 0 });
    Require(Scene(p).Slides.Select(s => s.Name).SequenceEqual(new[] { "Original", "Original copy" }) && Scene(p, EmptyId).Slides.Single().Id == b.Id, "Duplicate destination/order wrong");
    var c = p.DuplicateSlide(a, Scene(p), new() { Name = "First", Index = 0 }); Require(Scene(p).Slides.First().Id == c.Id, "Explicit duplicate index ignored");
    Reject(() => p.DuplicateSlide(a, Scene(p), new() { Index = -2 })); Reject(() => p.DuplicateSlide(a, Scene(p), new() { Index = 100 }));
    Reject(() => p.DuplicateSlide(a, Scene(p), new() { Name = " " }));
    while (p.CanUndo) p.Undo(); Exact(p);
});
Check("Nonblank layouts are retained without requiring an eligible blank layout", () =>
{
    var p = Open(extras: new() { [LayoutPart] = Bytes("<layout g='55555555-5555-4555-8555-555555555555' internalG='33333333-3333-4333-8333-333333333333' role='Content' name='Artwork'><shapeLst><shape g='art'/></shapeLst></layout>") });
    Require(!p.CanCreateScene() && p.CanDuplicateSlide(p.Slides.Single()), "Duplicate incorrectly requires an empty layout");
    var added = p.DuplicateSlide(p.Slides.Single()); Require(Xml(p, added.PartName).Root!.Attribute("layoutG")!.Value == LayoutId, "Shared layout changed"); p.Undo(); Exact(p);
});
Check("Media relationships use independent part ownership and retain exact shared payload bytes", () =>
{
    const string rel = "story/slides/_rels/one.xml.rels";
    var p = Open(extras: new() { [rel] = Bytes("<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships' keep = 'exact'><Relationship Id='image' Type='media' Target='../media/picture.bin'/></Relationships>"), ["story/media/picture.bin"] = [1, 2, 3, 255] });
    var source = p.Slides.Single(); var before = p.EntryCount; var added = p.DuplicateSlide(source); var copiedRel = "story/slides/_rels/" + Path.GetFileName(added.PartName) + ".rels";
    Require(p.EntryCount == before + 2 && p.GetPackagePartBytes(copiedRel).SequenceEqual(p.GetPackagePartBytes(rel)) && p.GetPackagePartBytes("story/media/picture.bin").SequenceEqual(new byte[] { 1, 2, 3, 255 }), "Media link/payload changed");
    var path = Save(p); using var zip = ZipFile.OpenRead(path); Require(zip.Entries.Count(e => e.FullName.StartsWith("story/media/")) == 1, "Shared media unnecessarily copied");
    p.Undo(); Exact(p);
});
Check("Unknown or external slide relationships reject without changes or lost Redo", () =>
{
    foreach (var link in new[] { "<Relationship Id='x' Type='media' Target='https://example.com/a' TargetMode='External'/>", "<Relationship Id='x' Type='slide' Target='one.xml'/>", "<Relationship Id='x' Type='media' Target='../media/missing.bin'/>" })
    {
        var p = Open(extras: new() { ["story/slides/_rels/one.xml.rels"] = Bytes("<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>" + link + "</Relationships>") });
        p.RenameSlide(p.Slides.Single(), "Redo"); p.Undo(); Require(!p.CanDuplicateSlide(p.Slides.Single()), "Unmapped relationships exposed duplication"); Reject(() => p.DuplicateSlide(p.Slides.Single())); Require(!p.IsDirty && p.CanRedo, "Rejected clone lost Redo/source");
    }
});
Check("Triggers, layers, quiz, groups and unknown identity declarations cannot be silently cloned", () =>
{
    foreach (var extra in new[] { "<trigLst><trig g='88888888-8888-4888-8888-888888888888'/></trigLst>", "<sldLayerLst><sldLayer g='88888888-8888-4888-8888-888888888888'><shapeLst/></sldLayer></sldLayerLst>", "<future g='88888888-8888-4888-8888-888888888888'/>" })
    {
        var p = Open(extras: new() { [SourceSlide] = Bytes("<sld g='44444444-4444-4444-8444-444444444444' name='Unmapped'><shapeLst/>" + extra + "</sld>") });
        Require(!p.CanDuplicateSlide(p.Slides.Single()), "Unmapped identity/interaction accepted"); Reject(() => p.DuplicateSlide(p.Slides.Single())); Require(!p.CanUndo, "Unsupported clone partly applied");
    }
    var quiz = Open(extras: new() { [SourceSlide] = Bytes("<sld g='44444444-4444-4444-8444-444444444444' layoutType='Quiz Questions'><shapeLst/></sld>") }); Require(!quiz.CanDuplicateSlide(quiz.Slides.Single()), "Quiz source accepted");
});
Check("Owned exact attribute references remap but embedded reference strings reject", () =>
{
    var p = Open(extras: new() { [SourceSlide] = Bytes("<sld g='44444444-4444-4444-8444-444444444444' ownerG='44444444-4444-4444-8444-444444444444' name='Self'><shapeLst/></sld>") });
    var added = p.DuplicateSlide(p.Slides.Single()); Require(Xml(p, added.PartName).Root!.Attribute("ownerG")!.Value == added.Id, "Self reference did not follow new identity");
    var bad = Open(extras: new() { [SourceSlide] = Bytes("<sld g='44444444-4444-4444-8444-444444444444' ref='prefix:44444444-4444-4444-8444-444444444444'><shapeLst/></sld>") });
    Require(!bad.CanDuplicateSlide(bad.Slides.Single()), "Embedded source reference accepted");
});
Check("Scene duplication preserves slide names and order with one atomic Undo action", () =>
{
    var p = Open(); p.CreateBlankSlide(Scene(p), new() { Name = "Second slide" }); var originals = Scene(p).Slides.ToArray(); var before = p.PendingChanges;
    var copy = p.DuplicateScene(Scene(p), "Scene copy"); Require(p.Scenes[1].Id == copy.Id && copy.Slides.Select(s => s.Name).SequenceEqual(originals.Select(s => s.Name)) && copy.Slides.All(s => originals.All(o => o.Id != s.Id)), "Scene clone order/name/identity wrong");
    Require(p.StartingSceneId == SceneId, "Scene duplicate changed start or has multiple Undo steps");
    var ids = copy.Slides.Select(s => s.Id).ToArray(); Require(StoryProject.Open(Save(p)).Scenes.Single(s => s.Id == copy.Id).Slides.Select(s => s.Id).SequenceEqual(ids), "Scene copy failed reopen");
    p.Undo(); Require(p.Scenes.All(s => s.Id != copy.Id) && p.Slides.Count == 2, "Scene Undo incomplete"); p.Redo(); Require(p.Scenes.Single(s => s.Id == copy.Id).Slides.Select(s => s.Id).SequenceEqual(ids), "Scene Redo changed identities");
    while (p.CanUndo) p.Undo(); Exact(p);
});
Check("A mixed unsupported scene rejects before adding any scene or slide", () =>
{
    var p = Open(); var second = p.CreateBlankSlide(Scene(p), new()); var bytes = Bytes("<sld g='" + second.Id + "'><shapeLst/><trigLst><trig g='88888888-8888-4888-8888-888888888888'/></trigLst></sld>");
    p.ApplyPackageChanges(new Dictionary<string, byte[]> { [second.PartName] = bytes }, new Dictionary<string, byte[]>(), []);
    var count = p.EntryCount; var history = p.PendingChanges; Require(!p.CanDuplicateScene(Scene(p)), "Mixed scene capability accepted"); Reject(() => p.DuplicateScene(Scene(p))); Require(p.EntryCount == count && p.PendingChanges == history && p.Scenes.Count == 2, "Rejected scene leaked parts");
});
Check("Deleting a content slide removes its source graph while retaining shared media", () =>
{
    var p = Open(); var added = p.DuplicateSlide(p.Slides.Single()); p.CreateObject(added, new() { Text = "Disposable content" }); var before = p.EntryCount;
    Require(p.CanDeleteSlide(added), "Independent nonlast slide cannot delete"); p.DeleteSlide(added); Require(p.EntryCount == before - 1 && p.Slides.All(s => s.Id != added.Id), "Slide remained in source graph");
    var reopened = StoryProject.Open(Save(p)); Require(reopened.Slides.Count == 1, "Deleted slide reappeared"); p.Undo(); Require(p.Slides.Single(s => s.Id == added.Id).Objects.Single().Text == "Disposable content", "Undo lost slide content");
    p.Redo(); Require(p.Slides.Count == 1, "Delete Redo failed"); while (p.CanUndo) p.Undo(); Exact(p);
});
Check("Deleting a populated scene removes all its slides together and restores exact content", () =>
{
    var p = Open(); var a = p.CreateBlankSlide(Scene(p, EmptyId), new() { Name = "A" }); var b = p.CreateBlankSlide(Scene(p, EmptyId), new() { Name = "B" }); p.CreateObject(b, new() { Text = "Keep through Undo" }); var before = p.EntryCount;
    p.DeleteScene(Scene(p, EmptyId)); Require(p.Scenes.Count == 1 && p.EntryCount == before - 2 && p.Slides.Count == 1, "Scene removal incomplete");
    Require(StoryProject.Open(Save(p)).Scenes.Count == 1, "Deleted scene reappeared"); p.Undo(); Require(Scene(p, EmptyId).Slides.Select(s => s.Id).SequenceEqual(new[] { a.Id, b.Id }) && p.Slides.Single(s => s.Id == b.Id).Objects.Single().Text == "Keep through Undo", "Scene delete Undo lost order/content");
    while (p.CanUndo) p.Undo(); Exact(p);
});
Check("Last starting slide, starting scene and fallback first scene remain usable", () =>
{
    var p = Open(); Require(!p.CanDeleteSlide(p.Slides.Single()) && !p.CanDeleteScene(Scene(p)), "Starting content deletion enabled"); Reject(() => p.DeleteSlide(p.Slides.Single())); Reject(() => p.DeleteScene(Scene(p)));
    foreach (var start in new[] { "", "missing" })
    {
        var root = start.Length == 0 ? RootXml.Replace(" pG='" + SceneId + "'", "") : RootXml.Replace("pG='" + SceneId + "'", "pG='missing'");
        var fallback = Open(extras: new() { [Story] = Bytes(root) }); Require(!fallback.CanDeleteScene(Scene(fallback)) && !fallback.CanDeleteSlide(fallback.Slides.Single()), "Fallback first scene lost entry");
    }
    Require(!p.CanUndo && !p.IsDirty, "Start guards changed history"); Exact(p);
});
Check("External GUID references, embedded scripts and alternate package owners block deletion", () =>
{
    foreach (var reference in new[] { "<future ref='44444444-4444-4444-8444-444444444444'/>", "<script><![CDATA[go('44444444-4444-4444-8444-444444444444')]]></script>" })
    {
        var p = Open(extras: new() { [Story] = Bytes(RootXml.Replace("</story>", reference + "</story>")) }); p.CreateBlankSlide(Scene(p), new()); var original = p.Slides.First(); var history = p.PendingChanges;
        Require(!p.CanDeleteSlide(original), "Referenced slide exposed deletion"); Reject(() => p.DeleteSlide(original)); Require(p.PendingChanges == history && p.Slides.Count == 2, "Blocked deletion changed history");
    }
    var alternate = Open(extras: new() { ["_rels/.rels"] = Bytes("<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='alternate' Type='slide' Target='story/slides/one.xml'/></Relationships>") }); alternate.CreateBlankSlide(Scene(alternate), new()); Require(!alternate.CanDeleteSlide(alternate.Slides.First()), "Alternate package owner lost");
});
Check("Foreign and removed slide/scene models reject; stale owned models still resolve", () =>
{
    var p = Open(); var foreign = StoryProject.Open(p.FilePath); Require(!p.CanDuplicateSlide(foreign.Slides.Single()) && !p.CanDeleteScene(Scene(foreign, EmptyId)), "Foreign capabilities enabled");
    Reject(() => p.DuplicateSlide(foreign.Slides.Single())); Reject(() => p.DeleteScene(Scene(foreign, EmptyId)));
    var stale = p.Slides.Single(); var copy = p.DuplicateSlide(stale); p.DeleteSlide(copy); Require(!p.CanDuplicateSlide(copy), "Removed source accepted");
    p.RenameSlide(stale, "Stale updated"); var clone = p.DuplicateSlide(stale); Require(clone.Name == "Stale updated copy", "Stale model used stale content");
});
Check("Outer failure restores source, dirty state and Redo across duplication/deletion", () =>
{
    var p = Open(); p.RenameSlide(p.Slides.Single(), "Redo"); p.Undo();
    Reject(() => p.RunTransaction(() => { var copy = p.DuplicateScene(Scene(p)); p.DeleteScene(copy); throw new InvalidOperationException("injected"); }));
    Require(p.Slides.Count == 1 && p.Scenes.Count == 2 && !p.IsDirty && !p.CanUndo && p.CanRedo, "Rollback damaged source/history"); Exact(p); p.Redo(); Require(p.Slides.Single().Name == "Redo", "Rollback lost Redo");
});
Check("Namespaced and UTF-16 slide copies preserve source encoding and independent XML", () =>
{
    var p = Open(ns: "urn:storycanvas:fixture"); var copy = p.DuplicateSlide(p.Slides.Single()); Require(Xml(p, copy.PartName).Root!.Name.NamespaceName == "urn:storycanvas:fixture", "Source namespace lost"); p.Undo(); Exact(p);
    var utf16 = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("<?xml version='1.0' encoding='utf-16'?><sld g='44444444-4444-4444-8444-444444444444' name='Unicode'><shapeLst/></sld>")).ToArray();
    var u = Open(extras: new() { [SourceSlide] = utf16 }); var c = u.DuplicateSlide(u.Slides.Single()); Require(u.GetPackagePartBytes(c.PartName).Take(2).SequenceEqual(new byte[] { 255, 254 }), "UTF-16 BOM lost"); Require(StoryProject.Open(Save(u)).Slides.Any(s => s.Id == c.Id), "UTF-16 copy failed reopen"); u.Undo(); Exact(u);
});

if (!args.Contains("--fixtures-only"))
{
    using var baseline = JsonDocument.Parse(File.ReadAllText(Path.Combine(projectRoot, "docs/corpus-v05-check-results.json"), Encoding.UTF8));
    foreach (var item in baseline.RootElement.GetProperty("cases").EnumerateArray().Where(c => c.GetProperty("Status").GetString() == "passed"))
    {
        var path = CorpusPaths.Resolve(item.GetProperty("File").GetString()!);
        Check("Course structure corpus: " + Path.GetFileName(path), () =>
        {
            var hash = Hash(path); var p = StoryProject.Open(path); var eligible = p.Slides.Where(s => p.CanDuplicateSlide(s)).Take(2).ToArray(); var sampled = 0;
            foreach (var source in eligible)
            {
                var sourceBytes = p.GetPackagePartBytes(source.PartName); var copy = p.DuplicateSlide(source); var output = Save(p);
                var reopened = StoryProject.Open(output); var result = reopened.Slides.Single(s => s.Id == copy.Id);
                Require(result.Objects.Count == source.Objects.Count && result.Notes == source.Notes && result.BackgroundColor == source.BackgroundColor, "Corpus duplicate changed content/notes/background");
                Require(result.Objects.Select(o => o.Text).SequenceEqual(source.Objects.Select(o => o.Text)), "Corpus duplicate lost text/order");
                using (var before = ZipFile.OpenRead(path)) using (var after = ZipFile.OpenRead(output))
                    foreach (var entry in before.Entries.Where(e => e.FullName is not (Story or Rels or Types)))
                    { using var a = entry.Open(); using var b = after.GetEntry(entry.FullName)!.Open(); Require(SHA256.HashData(a).SequenceEqual(SHA256.HashData(b)), "Unrelated corpus package member changed: " + entry.FullName); }
                Require(p.GetPackagePartBytes(source.PartName).SequenceEqual(sourceBytes), "Corpus source slide edited");
                p.DeleteSlide(copy); Require(p.Slides.All(s => s.Id != copy.Id), "Independent copy could not delete"); p.Undo(); p.Undo(); Exact(p); sampled++;
            }
            Require(Hash(path) == hash && !p.CanUndo && !p.IsDirty, "Corpus source/history changed");
            corpus.Add(new { file = Path.GetFileName(path), slides = p.Slides.Count, duplicated_deleted = sampled });
        });
    }
}
var report = new { timestamp_utc = DateTimeOffset.UtcNow, core_sha256 = Hash(typeof(StoryProject).Assembly.Location), passed = cases.Count - failures, failed = failures, cases, corpus,
    limitations = "Independent simple content slide/scene duplication; guarded slide/nonstarting-scene deletion. Core checks do not certify native behavior; see the separate native-storyline360-v015-results.json workflow proof. Trigger/layer/state/group/quiz duplication is unsupported; shared media retained." };
CorpusPaths.WriteAllText(Path.Combine(projectRoot, "docs/course-structure-v015-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
Console.WriteLine(JsonSerializer.Serialize(report));
return failures == 0 ? 0 : 1;
