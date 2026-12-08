using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using TramaRamo.Core;

var root = Path.GetFullPath(args[0]);
var temporary = Path.Combine(Path.GetTempPath(), "StoryCanvasNewProject", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(temporary);
var cases = new List<object>(); var failed = 0; var serial = 0;
string PathFor(string extension = ".story") => Path.Combine(temporary, "course-" + (++serial) + extension);
string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
void Require(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
void Reject(Action action) { try { action(); } catch (Exception e) when (e is ArgumentException or InvalidOperationException or IOException or System.Xml.XmlException) { return; } throw new Exception("Expected rejection"); }
void Check(string name, Action action) { try { action(); cases.Add(new { name, passed = true }); } catch (Exception e) { failed++; cases.Add(new { name, passed = false, detail = e.ToString() }); } }
XDocument Part(StoryProject p, string name) { using var stream = new MemoryStream(p.GetPackagePartBytes(name)); return XDocument.Load(stream); }
StoryProject New(StoryNewProjectOptions? options = null) => StoryProject.CreateNew(PathFor(), options ?? new());
StoryProject MetadataFixture(Action<Dictionary<string, byte[]>, string> mutate)
{
    var source = New(); var metadataName = source.GetProjectMetadata().MetadataPartName;
    using var original = ZipFile.OpenRead(source.FilePath);
    var parts = original.Entries.ToDictionary(entry => entry.FullName, entry =>
    { using var stream = entry.Open(); using var copy = new MemoryStream(); stream.CopyTo(copy); return copy.ToArray(); }, StringComparer.Ordinal);
    mutate(parts, metadataName); var path = PathFor();
    using (var output = ZipFile.Open(path, ZipArchiveMode.Create))
        foreach (var pair in parts) { using var stream = output.CreateEntry(pair.Key).Open(); stream.Write(pair.Value); }
    return StoryProject.Open(path);
}
void MutateXml(Dictionary<string, byte[]> parts, string name, Action<XElement> change)
{
    using var input = new MemoryStream(parts[name]); var document = XDocument.Load(input, LoadOptions.PreserveWhitespace);
    change(document.Root!); parts[name] = new UTF8Encoding(false, true).GetBytes(document.ToString(SaveOptions.DisableFormatting));
}
void RejectMetadata(Action<Dictionary<string, byte[]>, string> mutate)
{
    var project = MetadataFixture(mutate); var original = Hash(project.FilePath);
    Require(!project.CanEditProjectMetadata(), "Unsupported metadata advertised as editable");
    var rejected = false;
    try { project.UpdateProjectMetadata("Changed title", "Changed author"); }
    catch (Exception error) when (error is NotSupportedException or InvalidDataException or System.Xml.XmlException) { rejected = true; }
    Require(rejected && !project.IsDirty && !project.CanUndo && !project.CanRedo && Hash(project.FilePath) == original,
        "Unsupported metadata changed package/history/source or was accepted");
}

Check("New course is an empty editable widescreen scene with one owned slide", () =>
{
    var p = New(); var scene = p.Scenes.Single(s => !s.IsQuestionBank); var slide = p.Slides.Single();
    Require(p.CanvasWidth == 1280 && p.CanvasHeight == 720 && scene.Name == "Scene 1" && slide.Name == "Slide 1" && p.StartingSceneId == scene.Id, "Initial course ownership or dimensions wrong");
    Require(slide.Objects.Count == 0 && slide.Triggers.Count == 0 && slide.Layers.Count == 0 && slide.InheritedObjects.Count == 0 && slide.BackgroundColor == "#FFFFFFFF", "Starter contains authored content/actions");
    Require(!p.IsDirty && !p.CanUndo && !p.CanRedo && p.CanCreateBlankSlide(scene) && p.CanCreateObject(slide), "New file is not immediately editable");
});
Check("Custom names, author, title and portrait dimensions survive independent XML and reopen", () =>
{
    var p = New(new() { Title = "  Learning & <practice>  ", Author = "A. García & Co.", SceneName = " Start & learn ", SlideName = "Try <this>", Width = 800, Height = 1200 });
    var reopened = StoryProject.Open(p.FilePath);
    Require(reopened.CanvasWidth == 800 && reopened.CanvasHeight == 1200 && reopened.Slides.Single().Name == "Try <this>" && reopened.Scenes.Single(s => !s.IsQuestionBank).Name == "Start & learn", "Options lost on disk");
    using var zip = ZipFile.OpenRead(p.FilePath); using var stream = zip.Entries.Single(e => e.FullName.EndsWith(".psmdcp")).Open(); var metadata = XDocument.Load(stream);
    Require(metadata.Root!.Elements().Single(e => e.Name.LocalName == "creator").Value == "A. García & Co." && metadata.Root.Elements().Single(e => e.Name.LocalName == "title").Value == "Learning & <practice>", "Metadata not encoded/trimmed correctly");
});
Check("Stored course metadata edits paired author fields in one exact Undo step and preserves source and other parts", () =>
{
    var p = New(); var stored = p.GetProjectMetadata(); var originalHash = Hash(p.FilePath); var fileTitle = p.Title;
    using var zip = ZipFile.OpenRead(p.FilePath);
    var before = zip.Entries.ToDictionary(entry => entry.FullName, entry => p.GetPackagePartBytes(entry.FullName), StringComparer.Ordinal);
    Require(p.CanEditProjectMetadata() && stored.Title == "Untitled course" && stored.Author == "", "New metadata not mapped");
    p.UpdateProjectMetadata("  Learning & <practice>  ", " A. García & Co. ");
    Require(p.GetProjectMetadata() == (stored with { Title = "Learning & <practice>", Author = "A. García & Co." })
        && p.Title == fileTitle && p.CanUndo && p.IsDirty, "Stored metadata, filename-derived title or history wrong");
    foreach (var pair in before.Where(pair => pair.Key != stored.MetadataPartName && pair.Key != "story/story.xml"))
        Require(pair.Value.SequenceEqual(p.GetPackagePartBytes(pair.Key)), "Unowned part changed: " + pair.Key);
    var author = Part(p, "story/story.xml").Root!.Elements().Single(e => e.Name.LocalName == "propLst")
        .Elements().Single(e => (string?)e.Attribute("id") == "18");
    Require(author.Value == "A. García & Co.", "Native author did not change with core-properties creator");
    var output = PathFor(); p.SaveCopy(output); var reopened = StoryProject.Open(output);
    Require(reopened.GetProjectMetadata() == p.GetProjectMetadata() && Hash(p.FilePath) == originalHash, "Save Copy lost stored metadata or changed source");
    p.Undo(); Require(!p.CanUndo && p.CanRedo && p.GetProjectMetadata() == stored, "Metadata required more than one Undo");
    foreach (var pair in before) Require(pair.Value.SequenceEqual(p.GetPackagePartBytes(pair.Key)), "Undo lost exact part bytes: " + pair.Key);
    p.Redo(); Require(p.GetProjectMetadata().Author == "A. García & Co." && !p.CanRedo, "Redo did not restore paired metadata");
});
Check("Title-only metadata preserves story bytes and unchanged input preserves Redo", () =>
{
    var p = New(); var story = p.GetPackagePartBytes("story/story.xml"); var metadata = p.GetProjectMetadata();
    p.UpdateProjectMetadata("Changed title", "");
    Require(story.SequenceEqual(p.GetPackagePartBytes("story/story.xml")), "Title-only edit changed native author/project XML");
    p.Undo(); p.UpdateProjectMetadata("  " + metadata.Title + "  ", metadata.Author);
    Require(!p.CanUndo && p.CanRedo && !p.IsDirty, "Trimmed no-op consumed or added history");
    p.Redo(); Require(p.GetProjectMetadata().Title == "Changed title", "No-op lost prior Redo target");
});
Check("Author can be cleared with exact history and unrelated metadata lexemes retained", () =>
{
    var p = MetadataFixture((parts, name) =>
    {
        var text = new UTF8Encoding(false, true).GetString(parts[name]);
        text = text.Replace("<dc:creator />", "<dc:creator></dc:creator>", StringComparison.Ordinal)
            .Replace("<dc:creator/>", "<dc:creator></dc:creator>", StringComparison.Ordinal);
        text = text.Replace("</coreProperties>", "<!--kept comment--><?kept data?><future:opaque xmlns:future='urn:future' a='&amp;'>Keep &#x41;</future:opaque></coreProperties>", StringComparison.Ordinal);
        parts[name] = new UTF8Encoding(false, true).GetBytes(text);
    });
    var name = p.GetProjectMetadata().MetadataPartName; var before = p.GetPackagePartBytes(name);
    p.UpdateProjectMetadata("Untitled course", "Author"); var changed = Encoding.UTF8.GetString(p.GetPackagePartBytes(name));
    var source = Encoding.UTF8.GetString(before);
    Require(changed == source.Replace("<dc:creator></dc:creator>", "<dc:creator>Author</dc:creator>", StringComparison.Ordinal), "Unknown fields, timestamps, comments or XML lexemes changed");
    p.UpdateProjectMetadata("Untitled course", "");
    Require(p.GetProjectMetadata().Author == "" && Part(p, "story/story.xml").Descendants().Single(e => e.Name.LocalName == "prop" && (string?)e.Attribute("id") == "18").Value == "", "Clearing author did not clear both owned values");
    p.Undo(); Require(p.GetProjectMetadata().Author == "Author", "Undo did not restore cleared author");
    p.Undo(); Require(before.SequenceEqual(p.GetPackagePartBytes(name)) && !p.CanUndo, "Undo lost original metadata bytes");
});
Check("Metadata accepts self-closing qualified fields and exact content-type override", () =>
{
    var p = MetadataFixture((parts, name) =>
    {
        MutateXml(parts, name, root => { root.Elements().Single(e => e.Name.LocalName == "creator").RemoveNodes(); });
        MutateXml(parts, "[Content_Types].xml", root =>
        { root.Elements().Where(e => (string?)e.Attribute("Extension") == "psmdcp").Remove(); root.Add(new XElement(root.Name.Namespace + "Override", new XAttribute("PartName", "/" + name), new XAttribute("ContentType", "application/vnd.openxmlformats-package.core-properties+xml"))); });
    });
    Require(p.CanEditProjectMetadata(), "Exact metadata override or empty creator not mapped");
    var before = p.GetPackagePartBytes(p.GetProjectMetadata().MetadataPartName);
    p.UpdateProjectMetadata("日本語 & <title>", "Renée");
    Require(p.GetProjectMetadata().Title == "日本語 & <title>" && p.GetProjectMetadata().Author == "Renée", "Unicode/escaping or self-closing field expansion failed");
    p.Undo(); Require(before.SequenceEqual(p.GetPackagePartBytes(p.GetProjectMetadata().MetadataPartName)), "Empty field Undo changed source spelling");
});
Check("Metadata retains UTF-16 byte order and alternate namespace prefixes through save and Undo", () =>
{
    foreach (var bigEndian in new[] { false, true })
    {
        var encoding = new UnicodeEncoding(bigEndian, true, true);
        var p = MetadataFixture((parts, name) =>
        {
            var text = Encoding.UTF8.GetString(parts[name]).TrimStart('\uFEFF')
                .Replace("encoding=\"utf-8\"", "encoding=\"utf-16\"", StringComparison.Ordinal)
                .Replace("xmlns:dc=", "xmlns:metadata=", StringComparison.Ordinal)
                .Replace("<dc:", "<metadata:", StringComparison.Ordinal).Replace("</dc:", "</metadata:", StringComparison.Ordinal);
            parts[name] = [.. encoding.GetPreamble(), .. encoding.GetBytes(text)];
        });
        var name = p.GetProjectMetadata().MetadataPartName; var before = p.GetPackagePartBytes(name);
        p.UpdateProjectMetadata("Unicode 日本語", "Renée"); var bytes = p.GetPackagePartBytes(name);
        Require(bytes.AsSpan().StartsWith(encoding.GetPreamble()) && encoding.GetString(bytes, 2, bytes.Length - 2).Contains("<metadata:title>Unicode 日本語</metadata:title>", StringComparison.Ordinal), "UTF-16 byte order or qualified lexical spelling changed");
        var output = PathFor(); p.SaveCopy(output); Require(StoryProject.Open(output).GetProjectMetadata().Author == "Renée", "UTF-16 metadata failed save/reopen");
        p.Undo(); Require(before.SequenceEqual(p.GetPackagePartBytes(name)), "UTF-16 Undo did not restore exact source bytes");
    }
});
Check("Metadata rejects invalid input without consuming existing history", () =>
{
    var p = New(); p.UpdateProjectMetadata("One valid edit", "Author"); p.Undo();
    foreach (var (title, author) in new[] { (" ", ""), (new string('x', 256), ""), ("Title", new string('x', 256)), (new string(' ', 1024) + "Title", ""), ("Title", new string(' ', 1025)), ("bad\nname", ""), ("Title", "bad\u0001name"), (null!, "Author"), ("Title", null!) })
    {
        Reject(() => p.UpdateProjectMetadata(title, author));
        Require(!p.IsDirty && !p.CanUndo && p.CanRedo && p.GetProjectMetadata().Title == "Untitled course", "Invalid metadata mutated package/history");
    }
});
Check("Metadata rejects duplicate, rich, foreign and missing owned fields before any mutation", () =>
{
    foreach (var field in new[] { "title", "creator" })
    {
        RejectMetadata((parts, name) => MutateXml(parts, name, root => root.Add(new XElement(root.Elements().Single(e => e.Name.LocalName == field)))));
        RejectMetadata((parts, name) => MutateXml(parts, name, root => root.Elements().Single(e => e.Name.LocalName == field).Add(new XElement("rich", "content"))));
        RejectMetadata((parts, name) => MutateXml(parts, name, root => root.Elements().Single(e => e.Name.LocalName == field).Name = XName.Get(field, "urn:foreign")));
        RejectMetadata((parts, name) => MutateXml(parts, name, root => root.Elements().Single(e => e.Name.LocalName == field).Remove()));
        RejectMetadata((parts, name) => MutateXml(parts, name, root => root.Elements().Single(e => e.Name.LocalName == field).ReplaceNodes(new XCData("Opaque field"))));
    }
    RejectMetadata((parts, name) => MutateXml(parts, "story/story.xml", root => root.Elements().Single(e => e.Name.LocalName == "propLst").Elements().Single(e => (string?)e.Attribute("id") == "18").Value = "Different author"));
    RejectMetadata((parts, name) => MutateXml(parts, "story/story.xml", root => root.Elements().Single(e => e.Name.LocalName == "propLst").Add(new XElement("prop", new XAttribute("id", "18")))));
});
Check("Metadata rejects external, duplicate and noncanonical relationship ownership", () =>
{
    const string type = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";
    foreach (var target in new[] { "../package/services/metadata/core-properties/missing.psmdcp", "/package/services/metadata/core-properties/%61.psmdcp", "https://example.invalid/a.psmdcp", "/package/services/metadata/core-properties/missing.psmdcp" })
        RejectMetadata((parts, _) => MutateXml(parts, "_rels/.rels", root => root.Elements().Single(e => (string?)e.Attribute("Type") == type).SetAttributeValue("Target", target)));
    RejectMetadata((parts, _) => MutateXml(parts, "_rels/.rels", root => root.Elements().Single(e => (string?)e.Attribute("Type") == type).SetAttributeValue("TargetMode", "External")));
    RejectMetadata((parts, _) => MutateXml(parts, "_rels/.rels", root => root.Add(new XElement(root.Elements().Single(e => (string?)e.Attribute("Type") == type)))));
    RejectMetadata((parts, _) => MutateXml(parts, "_rels/.rels", root => root.Elements().First(e => (string?)e.Attribute("Type") != type).SetAttributeValue("Id", (string?)root.Elements().Single(e => (string?)e.Attribute("Type") == type).Attribute("Id"))));
    RejectMetadata((parts, name) => MutateXml(parts, "_rels/.rels", root => root.Add(new XElement(root.Name.Namespace + "Relationship", new XAttribute("Id", "OtherOwner"), new XAttribute("Type", "unmapped-owner"), new XAttribute("Target", "./" + name)))));
});
Check("Metadata rejects missing, duplicate and incorrect effective content-type declarations", () =>
{
    RejectMetadata((parts, _) => MutateXml(parts, "[Content_Types].xml", root => root.Elements().Where(e => (string?)e.Attribute("Extension") == "psmdcp").Remove()));
    RejectMetadata((parts, _) => MutateXml(parts, "[Content_Types].xml", root => root.Add(new XElement(root.Elements().Single(e => (string?)e.Attribute("Extension") == "psmdcp")))));
    RejectMetadata((parts, _) => MutateXml(parts, "[Content_Types].xml", root => root.Elements().Single(e => (string?)e.Attribute("Extension") == "psmdcp").SetAttributeValue("ContentType", "application/octet-stream")));
    RejectMetadata((parts, name) => MutateXml(parts, "[Content_Types].xml", root => root.Add(new XElement(root.Name.Namespace + "Override", new XAttribute("PartName", "/" + name), new XAttribute("ContentType", "application/octet-stream")))));
    RejectMetadata((parts, name) => MutateXml(parts, "[Content_Types].xml", root => root.Add(new XElement(root.Name.Namespace + "Override", new XAttribute("PartName", "/%70" + name[1..]), new XAttribute("ContentType", "application/vnd.openxmlformats-package.core-properties+xml")))));
});
Check("Oversized metadata stays preserved and noneditable while raw field limits remain exact", () =>
{
    RejectMetadata((parts, name) => MutateXml(parts, name, root => root.Add(new XElement("opaque", new string('x', 256 * 1024)))));
    var p = New(); var before = p.GetProjectMetadata();
    p.UpdateProjectMetadata(new string(' ', 1023) + "T", new string(' ', 1024));
    Require(p.GetProjectMetadata().Title == "T" && p.GetProjectMetadata().Author == "", "Exact raw input boundary was rejected or not trimmed");
    p.Undo(); Require(p.GetProjectMetadata() == before && !p.CanUndo && p.CanRedo, "Raw boundary edit lost atomic history");
});
Check("Oversized metadata control parts refuse editing before loading their XML", () =>
{
    foreach (var (name, bound) in new[] { ("_rels/.rels", 256 * 1024), ("[Content_Types].xml", 4 * 1024 * 1024) })
        RejectMetadata((parts, _) => MutateXml(parts, name, root => root.Add(new XComment(new string('x', bound)))));
});
Check("Metadata at the exact byte bound rejects growth atomically and permits a smaller edit", () =>
{
    var p = MetadataFixture((parts, name) =>
    {
        var text = Encoding.UTF8.GetString(parts[name]); var padding = 256 * 1024 - parts[name].Length - 7;
        Require(padding > 0, "Fixture unexpectedly exceeds metadata bound");
        text = text.Replace("</coreProperties>", "<!--" + new string('x', padding) + "--></coreProperties>", StringComparison.Ordinal);
        parts[name] = new UTF8Encoding(false, true).GetBytes(text);
    });
    var stored = p.GetProjectMetadata(); var before = p.GetPackagePartBytes(stored.MetadataPartName); var hash = Hash(p.FilePath);
    Require(before.Length == 256 * 1024 && p.CanEditProjectMetadata(), "Exact metadata bound was not admitted");
    var rejected = false; try { p.UpdateProjectMetadata(new string('T', 255), "Author"); } catch (NotSupportedException) { rejected = true; }
    Require(rejected && !p.IsDirty && !p.CanUndo && !p.CanRedo && before.SequenceEqual(p.GetPackagePartBytes(stored.MetadataPartName))
        && Hash(p.FilePath) == hash, "Over-bound output changed one owned part/history/source before rejection");
    p.UpdateProjectMetadata("T", ""); Require(p.CanEditProjectMetadata() && p.GetProjectMetadata().Title == "T", "Smaller metadata edit at bound failed");
    p.Undo(); Require(before.SequenceEqual(p.GetPackagePartBytes(stored.MetadataPartName)) && !p.CanUndo, "Byte-bound Undo lost original metadata");
});
Check("Explicit accessible export title is detached, bounded and keeps the legacy filename default", () =>
{
    var p = New(new() { Title = "Stored course title", Author = "Author" }); var stored = p.GetProjectMetadata();
    var sourceHash = Hash(p.FilePath); var before = p.GetPackagePartBytes(stored.MetadataPartName);
    var descriptions = new Dictionary<StoryHtmlDescriptionKey, string>(); var scope = p.Slides.ToArray();
    Func<IReadOnlyList<StorySlide>, IReadOnlyDictionary<StoryHtmlDescriptionKey, string>, StoryHtmlExportPlan> legacyPlanner = p.CreateAccessibleHtmlExportPlan;
    Require(legacyPlanner(scope, descriptions).Title == p.Title, "Original two-argument method-group contract changed");
    Require(p.CreateAccessibleHtmlExportPlan(scope, descriptions).Title == p.Title, "Existing Core caller filename default changed");
    Require(p.CreateAccessibleHtmlExportPlan(scope, descriptions, "  Export & <title>  ").Title == "Export & <title>", "Explicit title not trimmed/preserved in detached plan");
    Require(p.CreateAccessibleHtmlExportPlan(scope, descriptions, new string(' ', 1023) + "T").Title == "T", "Exact raw export-title boundary was rejected");
    foreach (var invalid in new[] { " ", new string('x', 256), new string(' ', 1024) + "Title", "bad\nname", "bad\u0001name" })
        Reject(() => p.CreateAccessibleHtmlExportPlan(scope, descriptions, invalid));
    Require(p.GetProjectMetadata() == stored && before.SequenceEqual(p.GetPackagePartBytes(stored.MetadataPartName))
        && !p.IsDirty && !p.CanUndo && !p.CanRedo && Hash(p.FilePath) == sourceHash, "Export title planning changed metadata, history or source");
});
Check("Separate courses receive disjoint project, scene, slide and timeline identities", () =>
{
    var a = New(); var b = New();
    string[] Owned(StoryProject p) => Part(p, "story/story.xml").Descendants().Where(e => e.Name.LocalName != "var").SelectMany(e => e.Attributes().Where(x => x.Name.LocalName is "g" or "verG" or "id" && Guid.TryParse(x.Value, out var g) && g != Guid.Empty).Select(x => x.Value))
        .Concat(Part(p, p.Slides.Single().PartName).Descendants().SelectMany(e => e.Attributes().Where(x => x.Name.LocalName is "g" or "verG").Select(x => x.Value))).ToArray();
    Require(!Owned(a).Intersect(Owned(b), StringComparer.OrdinalIgnoreCase).Any(), "Owned content IDs reused across courses");
});
Check("Every internal package relationship and content-type target resolves", () =>
{
    var p = New(); using var zip = ZipFile.OpenRead(p.FilePath); var names = zip.Entries.Select(e => e.FullName).ToHashSet(StringComparer.Ordinal);
    foreach (var entry in zip.Entries.Where(e => e.FullName.EndsWith(".rels")))
    {
        using var stream = entry.Open(); var relationships = XDocument.Load(stream);
        var owner = entry.FullName == "_rels/.rels" ? "" : entry.FullName.Replace("/_rels/", "/")[..^5];
        var baseUri = new Uri("https://package.invalid/" + owner);
        foreach (var link in relationships.Root!.Elements().Where(e => e.Attribute("TargetMode")?.Value != "External"))
        { var target = Uri.UnescapeDataString(new Uri(baseUri, link.Attribute("Target")!.Value).AbsolutePath.TrimStart('/')); Require(names.Contains(target), "Dangling package target: " + target); }
    }
    foreach (var entry in Part(p, "[Content_Types].xml").Root!.Elements().Where(e => e.Name.LocalName == "Override"))
        Require(names.Contains(Uri.UnescapeDataString(entry.Attribute("PartName")!.Value.TrimStart('/'))), "Dangling content-type override");
});
Check("Immediate text, shape, slide and scene authoring persists with original-byte Undo", () =>
{
    var p = New(); var original = Hash(p.FilePath); var scene = p.Scenes.Single(s => !s.IsQuestionBank);
    p.CreateObject(p.Slides.Single(), new() { Text = "A new course" });
    p.CreateObject(p.Slides.Single(), new() { Type = StoryNewObjectType.Oval, Text = "A shape" });
    var copy = p.DuplicateSlide(p.Slides.Single());
    var added = p.CreateScene("Practice", new()); p.CreateObject(added.Slides.Single(), new() { Text = "Practice content" });
    p.DeleteSlide(copy); var output = PathFor(); p.SaveCopy(output); var reopened = StoryProject.Open(output);
    Require(reopened.Slides.Count == 2 && reopened.Slides.SelectMany(s => s.Objects).Select(o => o.Text).SequenceEqual(new[] { "A new course", "A shape", "Practice content" }), "New-course authoring did not persist");
    while (p.CanUndo) p.Undo(); var undone = PathFor(); p.SaveCopy(undone); Require(Hash(undone) == original && Hash(p.FilePath) == original, "History failed to restore starter bytes or edited source");
});
Check("No-change Save Copy is byte identical and cannot replace the created source", () =>
{
    var p = New(); var hash = Hash(p.FilePath); var output = PathFor(); p.SaveCopy(output); Require(Hash(output) == hash, "No-change save modified new course"); Reject(() => p.SaveCopy(p.FilePath, true)); Require(Hash(p.FilePath) == hash, "Created source was overwritten");
});
Check("Invalid options reject before creating any file", () =>
{
    foreach (var o in new[] { new StoryNewProjectOptions { Title = " " }, new() { Author = "bad\nname" }, new() { SceneName = new string('x', 256) }, new() { SlideName = "bad\0" }, new() { Width = 99 }, new() { Height = 4097 } })
    { var path = PathFor(); Reject(() => StoryProject.CreateNew(path, o)); Require(!File.Exists(path), "Invalid options leaked a file"); }
    Reject(() => StoryProject.CreateNew(PathFor(), null!));
});
Check("Existing file or directory is preserved and no temporary files leak", () =>
{
    var path = PathFor(); File.WriteAllText(path, "Existing user file"); var before = Hash(path); Reject(() => StoryProject.CreateNew(path, new())); Require(Hash(path) == before, "Existing destination was modified");
    var folder = PathFor(); Directory.CreateDirectory(folder); Reject(() => StoryProject.CreateNew(folder, new())); Require(Directory.Exists(folder), "Existing directory changed");
    Require(!Directory.GetFiles(temporary, ".storycanvas-new-*.tmp").Any(), "Rejected creation leaked a temporary file");
});
Check("Missing folders and non-story paths are rejected without side effects", () =>
{
    var folder = Path.Combine(temporary, "missing"); Reject(() => StoryProject.CreateNew(Path.Combine(folder, "course.story"), new())); Require(!Directory.Exists(folder), "Factory silently created folders");
    var bad = PathFor(".zip"); Reject(() => StoryProject.CreateNew(bad, new())); Require(!File.Exists(bad), "Wrong extension created");
});
Check("Concurrent attempts at one filename create exactly one valid course", () =>
{
    var path = PathFor(); var won = 0;
    Parallel.For(0, 6, _ => { try { StoryProject.CreateNew(path, new()); Interlocked.Increment(ref won); } catch (IOException) { } });
    Require(won == 1 && StoryProject.Open(path).Slides.Count == 1 && !Directory.GetFiles(temporary, ".storycanvas-new-*.tmp").Any(), "Concurrent creation overwrote a result or leaked partial files");
});
Check("Default metadata contains no captured author or source path", () =>
{
    var p = New(); using var zip = ZipFile.OpenRead(p.FilePath);
    foreach (var entry in zip.Entries.Where(e => e.FullName.EndsWith(".xml") || e.FullName.EndsWith(".psmdcp")))
    { using var reader = new StreamReader(entry.Open()); var text = reader.ReadToEnd(); Require(!text.Contains("Jason") && !text.Contains("native-blank-reference") && !text.Contains(Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))!), "Captured development metadata leaked: " + entry.FullName); }
});

if (failed == 0) Directory.Delete(temporary, true);
var report = new { timestamp_utc = DateTimeOffset.UtcNow, core_sha256 = Hash(typeof(StoryProject).Assembly.Location), passed = cases.Count - failed, failed, cases,
    scope = "Independent Core/package and real filesystem checks. Native acceptance is a separate UI gate." };
Directory.CreateDirectory(Path.Combine(root, "docs")); CorpusPaths.WriteAllText(Path.Combine(root, "docs/project-creation-v016-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine(JsonSerializer.Serialize(report));
if (failed == 0 && args.Contains("--prepare-native"))
{
    var folder = Path.Combine(root, "check-results/native-v016"); Directory.CreateDirectory(folder);
    var stamp = Guid.NewGuid().ToString("N")[..8]; var seed = StoryProject.CreateNew(Path.Combine(folder, "new-course-" + stamp + ".story"), new() { Title = "New StoryCanvas course", Author = "", SceneName = "Introduction", SlideName = "Welcome" });
    seed.CreateObject(seed.Slides.Single(), new() { Text = "Created without opening an existing course", X = 100, Y = 140, Width = 1000, Height = 100, FontSize = 32 });
    seed.CreateObject(seed.Slides.Single(), new() { Type = StoryNewObjectType.RoundedRectangle, Text = "New course authoring", X = 120, Y = 320, Width = 470, Height = 110 });
    seed.DuplicateSlide(seed.Slides.Single()); var scene = seed.CreateScene("Practice", new() { Name = "Try it" }); seed.CreateObject(scene.Slides.Single(), new() { Text = "A second scene in the new course", X = 100, Y = 140, Width = 1000, Height = 100 });
    var output = Path.Combine(folder, "new-course-authored-" + stamp + ".story"); seed.SaveCopy(output);
    CorpusPaths.WriteAllText(Path.Combine(root, "docs/native-v016-fixture.json"), JsonSerializer.Serialize(new { source = seed.FilePath, authored = output, core_sha256 = report.core_sha256, authored_sha256 = Hash(output), expected_slides = 3, expected_regular_scenes = 2 }, new JsonSerializerOptions { WriteIndented = true }));
    Console.WriteLine("Native fixture: " + output);
}
return failed == 0 ? 0 : 1;
