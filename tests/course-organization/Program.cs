using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using TramaRamo.Core;

var projectRoot = Path.GetFullPath(args.Length > 0 ? args[0] : Environment.CurrentDirectory);
var temporary = Path.Combine(Path.GetTempPath(), "StoryCanvasCourseOrganization", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(temporary);
var cases = new List<object>(); var corpus = new List<object>(); var failures = 0; var serial = 0;
const string One = "11111111-1111-4111-8111-111111111111", Two = "22222222-2222-4222-8222-222222222222", Empty = "33333333-3333-4333-8333-333333333333";
const string RootPart = "story/story.xml";
const string Story = "<?xml version='1.0' encoding='utf-8'?>\r\n<story pG='11111111-1111-4111-8111-111111111111' keep = 'exact'><propLst><sz w='720' h='540'/></propLst><sceneLst><!--leading--><scene g='11111111-1111-4111-8111-111111111111' verG='aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa' name='Alpha' extra='original'><sldIdLst><sldId>r1</sldId><!--between--><sldId>r2</sldId></sldIdLst><opaque keep = 'verbatim'/></scene><!--separator--><scene g='22222222-2222-4222-8222-222222222222' name='Beta'><sldIdLst><sldId>r3</sldId></sldIdLst></scene><scene g='33333333-3333-4333-8333-333333333333' name='Empty'><sldIdLst /></scene></sceneLst><opaque><![CDATA[unknown <payload>]]></opaque></story>";
byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
string Hash(string path) { using var s = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(s)); }
void Require(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
void Reject(Action action) { try { action(); } catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or IOException or System.Xml.XmlException) { return; } throw new Exception("Expected rejection"); }
void Check(string name, Action action) { try { action(); cases.Add(new { name, passed = true }); } catch (Exception e) { failures++; cases.Add(new { name, passed = false, detail = e.ToString() }); } }
StoryProject Open(string story = Story, Dictionary<string, byte[]>? extras = null)
{
    var path = Path.Combine(temporary, "fixture-" + (++serial) + ".story");
    var parts = new Dictionary<string, byte[]> { [RootPart] = Bytes(story), ["unknown.bin"] = [0, 255, 42],
        ["story/_rels/story.xml.rels"] = Bytes("<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='r1' Type='slide' Target='slides/one.xml'/><Relationship Id='r2' Type='slide' Target='slides/two.xml'/><Relationship Id='r3' Type='slide' Target='slides/three.xml'/></Relationships>") };
    foreach (var (part, id, label) in new[] { ("one", "s1", "First"), ("two", "s2", "Second"), ("three", "s3", "Third") })
        parts["story/slides/" + part + ".xml"] = Bytes("<sld g='" + id + "' name='" + label + "'><shapeLst/><trigLst><trig><data action='jumpToSlide' actSubType='next'/></trig></trigLst></sld>");
    if (extras != null) foreach (var pair in extras) parts[pair.Key] = pair.Value;
    using (var zip = ZipFile.Open(path, ZipArchiveMode.Create)) foreach (var part in parts) { using var stream = zip.CreateEntry(part.Key, CompressionLevel.NoCompression).Open(); stream.Write(part.Value); }
    return StoryProject.Open(path);
}
StoryScene Scene(StoryProject p, string id) => p.Scenes.Single(s => s.Id == id);
StorySlide Slide(StoryProject p, string id) => p.Slides.Single(s => s.Id == id);
string Text(StoryProject p) => Encoding.UTF8.GetString(p.GetPackagePartBytes(RootPart));
XDocument Xml(StoryProject p) => XDocument.Parse(Text(p));
string Save(StoryProject p) { var path = Path.Combine(temporary, "saved-" + (++serial) + ".story"); p.SaveCopy(path); return path; }
void Exact(StoryProject p) => Require(Hash(Save(p)) == Hash(p.FilePath), "Undo did not restore every original package byte");
void OnlyRootChanged(StoryProject p, string output)
{
    using var before = ZipFile.OpenRead(p.FilePath); using var after = ZipFile.OpenRead(output);
    Require(before.Entries.Select(e => e.FullName).SequenceEqual(after.Entries.Select(e => e.FullName)), "Organization added or removed package parts");
    foreach (var e in before.Entries.Where(e => e.FullName != RootPart)) { using var a = e.Open(); using var b = after.GetEntry(e.FullName)!.Open(); Require(SHA256.HashData(a).SequenceEqual(SHA256.HashData(b)), "Unrelated package member changed: " + e.FullName); }
}

Check("Scene rename escapes XML, preserves unknown source and has exact one-step Undo", () =>
{
    var p = Open(); var scene = Scene(p, One); p.RenameScene(scene, "  A & B's <scene>  ");
    Require(Scene(p, One).Name == "A & B's <scene>" && p.Slides[0].SceneName == "A & B's <scene>", "Scene/slide models not refreshed");
    Require(Text(p).Contains("keep = 'exact'") && Text(p).Contains("<opaque keep = 'verbatim'/>") && Text(p).Contains("<!--separator-->"), "Unknown source rewritten");
    var saved = Save(p); OnlyRootChanged(p, saved); Require(Scene(StoryProject.Open(saved), One).Name == Scene(p, One).Name, "Rename did not reopen");
    p.RenameScene(scene, Scene(p, One).Name); p.Undo(); Require(!p.CanUndo, "No-op rename created history"); Exact(p); p.Redo(); Require(Scene(p, One).Name.Contains("<scene>"), "Rename Redo failed");
});
Check("Scene order changes preserve starting scene and exact scene fragments", () =>
{
    var p = Open(); var original = Xml(p).Descendants("scene").Single(s => s.Attribute("g")!.Value == One).ToString(SaveOptions.DisableFormatting);
    p.ReorderScene(Scene(p, One), 2); Require(p.Scenes.Select(s => s.Id).SequenceEqual(new[] { Two, Empty, One }) && p.StartingSceneId == One, "Order changed identities or start scene");
    Require(Xml(p).Descendants("scene").Last().ToString(SaveOptions.DisableFormatting) == original && Text(p).Contains("<!--leading-->") && Text(p).Contains("<!--separator-->"), "Scene payload/comments changed");
    Require(StoryProject.Open(Save(p)).Scenes.Last().Id == One, "Order did not persist"); p.Undo(); Exact(p);
});
Check("Starting scene changes independently of scene order and rejects empty starts", () =>
{
    var p = Open(); p.SetStartingScene(Scene(p, Two)); Require(p.StartingSceneId == Two && p.Scenes[0].Id == One && Xml(p).Root!.Attribute("pG")!.Value == Two, "Starting-scene source field wrong");
    Require(StoryProject.Open(Save(p)).StartingSceneId == Two, "Start did not persist"); p.Undo(); Reject(() => p.SetStartingScene(Scene(p, Empty))); Require(p.CanRedo && p.StartingSceneId == One, "Rejected start lost Redo"); p.Redo(); Require(p.StartingSceneId == Two, "Start Redo failed");
});
Check("Slide reordering changes inferred Next while explicit slide source stays untouched", () =>
{
    var p = Open(); var initial = p.GetPackagePartBytes("story/slides/one.xml"); Require(p.NavigationLinks.First(l => l.SourceSlideId == "s1").TargetSlideId == "s2", "Fixture Next not recognized");
    p.MoveSlide(Slide(p, "s2"), Scene(p, One), 0); Require(Scene(p, One).Slides.Select(s => s.Id).SequenceEqual(new[] { "s2", "s1" }), "Slide order wrong");
    Require(p.NavigationLinks.First(l => l.SourceSlideId == "s2").TargetSlideId == "s1" && initial.AsSpan().SequenceEqual(p.GetPackagePartBytes("story/slides/one.xml")), "Next cache stale or slide source changed");
    p.MoveSlide(Slide(p, "s2"), Scene(p, One)); Require(Scene(p, One).Slides.Last().Id == "s2", "Append failed"); p.Undo(); p.Undo(); Exact(p);
});
Check("Cross-scene movement preserves part identity, unknown source and save/reopen graph", () =>
{
    var p = Open(); var slide = Slide(p, "s2"); p.MoveSlide(slide, Scene(p, Two), 0);
    Require(Scene(p, One).Slides.Single().Id == "s1" && Scene(p, Two).Slides.Select(s => s.Id).SequenceEqual(new[] { "s2", "s3" }) && Slide(p, "s2").PartName == slide.PartName, "Movement copied or lost content");
    Require(Text(p).Contains("<!--between-->") && Text(p).Contains("<opaque keep = 'verbatim'/>"), "Movement rewrote unknown metadata");
    var saved = Save(p); OnlyRootChanged(p, saved); Require(Scene(StoryProject.Open(saved), Two).Slides.First().Id == "s2", "Move did not reopen"); p.Undo(); Require(!p.CanUndo, "Move has multiple Undo steps"); Exact(p); p.Redo(); Require(Scene(p, Two).Slides.First().Id == "s2", "Move Redo failed");
});
Check("Empty self-closing scene lists expand and can receive a slide", () =>
{
    var p = Open(); p.MoveSlide(Slide(p, "s3"), Scene(p, Empty)); Require(Scene(p, Empty).Slides.Single().Id == "s3" && Scene(p, Two).Slides.Count == 0, "Empty destination did not expand");
    Require(StoryProject.Open(Save(p)).Scenes.Single(s => s.Id == Empty).Slides.Single().Id == "s3", "Expanded list did not reopen"); p.Undo(); Exact(p);
});
Check("Moving the starting scene's last slide rejects without losing content or Redo", () =>
{
    var p = Open(); p.MoveSlide(Slide(p, "s2"), Scene(p, Two)); p.RenameScene(Scene(p, Two), "Redo name"); p.Undo(); var before = Text(p);
    Reject(() => p.MoveSlide(Slide(p, "s1"), Scene(p, Two))); Reject(() => p.CreateSceneFromSlide(Slide(p, "s1"), "Blocked"));
    Require(Text(p) == before && p.CanRedo, "Rejected last-slide move mutated history"); p.Redo(); Require(Scene(p, Two).Name == "Redo name", "Redo lost");
});
Check("New scene uses independent identities and moves its selected slide in one history action", () =>
{
    var p = Open(); var created = p.CreateSceneFromSlide(Slide(p, "s2"), "New <scene>");
    Require(Guid.TryParse(created.Id, out var id) && id != Guid.Empty && created.Id != One && created.Slides.Single().Id == "s2", "New scene identity/ownership wrong");
    var node = Xml(p).Descendants("scene").Single(e => e.Attribute("g")!.Value == created.Id);
    Require(Guid.TryParse(node.Attribute("verG")!.Value, out _) && node.Attribute("primaryId")!.Value == Guid.Empty.ToString() && node.Attribute("sceneType")!.Value == "scene" && node.Attribute("extra") == null, "Factory copied or missed scene metadata");
    var saved = Save(p); OnlyRootChanged(p, saved); Require(Scene(StoryProject.Open(saved), created.Id).Slides.Single().Id == "s2", "New scene did not reopen");
    p.Undo(); Require(p.Scenes.Count == 3 && !p.CanUndo && Scene(p, One).Slides.Count == 2, "Scene creation not atomic"); Exact(p); p.Redo(); Require(Scene(p, created.Id).Slides.Single().Id == "s2", "Scene Redo identity changed");
});
Check("Empty-scene deletion keeps all parts and is exactly reversible", () =>
{
    var p = Open(); p.DeleteEmptyScene(Scene(p, Empty)); Require(p.Scenes.Count == 2 && p.Slides.Count == 3, "Empty deletion removed slides");
    var saved = Save(p); OnlyRootChanged(p, saved); Require(StoryProject.Open(saved).Scenes.Count == 2, "Deletion did not reopen"); p.Undo(); Exact(p);
    Reject(() => p.DeleteEmptyScene(Scene(p, One))); Require(!p.CanUndo, "Nonempty deletion changed history");
});
Check("References from other parts and embedded XML text block empty-scene deletion", () =>
{
    foreach (var reference in new[] { "<unknown jumpG='" + Empty + "'/>", "<unknown><![CDATA[route:" + Empty + "]]></unknown>" })
    {
        var p = Open(extras: new() { ["unknown.xml"] = Bytes(reference) }); p.RenameScene(Scene(p, One), "Redo"); p.Undo();
        Reject(() => p.DeleteEmptyScene(Scene(p, Empty))); Require(p.CanRedo && p.Scenes.Count == 3 && !p.IsDirty, "Referenced deletion partly applied");
    }
});
Check("Foreign and removed scene models reject; current stale models resolve by owned identity", () =>
{
    var p = Open(); var foreign = StoryProject.Open(p.FilePath); var stale = Scene(p, One);
    Reject(() => p.RenameScene(Scene(foreign, One), "Foreign")); Reject(() => p.MoveSlide(Slide(foreign, "s2"), stale)); Reject(() => p.MoveSlide(Slide(p, "s2"), Scene(foreign, Two)));
    Require(!p.CanOrganizeScene(Scene(foreign, One)) && !p.CanOrganizeSlide(Slide(foreign, "s1")) && !p.CanUndo, "Foreign model accepted");
    p.RenameScene(stale, "Current"); p.ReorderScene(stale, 1); Require(Scene(p, One).Name == "Current", "Stale owned scene resolved incorrectly");
    var removed = Scene(p, Empty); p.DeleteEmptyScene(removed); Reject(() => p.RenameScene(removed, "Removed"));
});
Check("Question banks and synthetic unassigned slide ownership stay read-only", () =>
{
    var bank = "<bankLst><scene g='bank' name='Bank'><sldIdLst><sldId>r3</sldId></sldIdLst></scene></bankLst>";
    var p = Open(Story.Replace("<sldId>r3</sldId>", "").Replace("</story>", bank + "</story>"));
    var model = p.Scenes.Single(s => s.IsQuestionBank); Require(!p.CanOrganizeScene(model) && !p.CanOrganizeSlide(Slide(p, "s3")), "Question bank accepted");
    Reject(() => p.MoveSlide(Slide(p, "s3"), Scene(p, One))); Reject(() => p.SetStartingScene(model));
    var q = Open(Story.Replace("<sldId>r3</sldId>", "")); var unassigned = q.Scenes.Single(s => s.Id == "unassigned"); Require(!q.CanOrganizeScene(unassigned) && !q.CanOrganizeSlide(Slide(q, "s3")), "Synthetic owner accepted");
});
Check("Duplicate slide/scene/relationship ownership rejects atomically", () =>
{
    foreach (var story in new[] { Story.Replace("<sldId>r3</sldId>", "<sldId>r2</sldId><sldId>r3</sldId>"), Story.Replace("g='" + Empty + "'", "g='" + Two + "'") })
    {
        var p = Open(story); Require(!p.CanOrganizeSlide(p.Slides[0]), "Ambiguous graph exposed organization"); Reject(() => p.MoveSlide(p.Slides[0], p.Scenes[1])); Require(!p.CanUndo, "Ambiguous graph mutated");
    }
    var q = Open(extras: new() { ["story/_rels/story.xml.rels"] = Bytes("<Relationships><Relationship Id='r1' Type='slide' Target='slides/one.xml'/><Relationship Id='r1' Type='slide' Target='slides/two.xml'/><Relationship Id='r2' Type='slide' Target='slides/two.xml'/><Relationship Id='r3' Type='slide' Target='slides/three.xml'/></Relationships>") });
    Require(!q.CanOrganizeScene(q.Scenes[0]), "Duplicate relationships accepted");
});
Check("Invalid names/indexes and absent start metadata preserve dirty state and Redo", () =>
{
    var p = Open(); p.RenameScene(Scene(p, One), "Redo"); p.Undo();
    foreach (var name in new[] { "", "   ", "Bad\nname", new string('x', 256) }) { Reject(() => p.RenameScene(Scene(p, One), name)); Reject(() => p.CreateSceneFromSlide(Slide(p, "s2"), name)); }
    Reject(() => p.ReorderScene(Scene(p, One), -1)); Reject(() => p.ReorderScene(Scene(p, One), 3)); Reject(() => p.MoveSlide(Slide(p, "s2"), Scene(p, Two), -2)); Reject(() => p.MoveSlide(Slide(p, "s2"), Scene(p, Two), 2));
    Require(p.CanRedo && p.PendingChanges == 0, "Rejected inputs changed history"); p.Redo(); Require(Scene(p, One).Name == "Redo", "Redo failed");
    var q = Open(Story.Replace(" pG='" + One + "'", "")); Reject(() => q.SetStartingScene(Scene(q, Two))); Require(!q.CanUndo, "Missing start field guessed");
});
Check("Namespace scope is sealed when moving a source reference to another scene", () =>
{
    var p = Open(Story.Replace("name='Alpha'", "xmlns:q='urn:reference' name='Alpha'").Replace("<sldId>r2</sldId>", "<q:sldId>r2</q:sldId>"));
    p.MoveSlide(Slide(p, "s2"), Scene(p, Two)); var node = Xml(p).Descendants().Single(e => e.Name.LocalName == "sldId" && e.Value == "r2");
    Require(node.Name.NamespaceName == "urn:reference", "Reference namespace rebound"); Require(StoryProject.Open(Save(p)).Slides.Count == 3, "Namespace move did not reopen"); p.Undo(); Exact(p);
});
Check("UTF-16/BOM root source and unrelated bytes survive scene creation and Undo", () =>
{
    var encoding = new UnicodeEncoding(false, true, true); var source = Story.Replace("encoding='utf-8'", "encoding='utf-16'");
    var p = Open(extras: new() { [RootPart] = encoding.GetPreamble().Concat(encoding.GetBytes(source)).ToArray() });
    var created = p.CreateSceneFromSlide(Slide(p, "s2"), "Unicode \u03b1 scene"); Require(p.GetPackagePartBytes(RootPart).AsSpan().StartsWith(new byte[] { 255, 254 }), "Encoding/BOM normalized");
    Require(Scene(StoryProject.Open(Save(p)), created.Id).Name == "Unicode \u03b1 scene", "Unicode name did not reopen"); p.Undo(); Exact(p);
});
Check("Outer transaction failure restores source, saved state, new identities and Redo", () =>
{
    var p = Open(); p.RenameScene(Scene(p, One), "Redo"); p.Undo();
    Reject(() => p.RunTransaction(() => { p.CreateSceneFromSlide(Slide(p, "s2"), "Rolled back"); p.SetStartingScene(Scene(p, Two)); throw new InvalidOperationException("Injected failure"); }));
    Require(p.Scenes.Count == 3 && p.StartingSceneId == One && p.PendingChanges == 0 && p.CanRedo && !p.IsDirty, "Outer rollback lost source/history");
    p.Redo(); Require(Scene(p, One).Name == "Redo", "Outer rollback lost Redo");
});

Check("Unmapped primary entry identities block cross-scene movement without guessing", () =>
{
    foreach (var sceneId in new[] { One, Two })
    {
        var p = Open(Story.Replace("g='" + sceneId + "'", "primaryId='s2' g='" + sceneId + "'"));
        Reject(() => p.MoveSlide(Slide(p, "s2"), Scene(p, Two))); Require(!p.CanUndo && Scene(p, One).Slides.Count == 2, "Explicit entry ownership was lost");
    }
});
Check("Starting-scene guards compare GUID identities without case sensitivity", () =>
{
    const string id = "abcdefab-abcd-4abc-8abc-abcdefabcdef";
    var p = Open(Story.Replace(One, id).Replace("pG='" + id + "'", "pG='" + id.ToUpperInvariant() + "'"));
    p.MoveSlide(Slide(p, "s2"), Scene(p, Two)); Reject(() => p.MoveSlide(Slide(p, "s1"), Scene(p, Two)));
    Require(Scene(p, id).Slides.Single().Id == "s1", "Mixed-case start scene became empty");
});

Check("Missing or duplicate slide identities reject before organization", () =>
{
    foreach (var id in new[] { "", "s1" })
    {
        var p = Open(extras: new() { ["story/slides/two.xml"] = Bytes("<sld g='" + id + "' name='Ambiguous'><shapeLst/></sld>") });
        Require(!p.CanOrganizeScene(p.Scenes[0]), "Ambiguous slide source exposed organization");
        Reject(() => p.CreateSceneFromSlide(p.Slides[0], "Rejected")); Require(!p.CanUndo, "Ambiguous identities changed history");
    }
});
Check("Absent or unresolved explicit start fields cannot empty the fallback first scene", () =>
{
    foreach (var start in new[] { "", "missing" })
    {
        var text = start.Length == 0 ? Story.Replace(" pG='" + One + "'", "") : Story.Replace("pG='" + One + "'", "pG='missing'");
        var p = Open(text); p.MoveSlide(Slide(p, "s2"), Scene(p, Two));
        Reject(() => p.MoveSlide(Slide(p, "s1"), Scene(p, Two))); Require(Scene(p, One).Slides.Single().Id == "s1", "Fallback entry scene became empty");
    }
});

if (!args.Contains("--fixtures-only"))
{
    using var baseline = JsonDocument.Parse(File.ReadAllText(Path.Combine(projectRoot, "docs/corpus-v05-check-results.json"), Encoding.UTF8));
    foreach (var item in baseline.RootElement.GetProperty("cases").EnumerateArray().Where(c => c.GetProperty("Status").GetString() == "passed"))
    {
        var source = CorpusPaths.Resolve(item.GetProperty("File").GetString()!);
        Check("Course organization corpus: " + Path.GetFileName(source), () =>
        {
            var hash = Hash(source); var p = StoryProject.Open(source); var scene = p.Scenes.First(s => p.CanOrganizeScene(s)); var oldName = scene.Name;
            p.RenameScene(scene, "Organization check"); var saved = Save(p); OnlyRootChanged(p, saved);
            Require(Scene(StoryProject.Open(saved), scene.Id).Name == "Organization check", "Corpus rename did not persist"); p.Undo(); Exact(p);
            var candidate = p.Scenes.Where(s => !s.IsQuestionBank && p.CanOrganizeScene(s)).SelectMany(s => s.Slides.Where(sl => s.Slides.Count > 1 || s.Id != p.StartingSceneId)).FirstOrDefault();
            string? createdId = null;
            if (candidate != null)
            {
                var created = p.CreateSceneFromSlide(candidate, "New organization scene"); createdId = created.Id; var copy = Save(p); OnlyRootChanged(p, copy);
                Require(Scene(StoryProject.Open(copy), created.Id).Slides.Single().Id == candidate.Id, "Corpus new scene failed reopen"); p.Undo(); Exact(p);
            }
            Require(Hash(source) == hash && !p.CanUndo, "Corpus source changed or history did not restore"); corpus.Add(new { file = Path.GetFileName(source), scene_count = p.Scenes.Count, created_scene = createdId != null });
        });
    }
}
var report = new { timestamp_utc = DateTimeOffset.UtcNow, core_sha256 = Hash(typeof(StoryProject).Assembly.Location), passed = cases.Count - failures, failed = failures, cases, corpus,
    limitations = "Source-backed regular scene organization. Native Storyline acceptance is not certified. No blank-slide/project creation, scene duplication, nonempty deletion or question-bank organization." };
CorpusPaths.WriteAllText(Path.Combine(projectRoot, "docs/course-organization-v013-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
Console.WriteLine(JsonSerializer.Serialize(report));
// Round 74: remove this run's fixture copies when every case passed (they are kept on failure as evidence); without this each run left about 3 GB in %TEMP%.
if (failures == 0) { var allowed = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "StoryCanvasCourseOrganization")); if (!Path.GetFullPath(temporary).StartsWith(allowed + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("Unsafe fixture cleanup target"); Directory.Delete(temporary, true); }
return failures == 0 ? 0 : 1;
