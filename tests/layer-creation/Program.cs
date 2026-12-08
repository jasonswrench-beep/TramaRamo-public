using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using TramaRamo.Core;

var root = Path.GetFullPath(args[0]); var temporary = Path.Combine(Path.GetTempPath(), "StoryCanvasLayers", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(temporary);
var cases = new List<object>(); var failed = 0; var serial = 0;
string Next() => Path.Combine(temporary, "layer-" + (++serial) + ".story");
string Hash(string p) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)));
void Require(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
void Reject(Action action) { try { action(); } catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException or IOException or System.Xml.XmlException) { return; } throw new Exception("Expected rejection"); }
void Check(string name, Action action) { try { action(); cases.Add(new { name, passed = true }); } catch (Exception e) { failed++; cases.Add(new { name, passed = false, detail = e.ToString() }); } }
StoryProject New() => StoryProject.CreateNew(Next(), new());
XDocument Xml(StoryProject p, string part) => XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('\uFEFF'));
XElement LayerXml(StoryProject p) => Xml(p, p.Slides.Single().PartName).Descendants().Single(e => e.Name.LocalName == "sldLayer");
void Exact(StoryProject p) { var output = Next(); p.SaveCopy(output); Require(Hash(output) == Hash(p.FilePath), "Undo did not restore original package bytes"); }
StoryProject Alter(StoryProject p, Func<string, byte[], byte[]> change)
{
    var path = Next(); using (var input = ZipFile.OpenRead(p.FilePath)) using (var output = ZipFile.Open(path, ZipArchiveMode.Create))
        foreach (var entry in input.Entries) { using var bytes = new MemoryStream(); using (var stream = entry.Open()) stream.CopyTo(bytes); using var target = output.CreateEntry(entry.FullName).Open(); target.Write(change(entry.FullName, bytes.ToArray())); }
    return StoryProject.Open(path);
}

Check("Default layer has a registered empty feedback layout and four independent owned identities", () =>
{
    var p = New(); var layouts = p.GetBlankLayerLayouts(); Require(layouts.Count > 0 && p.CanCreateLayer(p.Slides.Single()), "New course has no supported layer layout");
    var layer = p.CreateLayer(p.Slides.Single(), new() { Name = "Details" }); var node = LayerXml(p);
    Require(layer.Name == "Details" && layer.Objects.Count == 0 && layer.Triggers.Count == 0 && !layer.HideBaseObjects && layer.MinimumTimelineMilliseconds == 5000, "New layer contains unintended content or timing");
    var ids = node.DescendantsAndSelf().Attributes().Where(a => a.Name.LocalName is "g" or "verG").Select(a => a.Value).ToArray();
    Require(ids.Length == 4 && ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 4 && ids.All(s => Guid.TryParseExact(s, "D", out var id) && id != Guid.Empty), "Layer/timing identities missing or reused");
    Require(layouts.Any(l => l.Id == node.Attribute("layoutG")!.Value) && node.Attribute("stop")!.Value == "true" && node.Attribute("presentAs")!.Value == "Layer", "Unowned layout/default settings");
    p.Undo(); Require(!p.CanUndo && p.Slides.Single().Layers.Count == 0, "Layer creation was not one history action"); Exact(p);
    p.Redo(); Require(p.Slides.Single().Layers.Single().Id == layer.Id, "Redo regenerated layer identity");
});
Check("Layer settings synchronize base visibility flags and preserve independent duration", () =>
{
    var p = New(); var layer = p.CreateLayer(p.Slides.Single(), new() { Name = "Overlay", DurationMilliseconds = 8500, HideBaseObjects = true, HideOtherLayers = false, HideWhenFinished = true, PauseBaseTimeline = true, PreventBackgroundInteraction = true });
    var node = LayerXml(p); Require(layer.HideBaseObjects && layer.MinimumTimelineMilliseconds == 8500, "Layer model did not resolve visibility/duration");
    Require(node.Attribute("hideAllInheritable")!.Value == "true" && node.Element("tmProps")!.Attribute("hideAll")!.Value == "true" && node.Attribute("stop")!.Value == "false"
        && node.Attribute("hideEnd")!.Value == "true" && node.Attribute("pause")!.Value == "true" && node.Attribute("modal")!.Value == "true", "Stored settings lost coordinated native fields");
    var file = Next(); p.SaveCopy(file); var reopened = StoryProject.Open(file).Slides.Single().Layers.Single(); Require(reopened.HideBaseObjects && reopened.MinimumTimelineMilliseconds == 8500, "Layer settings lost on disk");
});
Check("A new layer accepts real text and shapes and preserves original bytes through complete Undo", () =>
{
    var p = New(); var original = Hash(p.FilePath); var layer = p.CreateLayer(p.Slides.Single(), new() { Name = "Learning activity", DurationMilliseconds = 3000 });
    p.CreateObject(p.Slides.Single(), new() { Text = "An independent layer" }, layer.Id);
    p.CreateObject(p.Slides.Single(), new() { Type = StoryNewObjectType.Oval, Text = "Practice" }, layer.Id);
    var output = Next(); p.SaveCopy(output); var reopened = StoryProject.Open(output); var content = reopened.Slides.Single().Layers.Single();
    Require(content.Objects.Select(o => o.Text).SequenceEqual(new[] { "An independent layer", "Practice" }) && content.Objects.All(o => o.LayerId == layer.Id && o.DurationMs == 3000), "Layer content/timing did not survive save");
    Require(reopened.Slides.Single().Objects.Count == 0 && Hash(p.FilePath) == original, "Layer editing changed base content/source file");
    while (p.CanUndo) p.Undo(); Exact(p); Require(p.Slides.Single().Layers.Count == 0, "Undo left a layer behind");
});
Check("Multiple new layers receive independent numeric/GUID identities and reject duplicate names atomically", () =>
{
    var p = New(); var first = p.CreateLayer(p.Slides.Single(), new() { Name = "One" }); var second = p.CreateLayer(p.Slides.Single(), new() { Name = "Two" });
    Require(first.Id != second.Id && p.Slides.Single().Layers.Count == 2, "Layer identity collision");
    var before = p.GetPackagePartBytes(p.Slides.Single().PartName); Reject(() => p.CreateLayer(p.Slides.Single(), new() { Name = " one " }));
    Require(before.SequenceEqual(p.GetPackagePartBytes(p.Slides.Single().PartName)), "Duplicate name partly mutated source"); p.Undo(); p.Undo(); Exact(p);
});
Check("Invalid options, foreign slides and unknown layouts reject before history or source changes", () =>
{
    var p = New(); var foreign = New(); var before = p.GetPackagePartBytes(p.Slides.Single().PartName);
    Require(!p.CanCreateLayer(null) && !p.CanCreateLayer(foreign.Slides.Single()), "Foreign/null slide eligible");
    foreach (var options in new[] { new StoryNewLayerOptions { Name = " " }, new() { Name = new string('x', 256) }, new() { Name = "bad\nname" }, new() { DurationMilliseconds = 0 }, new() { DurationMilliseconds = 86400001 }, new() { LayoutId = Guid.NewGuid().ToString() } }) Reject(() => p.CreateLayer(p.Slides.Single(), options));
    Reject(() => p.CreateLayer(foreign.Slides.Single(), new())); Require(!p.CanUndo && before.SequenceEqual(p.GetPackagePartBytes(p.Slides.Single().PartName)), "Rejected creation changed source/history");
});
Check("Missing empty feedback ownership disables layer creation without disabling blank content slides", () =>
{
    var p = Alter(New(), (name, bytes) =>
    {
        if (!name.StartsWith("story/slideLayouts/") || !name.EndsWith(".xml")) return bytes;
        var doc = XDocument.Parse(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF')); if (doc.Root!.Attribute("role")?.Value == "Blank") doc.Root.SetAttributeValue("role", "Unmapped");
        return Encoding.UTF8.GetBytes(doc.ToString(SaveOptions.DisableFormatting));
    });
    Require(p.GetBlankLayerLayouts().Count == 0 && !p.CanCreateLayer(p.Slides.Single()) && p.GetBlankSlideLayouts().Count > 0, "Feedback/content layout ownership was conflated");
    Reject(() => p.CreateLayer(p.Slides.Single(), new())); Require(!p.CanUndo, "Missing feedback layout created history"); Exact(p);
});
Check("Ambiguous existing layer IDs and repeated containers reject without rewriting unknown source", () =>
{
    foreach (var repeatedContainer in new[] { false, true })
    {
        var seed = New(); var part = seed.Slides.Single().PartName;
        var p = Alter(seed, (name, bytes) =>
        {
            if (name != part) return bytes; var doc = XDocument.Parse(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF')); var list = doc.Root!.Element("sldLayerLst");
            if (list == null) { list = new XElement("sldLayerLst"); doc.Root.Add(list); }
            if (repeatedContainer) doc.Root.Add(new XElement("sldLayerLst"));
            else list.Add(new XElement("sldLayer", new XAttribute("g", Guid.NewGuid()), new XAttribute("id", "unmapped"), new XAttribute("name", "Keep"), new XElement("shapeLst")));
            return Encoding.UTF8.GetBytes(doc.ToString(SaveOptions.DisableFormatting));
        });
        Require(!p.CanCreateLayer(p.Slides.Single()), "Ambiguous layer source was eligible"); Reject(() => p.CreateLayer(p.Slides.Single(), new())); Require(!p.CanUndo, "Ambiguous source was rewritten"); Exact(p);
    }
});
Check("Outer transaction failure preserves an existing Redo branch and all layer bytes", () =>
{
    var p = New(); p.RenameSlide(p.Slides.Single(), "Redo name"); p.Undo();
    Reject(() => p.RunTransaction(() => { p.CreateLayer(p.Slides.Single(), new()); throw new InvalidOperationException("Injected failure"); }));
    Require(p.Slides.Single().Layers.Count == 0 && p.CanRedo && !p.CanUndo, "Failed outer transaction leaked layer/history"); Exact(p); p.Redo(); Require(p.Slides.Single().Name == "Redo name", "Failure lost Redo");
});
Check("Qualified project namespaces are preserved for new layer and child source", () =>
{
    XNamespace ns = "urn:storycanvas:layer-test";
    var p = Alter(New(), (name, bytes) =>
    {
        if (!name.StartsWith("story/") || !name.EndsWith(".xml") || name.Contains("/_rels/")) return bytes;
        var doc = XDocument.Parse(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'));
        foreach (var element in doc.Descendants().Where(e => e.Name.Namespace == XNamespace.None)) element.Name = ns + element.Name.LocalName;
        return Encoding.UTF8.GetBytes(doc.ToString(SaveOptions.DisableFormatting));
    });
    var layer = p.CreateLayer(p.Slides.Single(), new()); var node = LayerXml(p); Require(node.DescendantsAndSelf().All(e => e.Name.Namespace == ns), "New layer lost target namespace"); var second = p.CreateLayer(p.Slides.Single(), new() { Name = "Second" }); p.ReorderLayer(p.Slides.Single(), layer.Id, 1); Require(p.Slides.Single().Layers.Last().Id == layer.Id, "Qualified layer order failed"); var clone = p.DuplicateLayer(p.Slides.Single(), layer.Id); Require(p.Slides.Single().Layers.Last().Id == clone.Id, "Qualified layer duplicate failed"); p.Undo(); p.Undo(); p.Undo(); p.Undo(); Exact(p);
});


Check("Existing layer name and visibility properties survive save/reopen as one exact Undo", () =>
{
    var p = New(); var layer = p.CreateLayer(p.Slides.Single(), new() { Name = "Details", DurationMilliseconds = 8500 });
    p.CreateObject(p.Slides.Single(), new() { Text = "Retain this layer content" }, layer.Id);
    var before = p.GetPackagePartBytes(p.Slides.Single().PartName); var original = p.GetLayerProperties(p.Slides.Single(), layer.Id);
    var changed = original with { Name = "Questions & answers <1>", HideOtherLayers = false, HideBaseObjects = true, HideWhenFinished = true, PauseBaseTimeline = true, PreventBackgroundInteraction = true };
    p.SetLayerProperties(p.Slides.Single(), layer.Id, changed);
    var output = Next(); p.SaveCopy(output); var reopened = StoryProject.Open(output); var saved = reopened.Slides.Single().Layers.Single();
    Require(reopened.GetLayerProperties(reopened.Slides.Single(), layer.Id) == changed && saved.Objects.Single().Text == "Retain this layer content" && saved.MinimumTimelineMilliseconds == 8500, "Layer settings/name/content were lost");
    p.Undo(); Require(before.SequenceEqual(p.GetPackagePartBytes(p.Slides.Single().PartName)) && p.GetLayerProperties(p.Slides.Single(), layer.Id) == original, "Property edit was not one exact Undo");
    p.Redo(); Require(p.GetLayerProperties(p.Slides.Single(), layer.Id) == changed, "Property Redo lost settings");
});
Check("Unchanged layer properties create no history and preserve a Redo branch", () =>
{
    var p = New(); var l = p.CreateLayer(p.Slides.Single(), new()); var initial = p.GetLayerProperties(p.Slides.Single(), l.Id);
    p.SetLayerProperties(p.Slides.Single(), l.Id, initial with { Name = "Rename" }); p.Undo(); Require(p.CanRedo, "Setup lacks Redo");
    p.SetLayerProperties(p.Slides.Single(), l.Id, initial); Require(p.CanRedo, "No-op properties discarded Redo"); p.Undo(); Require(!p.CanUndo, "No-op properties created history"); Exact(p);
});
Check("Property edit preserves unknown layer content, timeline, comments and other XML bytes", () =>
{
    var seed = New(); var layer = seed.CreateLayer(seed.Slides.Single(), new()); var edited = Next(); seed.SaveCopy(edited);
    var p = Alter(StoryProject.Open(edited), (part, bytes) =>
    {
        if (part != seed.Slides.Single().PartName) return bytes;
        return Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Replace("<shapeLst />", "<!--Keep layer extension--><extension owner='future'>Keep &amp; preserve</extension><shapeLst />"));
    });
    var before = Encoding.UTF8.GetString(p.GetPackagePartBytes(p.Slides.Single().PartName)); Require(before.Contains("Keep layer extension"), "Extension fixture was not applied");
    p.SetLayerProperties(p.Slides.Single(), layer.Id, p.GetLayerProperties(p.Slides.Single(), layer.Id) with { Name = "Renamed" });
    var after = Encoding.UTF8.GetString(p.GetPackagePartBytes(p.Slides.Single().PartName));
    Require(after == before.Replace("name=\"New layer\"", "name=\"Renamed\""), "A rename rewrote unrelated lexical source"); p.Undo(); Exact(p);
});
Check("Invalid/duplicate names and foreign/stale layer targets reject atomically", () =>
{
    var p = New(); var first = p.CreateLayer(p.Slides.Single(), new() { Name = "First" }); var second = p.CreateLayer(p.Slides.Single(), new() { Name = "Second" });
    var settings = p.GetLayerProperties(p.Slides.Single(), first.Id); var before = p.GetPackagePartBytes(p.Slides.Single().PartName);
    foreach (var name in new[] { " ", " second ", "bad\nname", new string('x', 256) }) Reject(() => p.SetLayerProperties(p.Slides.Single(), first.Id, settings with { Name = name }));
    var foreign = New(); Require(!p.CanEditLayerProperties(foreign.Slides.Single(), first.Id) && !p.CanEditLayerProperties(p.Slides.Single(), "") && !p.CanEditLayerProperties(null, null), "Foreign/base/null layer eligible");
    Reject(() => p.SetLayerProperties(foreign.Slides.Single(), first.Id, settings)); Reject(() => p.GetLayerProperties(p.Slides.Single(), Guid.NewGuid().ToString()));
    Require(before.SequenceEqual(p.GetPackagePartBytes(p.Slides.Single().PartName)), "Rejected properties changed source");
});
Check("Unmapped missing flags, conflicting visibility, localized names and Dialog types remain read-only", () =>
{
    foreach (var change in new Action<XElement>[] {
        e => e.Attribute("modal")!.Remove(), e => e.SetAttributeValue("hideEnd", "1"),
        e => e.Element("tmProps")!.SetAttributeValue("hideAll", "true"),
        e => e.Element("localizedName")!.Add(new XElement("entry", "Translation")),
        e => e.SetAttributeValue("presentAs", "Dialog"), e => e.Add(new XElement("tmProps")) })
    {
        var seed = New(); var l = seed.CreateLayer(seed.Slides.Single(), new()); var saved = Next(); seed.SaveCopy(saved);
        var p = Alter(StoryProject.Open(saved), (part, bytes) => { if (part != seed.Slides.Single().PartName) return bytes; var doc = XDocument.Parse(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF')); change(doc.Descendants().Single(e => e.Name.LocalName == "sldLayer")); return Encoding.UTF8.GetBytes(doc.ToString(SaveOptions.DisableFormatting)); });
        Require(!p.CanEditLayerProperties(p.Slides.Single(), l.Id), "Unmapped layer properties were enabled"); Reject(() => p.GetLayerProperties(p.Slides.Single(), l.Id)); Require(!p.CanUndo, "Property probe created history"); Exact(p);
    }
});
Check("Property failure in an outer transaction restores exact bytes and the old Redo branch", () =>
{
    var p = New(); var l = p.CreateLayer(p.Slides.Single(), new()); var original = p.GetLayerProperties(p.Slides.Single(), l.Id);
    p.SetLayerProperties(p.Slides.Single(), l.Id, original with { Name = "Redo this name" }); p.Undo(); var before = p.GetPackagePartBytes(p.Slides.Single().PartName);
    Reject(() => p.RunTransaction(() => { p.SetLayerProperties(p.Slides.Single(), l.Id, original with { HideBaseObjects = true, Name = "Rollback" }); throw new InvalidOperationException("Injected failure"); }));
    Require(p.CanRedo && before.SequenceEqual(p.GetPackagePartBytes(p.Slides.Single().PartName)), "Property rollback lost bytes/Redo"); p.Redo(); Require(p.Slides.Single().Layers.Single().Name == "Redo this name", "Original Redo was replaced");
});


Check("Layer ordering retains identities, objects, settings and saved source through one exact Undo", () =>
{
    var p = New(); var a = p.CreateLayer(p.Slides.Single(), new() { Name = "First" }); var b = p.CreateLayer(p.Slides.Single(), new() { Name = "Second" }); var c = p.CreateLayer(p.Slides.Single(), new() { Name = "Third" });
    p.CreateObject(p.Slides.Single(), new() { Text = "Content on first layer" }, a.Id); var part = p.Slides.Single().PartName; var before = p.GetPackagePartBytes(part);
    var old = Xml(p, part).Descendants().Where(e => e.Name.LocalName == "sldLayer").ToDictionary(e => e.Attribute("g")!.Value, e => e.ToString(SaveOptions.DisableFormatting));
    p.ReorderLayer(p.Slides.Single(), a.Id, 2); Require(p.Slides.Single().Layers.Select(l => l.Id).SequenceEqual(new[] { b.Id, c.Id, a.Id }), "Source/model layer order did not change");
    var output = Next(); p.SaveCopy(output); var reopened = StoryProject.Open(output); Require(reopened.Slides.Single().Layers.Select(l => l.Id).SequenceEqual(new[] { b.Id, c.Id, a.Id }), "Saved layer order changed");
    foreach (var node in Xml(p, part).Descendants().Where(e => e.Name.LocalName == "sldLayer")) Require(old[node.Attribute("g")!.Value] == node.ToString(SaveOptions.DisableFormatting), "Order rewrote layer internals");
    p.Undo(); Require(before.SequenceEqual(p.GetPackagePartBytes(part)), "Order was not one exact Undo"); p.Redo(); Require(p.Slides.Single().Layers.Last().Objects.Single().Text == "Content on first layer", "Redo lost layer content");
});
Check("No-op layer order preserves Redo and out-of-range/foreign/base targets reject without mutations", () =>
{
    var p = New(); var a = p.CreateLayer(p.Slides.Single(), new() { Name = "First" }); var b = p.CreateLayer(p.Slides.Single(), new() { Name = "Second" });
    p.ReorderLayer(p.Slides.Single(), a.Id, 1); p.Undo(); var before = p.GetPackagePartBytes(p.Slides.Single().PartName); p.ReorderLayer(p.Slides.Single(), a.Id, 0); Require(p.CanRedo, "No-op order discarded Redo");
    var foreign = New(); Require(!p.CanReorderLayer(foreign.Slides.Single(), a.Id) && !p.CanReorderLayer(p.Slides.Single(), ""), "Foreign/base layer eligible");
    Reject(() => p.ReorderLayer(p.Slides.Single(), a.Id, -1)); Reject(() => p.ReorderLayer(p.Slides.Single(), a.Id, 2)); Reject(() => p.ReorderLayer(foreign.Slides.Single(), a.Id, 0)); Reject(() => p.ReorderLayer(p.Slides.Single(), Guid.NewGuid().ToString(), 0));
    Require(before.SequenceEqual(p.GetPackagePartBytes(p.Slides.Single().PartName)) && p.CanRedo, "Rejected order lost source/Redo");
});
Check("Layer order rejects unknown list children, explicit ordering fields and duplicate source identities", () =>
{
    foreach (var kind in new[] { "unknown", "order", "duplicate", "list" })
    {
        var seed = New(); var l = seed.CreateLayer(seed.Slides.Single(), new()); var file = Next(); seed.SaveCopy(file);
        var p = Alter(StoryProject.Open(file), (part, bytes) =>
        {
            if (part != seed.Slides.Single().PartName) return bytes; var doc = XDocument.Parse(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF')); var list = doc.Root!.Element("sldLayerLst")!; var node = list.Elements().Single();
            if (kind == "unknown") list.Add(new XElement("futureLayer", new XAttribute("g", Guid.NewGuid())));
            if (kind == "order") node.SetAttributeValue("zOrder", "1"); if (kind == "duplicate") list.Add(new XElement(node)); if (kind == "list") doc.Root.Add(new XElement("sldLayerLst"));
            return Encoding.UTF8.GetBytes(doc.ToString(SaveOptions.DisableFormatting));
        });
        Require(!p.CanReorderLayer(p.Slides.Single(), l.Id), "Ambiguous ordering enabled"); Reject(() => p.ReorderLayer(p.Slides.Single(), l.Id, 0)); Require(!p.CanUndo, "Order probe changed history"); Exact(p);
    }
});
Check("Failed outer layer ordering restores every source byte and pre-existing Redo", () =>
{
    var p = New(); var a = p.CreateLayer(p.Slides.Single(), new() { Name = "First" }); var b = p.CreateLayer(p.Slides.Single(), new() { Name = "Second" });
    p.RenameSlide(p.Slides.Single(), "Redo slide"); p.Undo(); var before = p.GetPackagePartBytes(p.Slides.Single().PartName);
    Reject(() => p.RunTransaction(() => { p.ReorderLayer(p.Slides.Single(), a.Id, 1); throw new InvalidOperationException("Injected order failure"); }));
    Require(p.CanRedo && before.SequenceEqual(p.GetPackagePartBytes(p.Slides.Single().PartName)), "Order rollback lost source/Redo"); p.Redo(); Require(p.Slides.Single().Name == "Redo slide", "Old Redo changed");
});


Check("Deleting an empty layer retains siblings and every shared part with exact Undo/Redo", () =>
{
    var seed = New(); var keep = seed.CreateLayer(seed.Slides.Single(), new() { Name = "Keep" }); var remove = seed.CreateLayer(seed.Slides.Single(), new() { Name = "Remove", HideBaseObjects = true, DurationMilliseconds = 6500 });
    seed.CreateObject(seed.Slides.Single(), new() { Text = "Retained sibling content" }, keep.Id); var baseline = Next(); seed.SaveCopy(baseline); var p = StoryProject.Open(baseline);
    var part = p.Slides.Single().PartName; Require(p.CanDeleteEmptyLayer(p.Slides.Single(), remove.Id), "Empty layer not eligible"); p.DeleteEmptyLayer(p.Slides.Single(), remove.Id);
    var output = Next(); p.SaveCopy(output); var reopened = StoryProject.Open(output); Require(reopened.Slides.Single().Layers.Single().Id == keep.Id && reopened.Slides.Single().Layers.Single().Objects.Single().Text == "Retained sibling content", "Deletion changed sibling content");
    using (var originalZip = ZipFile.OpenRead(baseline)) using (var editedZip = ZipFile.OpenRead(output))
    {
        Require(originalZip.Entries.Select(e => e.FullName).SequenceEqual(editedZip.Entries.Select(e => e.FullName)), "Deletion removed shared package parts");
        foreach (var entry in originalZip.Entries.Where(e => e.FullName != part)) { using var a = entry.Open(); using var b = editedZip.GetEntry(entry.FullName)!.Open(); using var aa = new MemoryStream(); using var bb = new MemoryStream(); a.CopyTo(aa); b.CopyTo(bb); Require(aa.ToArray().SequenceEqual(bb.ToArray()), "Deletion rewrote another part: " + entry.FullName); }
    }
    p.Undo(); Require(!p.CanUndo && p.Slides.Single().Layers.Single(l => l.Id == remove.Id).MinimumTimelineMilliseconds == 6500, "Delete not one Undo"); Exact(p); p.Redo(); Require(p.Slides.Single().Layers.All(l => l.Id != remove.Id), "Delete Redo lost target identity");
});
Check("Nonempty, base, foreign and stale layers cannot be deleted", () =>
{
    var p = New(); var l = p.CreateLayer(p.Slides.Single(), new()); p.CreateObject(p.Slides.Single(), new() { Text = "Keep content" }, l.Id); var before = p.GetPackagePartBytes(p.Slides.Single().PartName);
    Require(!p.CanDeleteEmptyLayer(p.Slides.Single(), l.Id) && !p.CanDeleteEmptyLayer(p.Slides.Single(), "") && !p.CanDeleteEmptyLayer(null, null), "Content/base/null target eligible");
    Reject(() => p.DeleteEmptyLayer(p.Slides.Single(), l.Id)); var foreign = New(); Reject(() => p.DeleteEmptyLayer(foreign.Slides.Single(), l.Id)); Reject(() => p.DeleteEmptyLayer(p.Slides.Single(), Guid.NewGuid().ToString()));
    Require(before.SequenceEqual(p.GetPackagePartBytes(p.Slides.Single().PartName)), "Rejected deletion changed content");
});
Check("References to layer or timeline identities in attributes and embedded text block deletion atomically", () =>
{
    foreach (var useText in new[] { false, true })
    {
        var seed = New(); var l = seed.CreateLayer(seed.Slides.Single(), new()); var timeline = LayerXml(seed).Element("tmProps")!.Attribute("g")!.Value; var file = Next(); seed.SaveCopy(file);
        var p = Alter(StoryProject.Open(file), (part, bytes) =>
        {
            if (part != "story/story.xml") return bytes; var doc = XDocument.Parse(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'));
            doc.Root!.Add(useText ? new XElement("future", "embedded:{" + timeline.ToUpperInvariant() + "}") : new XElement("future", new XAttribute("target", "layer:" + l.Id)));
            return Encoding.UTF8.GetBytes(doc.ToString(SaveOptions.DisableFormatting));
        });
        var before = p.GetPackagePartBytes(p.Slides.Single().PartName); Reject(() => p.DeleteEmptyLayer(p.Slides.Single(), l.Id)); Require(!p.CanUndo && before.SequenceEqual(p.GetPackagePartBytes(p.Slides.Single().PartName)), "Referenced layer was partly deleted"); Exact(p);
    }
});
Check("Empty-layer deletion rollback retains old Redo and ambiguous/triggered/unknown layers stay read-only", () =>
{
    var p = New(); var l = p.CreateLayer(p.Slides.Single(), new()); p.RenameSlide(p.Slides.Single(), "Redo name"); p.Undo(); var before = p.GetPackagePartBytes(p.Slides.Single().PartName);
    Reject(() => p.RunTransaction(() => { p.DeleteEmptyLayer(p.Slides.Single(), l.Id); throw new InvalidOperationException("Injected deletion failure"); })); Require(p.CanRedo && before.SequenceEqual(p.GetPackagePartBytes(p.Slides.Single().PartName)), "Deletion rollback lost bytes/Redo"); p.Redo(); Require(p.Slides.Single().Name == "Redo name", "Original Redo lost");
    foreach (var kind in new[] { "trigger", "unknown", "missing" })
    {
        var file = Next(); p.SaveCopy(file); var changed = Alter(StoryProject.Open(file), (part, bytes) => { if (part != p.Slides.Single().PartName) return bytes; var doc = XDocument.Parse(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF')); var layer = doc.Descendants().Single(e => e.Name.LocalName == "sldLayer"); if (kind == "trigger") layer.Element("trigLst")!.Add(new XElement("trig")); if (kind == "unknown") layer.Add(new XElement("futureLayerData")); if (kind == "missing") layer.Element("shapeLst")!.Remove(); return Encoding.UTF8.GetBytes(doc.ToString(SaveOptions.DisableFormatting)); });
        Require(!changed.CanDeleteEmptyLayer(changed.Slides.Single(), l.Id), "Unmapped empty-layer ownership enabled"); Reject(() => changed.DeleteEmptyLayer(changed.Slides.Single(), l.Id)); Require(!changed.CanUndo, "Read-only deletion changed history"); Exact(changed);
    }
});


Check("Independent layer duplication preserves content, geometry, timing and settings with fresh IDs and one Undo", () =>
{
    var p = New(); var l = p.CreateLayer(p.Slides.Single(), new() { Name = "Details", DurationMilliseconds = 8500, HideBaseObjects = true, HideWhenFinished = true, PauseBaseTimeline = true, PreventBackgroundInteraction = true });
    p.CreateObject(p.Slides.Single(), new() { Text = "Independent text", X = 91, Y = 42, Width = 410, Height = 80 }, l.Id); p.CreateObject(p.Slides.Single(), new() { Type = StoryNewObjectType.Oval, Text = "Practice", X = 500, Y = 140, Width = 160, Height = 100 }, l.Id);
    var slide = p.Slides.Single(); var original = slide.Layers.Single(); var before = p.GetPackagePartBytes(slide.PartName); var sourceXml = LayerXml(p).ToString(SaveOptions.DisableFormatting);
    Require(p.CanDuplicateLayer(slide, l.Id), "Mapped layer disabled"); var copy = p.DuplicateLayer(slide, l.Id);
    Require(copy.Id != l.Id && copy.Name == "Details copy" && p.Slides.Single().Layers.Select(x => x.Id).SequenceEqual(new[] { l.Id, copy.Id }), "Copy name/order/identity wrong");
    Require(p.GetLayerProperties(p.Slides.Single(), copy.Id) with { Name = original.Name } == p.GetLayerProperties(p.Slides.Single(), l.Id), "Layer settings changed");
    var expected = original.Objects.Select(o => (o.Text,o.Kind,o.X,o.Y,o.Width,o.Height,o.StartMs,o.DurationMs)); var actual = copy.Objects.Select(o => (o.Text,o.Kind,o.X,o.Y,o.Width,o.Height,o.StartMs,o.DurationMs)); Require(expected.SequenceEqual(actual), "Duplicate changed content/geometry/timing");
    var doc = Xml(p, slide.PartName); var source = doc.Descendants().Single(e => e.Name.LocalName == "sldLayer" && e.Attribute("g")!.Value == l.Id); var clone = doc.Descendants().Single(e => e.Name.LocalName == "sldLayer" && e.Attribute("g")!.Value == copy.Id);
    var ids = source.DescendantsAndSelf().Attributes().Where(a => a.Name.LocalName is "g" or "verG").Select(a => a.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
    Require(source.ToString(SaveOptions.DisableFormatting) == sourceXml && clone.DescendantsAndSelf().Attributes().Where(a => a.Name.LocalName is "g" or "verG").All(a => !ids.Contains(a.Value)), "Duplication changed source or reused an owned ID");
    var output = Next(); p.SaveCopy(output); Require(StoryProject.Open(output).Slides.Single().Layers.Single(x => x.Id == copy.Id).Objects.Count == 2, "Duplicate not persisted"); p.Undo(); Require(before.SequenceEqual(p.GetPackagePartBytes(slide.PartName)), "Duplicate was not one exact Undo"); p.Redo(); Require(p.Slides.Single().Layers.Last().Id == copy.Id, "Redo regenerated duplicate identity");
});
Check("Empty layer copies have collision-safe Unicode names and reject foreign/base/stale ownership", () =>
{
    var p = New(); var l = p.CreateLayer(p.Slides.Single(), new() { Name = "Details" }); p.CreateLayer(p.Slides.Single(), new() { Name = "Details copy" }); p.CreateLayer(p.Slides.Single(), new() { Name = "Details copy 2" });
    Require(p.DuplicateLayer(p.Slides.Single(), l.Id).Name == "Details copy 3", "Copy name collision"); var longName = string.Concat(Enumerable.Repeat("😀", 127)) + "X"; var unicode = p.CreateLayer(p.Slides.Single(), new() { Name = longName }); var copy = p.DuplicateLayer(p.Slides.Single(), unicode.Id); System.Xml.XmlConvert.VerifyXmlChars(copy.Name); Require(copy.Name.Length <=255 && copy.Name.EndsWith(" copy"), "Unicode copy name was split/out of bounds");
    var foreign = New(); Require(!p.CanDuplicateLayer(null,null) && !p.CanDuplicateLayer(p.Slides.Single(),"") && !p.CanDuplicateLayer(foreign.Slides.Single(),l.Id), "Null/base/foreign layer eligible"); var before = p.GetPackagePartBytes(p.Slides.Single().PartName); Reject(() => p.DuplicateLayer(foreign.Slides.Single(), l.Id)); Reject(() => p.DuplicateLayer(p.Slides.Single(), Guid.NewGuid().ToString())); Require(before.SequenceEqual(p.GetPackagePartBytes(p.Slides.Single().PartName)), "Rejected duplicate changed source");
});
Check("Unmapped layer behavior, backgrounds, markers, transitions, metadata and object ownership reject before cloning", () =>
{
    foreach (var change in new Action<XElement>[] { e => e.SetAttributeValue("future", "keep"), e => e.SetAttributeValue("seek", "true"), e => e.SetAttributeValue("labeledBy", Guid.NewGuid()), e => e.Element("bg")!.Element("lineStyle")!.SetAttributeValue("w", "17"), e => e.Element("trans")!.Add(new XElement("future")), e => e.Element("tmProps")!.Element("markers")!.Add(new XElement("marker")), e => e.Element("shapeLst")!.Add(new XElement("unknown", new XAttribute("g", Guid.NewGuid()))) })
    {
        var seed = New(); var l = seed.CreateLayer(seed.Slides.Single(), new()); var file = Next(); seed.SaveCopy(file);
        var p = Alter(StoryProject.Open(file), (part, bytes) => { if (part != seed.Slides.Single().PartName) return bytes; var doc = XDocument.Parse(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF')); change(doc.Descendants().Single(e => e.Name.LocalName == "sldLayer")); return Encoding.UTF8.GetBytes(doc.ToString(SaveOptions.DisableFormatting)); });
        Require(!p.CanDuplicateLayer(p.Slides.Single(), l.Id), "Unmapped layer duplicate enabled"); Reject(() => p.DuplicateLayer(p.Slides.Single(), l.Id)); Require(!p.CanUndo && p.Slides.Single().Layers.Count == 1, "Rejected clone partly inserted a layer"); Exact(p);
    }
});
Check("Layer duplication rollback preserves source, original objects and the old Redo branch", () =>
{
    var p = New(); var l = p.CreateLayer(p.Slides.Single(), new()); p.CreateObject(p.Slides.Single(), new() { Text = "Keep original" }, l.Id); p.RenameSlide(p.Slides.Single(), "Redo slide"); p.Undo(); var before = p.GetPackagePartBytes(p.Slides.Single().PartName);
    Reject(() => p.RunTransaction(() => { p.DuplicateLayer(p.Slides.Single(), l.Id); throw new InvalidOperationException("Injected clone failure"); })); Require(before.SequenceEqual(p.GetPackagePartBytes(p.Slides.Single().PartName)) && p.CanRedo && p.Slides.Single().Layers.Count == 1, "Clone rollback leaked source/history"); p.Redo(); Require(p.Slides.Single().Name == "Redo slide", "Clone failure lost original Redo");
});
Check("Mapped native image content duplicates between same-project layers without changing media bytes or original source", () =>
{
    using var inventory = JsonDocument.Parse(File.ReadAllText(Path.Combine(root,"docs/corpus-v05-check-results.json"),Encoding.UTF8)); var transferred = false;
    foreach (var sample in inventory.RootElement.GetProperty("cases").EnumerateArray().Where(c => c.GetProperty("Status").GetString() == "passed"))
    {
        var path = CorpusPaths.Resolve(sample.GetProperty("File").GetString()!); var p = StoryProject.Open(path); var slide = p.Slides.FirstOrDefault(s => p.CanCreateLayer(s) && s.Objects.Any(o => o.ImagePartName != null && p.CanDuplicateObjects(new[] {o}))); if (slide == null) continue;
        var image = slide.Objects.First(o => o.ImagePartName != null && p.CanDuplicateObjects(new[] {o})); var originalHash = Hash(path); var layer = p.CreateLayer(slide, new() { Name = "Image clone proof " + Guid.NewGuid().ToString("N")[..8] });
        p.PasteObjects(p.CopyObjects(new[] {image}),p.Slides.Single(s => s.PartName == slide.PartName),layer.Id,0,0); var copy = p.DuplicateLayer(p.Slides.Single(s => s.PartName == slide.PartName),layer.Id); var output = Next(); p.SaveCopy(output);
        var reopened = StoryProject.Open(output); var copied = reopened.Slides.Single(s => s.PartName == slide.PartName).Layers.Single(l => l.Id == copy.Id).Objects.Single(); Require(copied.ImagePartName == image.ImagePartName && copied.Id != image.Id && reopened.GetMediaBytes(copied.ImagePartName!).SequenceEqual(p.GetMediaBytes(image.ImagePartName!)), "Layer image identity/media ownership changed");
        p.Undo();p.Undo();p.Undo();Require(!p.CanUndo && Hash(path) == originalHash,"Image layer clone changed original/history"); var undone=Next();p.SaveCopy(undone);Require(Hash(undone)==originalHash,"Image layer complete Undo changed original bytes");transferred=true;break;
    }
    Require(transferred,"No mapped native image fixture available");
});

var corpusSupported = 0; var corpusGuarded = 0; var originalLayerOrders = 0;
if (!args.Contains("--fixtures-only"))
{
    using var inventory = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "docs/corpus-v05-check-results.json"), Encoding.UTF8));
    foreach (var sample in inventory.RootElement.GetProperty("cases").EnumerateArray().Where(c => c.GetProperty("Status").GetString() == "passed"))
    {
        var path = CorpusPaths.Resolve(sample.GetProperty("File").GetString()!);
        Check("Original-course layer creation/preservation: " + Path.GetFileName(path), () =>
        {
            var originalHash = Hash(path); var p = StoryProject.Open(path); var candidate = p.Slides.FirstOrDefault(p.CanCreateLayer);
            if (candidate == null)
            {
                corpusGuarded++; Require(p.Slides.All(s => !p.CanCreateLayer(s)), "Unsupported slide was eligible");
                if (p.Slides.Count > 0) Reject(() => p.CreateLayer(p.Slides[0], new()));
                Require(!p.CanUndo && Hash(path) == originalHash, "Guarded source was changed"); return;
            }
            corpusSupported++;
            var existing = p.Slides.FirstOrDefault(s => s.Layers.Count > 1 && p.CanReorderLayer(s, s.Layers[0].Id));
            if (existing != null)
            {
                var beforeOrder = p.GetPackagePartBytes(existing.PartName); var moving = existing.Layers[0].Id;
                p.ReorderLayer(existing, moving, existing.Layers.Count - 1); var reordered = Next(); p.SaveCopy(reordered);
                Require(StoryProject.Open(reordered).Slides.Single(s => s.PartName == existing.PartName).Layers.Last().Id == moving, "Original native layers did not retain saved order");
                p.Undo(); Require(beforeOrder.SequenceEqual(p.GetPackagePartBytes(existing.PartName)), "Original native order Undo changed bytes"); File.Delete(reordered); originalLayerOrders++;
                candidate = p.Slides.Single(s => s.PartName == candidate.PartName);
            }
            var oldLayerCount = candidate.Layers.Count; var part = candidate.PartName;
            var layer = p.CreateLayer(candidate, new() { Name = "StoryCanvas proof " + Guid.NewGuid().ToString("N")[..8], HideBaseObjects = true, DurationMilliseconds = 5200 });
            p.DeleteEmptyLayer(p.Slides.Single(s => s.PartName == part), layer.Id); var deleted = Next(); p.SaveCopy(deleted);
            Require(StoryProject.Open(deleted).Slides.Single(s => s.PartName == part).Layers.All(l => l.Id != layer.Id), "Actual-course empty-layer deletion did not persist"); p.Undo(); File.Delete(deleted);
            var current = p.Slides.Single(s => s.PartName == part); p.CreateObject(current, new() { Text = "New layer preservation proof" }, layer.Id);
            p.SetLayerProperties(current, layer.Id, p.GetLayerProperties(current, layer.Id) with { Name = "Updated proof " + Guid.NewGuid().ToString("N")[..8], HideWhenFinished = true, PauseBaseTimeline = true });
            var duplicated = p.DuplicateLayer(p.Slides.Single(s => s.PartName == part), layer.Id); Require(duplicated.Objects.Single().Text == "New layer preservation proof", "Original-course layer clone lost content");
            var output = Next(); p.SaveCopy(output); var reopened = StoryProject.Open(output); var savedLayer = reopened.Slides.Single(s => s.PartName == part).Layers.Single(l => l.Id == layer.Id);
            Require(savedLayer.HideBaseObjects && savedLayer.MinimumTimelineMilliseconds == 5200 && savedLayer.Objects.Single().Text == "New layer preservation proof", "Actual-course layer content/settings failed save/reopen");
            p.Undo(); p.Undo(); p.Undo(); p.Undo(); Require(!p.CanUndo && p.Slides.Single(s => s.PartName == part).Layers.Count == oldLayerCount, "Actual-course Undo left a layer");
            var undone = Next(); p.SaveCopy(undone); Require(Hash(undone) == originalHash && Hash(path) == originalHash, "Actual source/unknown package bytes changed"); File.Delete(output); File.Delete(undone);
        });
    }
}

var report = new { timestamp_utc = DateTimeOffset.UtcNow, core_sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(StoryProject).Assembly.Location))), passed = cases.Count - failed, failed, cases, corpus_supported = corpusSupported, corpus_guarded = corpusGuarded, original_layer_order_samples = originalLayerOrders,
    scope = "Independent layer factory/source ownership, settings, actual object authoring, save/reopen, original-byte Undo, rollback and namespaces. Native and editor behavior require separate checks." };
Directory.CreateDirectory(Path.Combine(root, "docs")); CorpusPaths.WriteAllText(Path.Combine(root, "docs/layer-creation-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false)); Console.WriteLine(JsonSerializer.Serialize(report));
if (failed == 0 && args.Contains("--prepare-native"))
{
    var folder = Path.Combine(root, "check-results/native-layer-duplicate-v023"); Directory.CreateDirectory(folder); var stamp = Guid.NewGuid().ToString("N")[..8];
    var p = StoryProject.CreateNew(Path.Combine(folder, "layer-seed-" + stamp + ".story"), new() { Title = "Layer source check" });
    p.CreateObject(p.Slides.Single(), new() { Text = "Base slide content", X = 100, Y = 100, Width = 900, Height = 100 });
    var layer = p.CreateLayer(p.Slides.Single(), new() { Name = "Details", HideBaseObjects = true, DurationMilliseconds = 8500 });
    p.CreateObject(p.Slides.Single(), new() { Text = "Content on the new Details layer", X = 100, Y = 180, Width = 1000, Height = 100 }, layer.Id);
    p.SetLayerProperties(p.Slides.Single(), layer.Id, p.GetLayerProperties(p.Slides.Single(), layer.Id) with { Name = "Updated details", HideOtherLayers = false, HideWhenFinished = true, PauseBaseTimeline = true, PreventBackgroundInteraction = true });
    p.CreateLayer(p.Slides.Single(), new() { Name = "Practice" }); p.CreateLayer(p.Slides.Single(), new() { Name = "Summary" });
    p.ReorderLayer(p.Slides.Single(), layer.Id, 1);
    var deletedLayerId = p.Slides.Single().Layers.Single(l => l.Name == "Practice").Id; p.DeleteEmptyLayer(p.Slides.Single(), deletedLayerId);
    var duplicateLayer = p.DuplicateLayer(p.Slides.Single(), layer.Id);
    var output = Path.Combine(folder, "layer-authored-" + stamp + ".story"); p.SaveCopy(output);
    CorpusPaths.WriteAllText(Path.Combine(root, "docs/native-layer-fixture.json"), JsonSerializer.Serialize(new { authored = output, core_sha256 = report.core_sha256, authored_sha256 = Hash(output), layer_id = layer.Id, deleted_layer_id = deletedLayerId, duplicate_layer_id = duplicateLayer.Id }, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false)); Console.WriteLine("Native layer fixture: " + output);
}
if (failed == 0) Directory.Delete(temporary, true); return failed == 0 ? 0 : 1;
