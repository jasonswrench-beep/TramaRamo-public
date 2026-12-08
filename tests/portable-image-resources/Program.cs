using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using TramaRamo.Core;

var root = Path.GetFullPath(args.Length > 0 ? args[0] : Environment.CurrentDirectory);
var temp = Path.Combine(Path.GetTempPath(), "StoryCanvasPortableImageResources", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(temp);
var cases = new List<object>(); var failures = 0; var serial = 0;
const string Asset = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa", Media = "story/media/R6PRpcv9Xzx4.png", SlidePart = "story/slides/one.xml", RootPart = "story/story.xml", RelPart = "story/slides/_rels/one.xml.rels";
const string RelNs = "http://schemas.openxmlformats.org/package/2006/relationships", TypeNs = "http://schemas.openxmlformats.org/package/2006/content-types";
byte[] Image() => Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+ip1sAAAAASUVORK5CYII=");
byte[] Bytes(string s) => Encoding.UTF8.GetBytes(s);
string Hash(byte[] b) => Convert.ToHexString(SHA256.HashData(b));
string FileHash(string p) => Hash(File.ReadAllBytes(p));
void Require(bool value, string message) { if (!value) throw new InvalidDataException(message); }
void Reject(Action action) { try { action(); } catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or IOException or InvalidDataException or JsonException or FormatException or System.Xml.XmlException) { return; } throw new Exception("Expected rejection"); }
void Check(string name, Action action) { try { action(); cases.Add(new { name, passed = true }); } catch (Exception e) { failures++; cases.Add(new { name, passed = false, detail = e.ToString() }); } }
StoryProject Open(bool donor = false, string declaration = "", Dictionary<string, byte[]>? extras = null, string ns = "", bool catalog = true)
{
    var image = Image();
    if (declaration.Length == 0 && donor) declaration = "<media g='" + Asset + "' type='Png'><md5Checksum><stream>" + Convert.ToHexString(MD5.HashData(image)) + "</stream></md5Checksum></media>";
    var story = "<?xml version='1.0' encoding='utf-8'?><story " + (ns.Length > 0 ? "xmlns='" + ns + "' " : "") + "pG='scene' keep = 'exact'><propLst><sz w='720' h='540'/></propLst><mediaLst>" + declaration + "</mediaLst><sceneLst><scene g='scene' name='Scene'><sldIdLst><sldId>r1</sldId></sldIdLst></scene></sceneLst><unknown><![CDATA[keep <payload>]]></unknown></story>";
    var parts = new Dictionary<string, byte[]> {
        [RootPart] = Bytes(story), ["unknown.bin"] = [42, 0, 255],
        ["story/_rels/story.xml.rels"] = Bytes("<Relationships xmlns='" + RelNs + "'><Relationship Id='r1' Type='slide' Target='slides/one.xml'/></Relationships>"),
        [SlidePart] = Bytes("<sld g='slide' name='Slide'><shapeLst>" + (donor ? "<pic g='11111111-1111-4111-8111-111111111111' verG='22222222-2222-4222-8222-222222222222' name='Picture' state='7' zOrder='0' assetG='" + Asset + "'><loc l='10' t='20' r='210' b='120'/></pic>" : "") + "</shapeLst></sld>"),
        ["[Content_Types].xml"] = Bytes("<Types xmlns='" + TypeNs + "'><Default Extension='xml' ContentType='application/xml'/><Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/><Default Extension='bin' ContentType='application/octet-stream'/><Default Extension='png' ContentType='image/png'/><!--keep types--></Types>")
    };
    if (donor) { parts[Media] = image; parts[RelPart] = Bytes("<Relationships xmlns='" + RelNs + "'><Relationship Id='source-media' Type='media' Target='/" + Media + "'/></Relationships>"); }
    if (extras != null) foreach (var pair in extras) parts[pair.Key] = pair.Value;
    if (!catalog) parts.Remove("[Content_Types].xml");
    var path = Path.Combine(temp, "fixture-" + (++serial) + ".story");
    using (var zip = ZipFile.Open(path, ZipArchiveMode.Create)) foreach (var pair in parts) { using var stream = zip.CreateEntry(pair.Key, CompressionLevel.NoCompression).Open(); stream.Write(pair.Value); }
    return StoryProject.Open(path);
}
StoryObjectClipboard Clipboard(StoryProject p) => p.CopyObjects([p.Slides[0].Objects.Single()]);
StoryImageResourceBundle Bundle(StoryProject p) => p.CaptureClipboardImageResources(Clipboard(p));
string Save(StoryProject p) { var path = Path.Combine(temp, "saved-" + (++serial) + ".story"); p.SaveCopy(path); return path; }
string Xml(StoryProject p, string part) => Encoding.UTF8.GetString(p.GetPackagePartBytes(part));
void Exact(StoryProject p) => Require(FileHash(Save(p)) == FileHash(p.FilePath), "Undo did not restore the exact source package");

// Golden/malformed chunks generated independently with Python zlib CRC-32.
using (var vectors = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "tests/portable-image-resources/png-container-vectors.json"), Encoding.UTF8)))
foreach (var vector in vectors.RootElement.EnumerateArray())
{
    var name = vector.GetProperty("name").GetString()!; var accept = vector.GetProperty("accept").GetBoolean(); var bytes = Convert.FromBase64String(vector.GetProperty("data").GetString()!);
    Check("PNG container: " + name, () =>
    {
        var json = JsonSerializer.Serialize(new { format = "StoryCanvas.PngResources", version = 1, images = new[] { new { AssetId = Asset, SourcePart = Media, Sha256 = Hash(bytes), Data = Convert.ToBase64String(bytes) } } });
        if (!accept) Reject(() => StoryImageResourceBundle.FromJson(json));
        else { var parsed = StoryImageResourceBundle.FromJson(json); Require(parsed.ImageCount == 1 && parsed.TotalBytes == bytes.Length && parsed.TotalPixels == 1, "Valid PNG container lost resource data"); }
    });
}

Check("Resource snapshot survives JSON round-trip and source removal without opening a source path", () =>
{
    var donor = Open(true); var original = FileHash(donor.FilePath); var bundle = StoryImageResourceBundle.FromJson(Bundle(donor).ToJson());
    Require(bundle.ImageCount == 1 && bundle.TotalBytes == Image().Length && FileHash(donor.FilePath) == original && !donor.CanUndo, "Capture changed source or lost bytes");
    File.Delete(donor.FilePath); var recipient = Open(); var imported = recipient.ImportImageResources(bundle, recipient.Slides[0]).Single();
    Require(recipient.GetMediaBytes(imported.PartName)!.SequenceEqual(Image()), "Import still depended on the source project");
});
Check("Import gives fresh asset/part/link identities and one exact Undo/Redo with independent Save Copy", () =>
{
    var donor = Open(true); var target = Open(); var count = target.EntryCount; var slideBefore = target.GetPackagePartBytes(SlidePart); var imported = target.ImportImageResources(Bundle(donor), target.Slides[0]).Single();
    Require(imported.SourceAssetId == Asset && imported.AssetId != Asset && Guid.TryParse(imported.AssetId, out _) && imported.PartName != Media, "Resource identity reused source");
    Require(target.EntryCount == count + 2 && slideBefore.SequenceEqual(target.GetPackagePartBytes(SlidePart)) && target.Slides[0].Objects.Count == 0, "Resource import changed or pretended to paste objects");
    var rel = XDocument.Parse(Xml(target, RelPart)).Root!.Elements().Single();
    Require(rel.Attribute("Id")!.Value == imported.RelationshipId && rel.Attribute("Target")!.Value == "/" + imported.PartName && rel.Attribute("Type")!.Value == "media", "Wrong destination relationship");
    var reopened = StoryProject.Open(Save(target)); Require(reopened.GetMediaBytes(imported.PartName)!.SequenceEqual(Image()), "Imported bytes did not reopen");
    target.Undo(); Require(!target.CanUndo && target.EntryCount == count, "Resource import has multiple Undo entries"); Exact(target); target.Redo(); Require(target.GetMediaBytes(imported.PartName)!.SequenceEqual(Image()), "Redo lost immutable imported bytes");
});
Check("Registry namespaces, content types, encoding and unrelated source remain owned by the target", () =>
{
    var donor = Open(true); var target = Open(ns: "urn:target"); var text = Xml(target, RootPart).Replace("encoding='utf-8'", "encoding='utf-16'"); var encoding = new UnicodeEncoding(false, true, true);
    target.ApplyPackageChanges(new Dictionary<string, byte[]> { [RootPart] = encoding.GetPreamble().Concat(encoding.GetBytes(text)).ToArray() }, new Dictionary<string, byte[]>(), []);
    var originalSlide = target.GetPackagePartBytes(SlidePart); var result = target.ImportImageResources(Bundle(donor), target.Slides[0]).Single();
    var bytes = target.GetPackagePartBytes(RootPart); Require(bytes.AsSpan().StartsWith(new byte[] { 255, 254 }), "Registry encoding/BOM changed");
    var story = XDocument.Parse(encoding.GetString(bytes.AsSpan(2))); var media = story.Descendants().Single(e => e.Name.LocalName == "media");
    Require(media.Name.NamespaceName == "urn:target" && media.Attribute("g")!.Value == result.AssetId && encoding.GetString(bytes).Contains("keep = 'exact'"), "Registry namespace/lexical payload changed");
    var types = XDocument.Parse(Xml(target, "[Content_Types].xml")); Require(types.Root!.Elements().Any(e => e.Attribute("PartName")?.Value == "/" + result.PartName && e.Attribute("ContentType")?.Value == "image/png"), "PNG content type absent");
    Require(types.Root.Elements().Any(e => e.Attribute("PartName")?.Value == "/" + RelPart) && Xml(target, "[Content_Types].xml").Contains("<!--keep types-->") && originalSlide.SequenceEqual(target.GetPackagePartBytes(SlidePart)), "Relationship type/unrelated payload lost");
});
Check("Existing destination asset and relationship collisions cannot overwrite shared media", () =>
{
    var donor = Open(true); var target = Open(true); var original = target.GetPackagePartBytes(Media); var sourceNode = target.GetPackagePartBytes(SlidePart);
    var a = target.ImportImageResources(Bundle(donor), target.Slides[0]).Single(); var b = target.ImportImageResources(Bundle(donor), target.Slides[0]).Single();
    Require(a.AssetId != b.AssetId && a.PartName != b.PartName && a.RelationshipId != b.RelationshipId && original.SequenceEqual(target.GetPackagePartBytes(Media)) && sourceNode.SequenceEqual(target.GetPackagePartBytes(SlidePart)), "Repeated import collided with existing content");
    Require(XDocument.Parse(Xml(target, RelPart)).Root!.Elements().Count() == 3, "Import replaced existing relationships"); target.Undo(); target.Undo(); Exact(target);
});
Check("Closed registry capture rejects unknown metadata and foreign/stale ownership", () =>
{
    foreach (var declaration in new[] { "<media g='" + Asset + "' type='Png' fontG='unknown'/>", "<media g='" + Asset + "' type='Png'><unknown/></media>" })
    {
        var donor = Open(true, declaration); Reject(() => Bundle(donor)); Require(!donor.CanUndo, "Rejected capture changed source");
    }
    var source = Open(true); var data = Clipboard(source); var foreign = StoryProject.Open(source.FilePath); Reject(() => foreign.CaptureClipboardImageResources(data));
    source.ApplyPackageChanges(new Dictionary<string, byte[]> { [Media] = [1, 2, 3] }, new Dictionary<string, byte[]>(), []); Reject(() => source.CaptureClipboardImageResources(data));
});
Check("Malformed/hash-tampered and unknown/duplicate snapshot metadata reject before import", () =>
{
    var bundle = Bundle(Open(true)); var json = bundle.ToJson();
    foreach (var change in new Action<JsonObject>[] {
        o => o["unknown"] = "dependency", o => ((JsonObject)o["images"]![0]!)["theme"] = "unmapped",
        o => o["images"]![0]!["Sha256"] = new string('0', 64), o => o["images"]![0]!["SourcePart"] = "../outside.png",
        o => o["images"]![0]!["Data"] = "not-base64", o => ((JsonArray)o["images"]!).Add(o["images"]![0]!.DeepClone()) })
    {
        var node = JsonNode.Parse(json)!.AsObject(); change(node); Reject(() => StoryImageResourceBundle.FromJson(node.ToJsonString()));
    }
    Reject(() => StoryImageResourceBundle.FromJson(json.Replace("\"version\":1", "\"version\":1,\"version\":1")));
    Reject(() => StoryImageResourceBundle.FromJson(new string(' ', 2 * 1024 * 1024 + 1)));
});
Check("PNG header/dimension bounds and aggregate decoded-byte budgets are enforced", () =>
{
    var json = Bundle(Open(true)).ToJson();
    foreach (var dimensions in new[] { (0u, 1u), (16385u, 1u), (10000u, 10000u) })
    {
        var bytes = Image(); System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(16, 4), dimensions.Item1); System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(20, 4), dimensions.Item2);
        var node = JsonNode.Parse(json)!; node["images"]![0]!["Data"] = Convert.ToBase64String(bytes); node["images"]![0]!["Sha256"] = Hash(bytes); Reject(() => StoryImageResourceBundle.FromJson(node.ToJsonString()));
    }
    var pixels = Image(); System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(pixels.AsSpan(16, 4), 6000); System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(pixels.AsSpan(20, 4), 6000);
    var pixelEnvelope = JsonNode.Parse(json)!; var pixel = pixelEnvelope["images"]![0]!; pixel["Data"] = Convert.ToBase64String(pixels); pixel["Sha256"] = Hash(pixels);
    var another = pixel.DeepClone(); another["AssetId"] = Guid.NewGuid().ToString(); ((JsonArray)pixelEnvelope["images"]!).Add(another); Reject(() => StoryImageResourceBundle.FromJson(pixelEnvelope.ToJsonString()));
    var padded = new byte[600000]; Image().CopyTo(padded, 0); var envelope = JsonNode.Parse(json)!; var item = envelope["images"]![0]!;
    item["Data"] = Convert.ToBase64String(padded); item["Sha256"] = Hash(padded); var second = item.DeepClone(); second["AssetId"] = Guid.NewGuid().ToString(); ((JsonArray)envelope["images"]!).Add(second);
    Reject(() => StoryImageResourceBundle.FromJson(envelope.ToJsonString()));
});
Check("Missing/ambiguous destination registries and catalogs reject without changing Redo", () =>
{
    var donor = Open(true); var target = Open(); var bundle = Bundle(donor);
    target.ImportImageResources(bundle, target.Slides[0]); target.Undo(); var before = target.GetPackagePartBytes(RootPart); var count = target.EntryCount;
    var foreign = StoryProject.Open(target.FilePath); Reject(() => target.ImportImageResources(bundle, foreign.Slides[0])); Require(target.CanRedo && target.EntryCount == count && before.SequenceEqual(target.GetPackagePartBytes(RootPart)), "Foreign target lost Redo");
    var missing = Open(catalog: false); Reject(() => missing.ImportImageResources(bundle, missing.Slides[0])); Require(!missing.CanUndo, "Missing type catalog partly imported resources");
    var wrongNamespace = Open(extras: new() { ["[Content_Types].xml"] = Bytes("<Types><Default Extension='xml' ContentType='application/xml'/></Types>") }); Reject(() => wrongNamespace.ImportImageResources(bundle, wrongNamespace.Slides[0])); Require(!wrongNamespace.CanUndo, "Unknown catalog namespace partly imported resources");
    foreach (var text in new[] { Xml(target, RootPart).Replace("<mediaLst></mediaLst>", ""), Xml(target, RootPart).Replace("<mediaLst></mediaLst>", "<mediaLst/><mediaLst/>") })
    {
        var p = Open(extras: new() { [RootPart] = Bytes(text) }); Reject(() => p.ImportImageResources(bundle, p.Slides[0])); Require(!p.CanUndo, "Unmapped registry partly changed package");
    }
});
Check("Late package validation and outer transaction failure restore catalog, history and imported identities", () =>
{
    var donor = Open(true); var bundle = Bundle(donor); var target = Open(); target.ImportImageResources(bundle, target.Slides[0]); target.Undo(); var count = target.EntryCount;
    Reject(() => target.RunTransaction(() => { target.ImportImageResources(bundle, target.Slides[0]); throw new InvalidOperationException("Injected outer failure"); }));
    Require(target.CanRedo && !target.CanUndo && target.EntryCount == count, "Outer failure lost Redo/catalog");
    var badTypes = "<Types xmlns='" + TypeNs + "'><Default Extension='xml' ContentType='application/xml'/><Default Extension='xml' ContentType='duplicate'/></Types>";
    var invalid = Open(extras: new() { ["[Content_Types].xml"] = Bytes(badTypes) }); var before = invalid.GetPackagePartBytes(RootPart);
    Reject(() => invalid.ImportImageResources(bundle, invalid.Slides[0])); Require(!invalid.CanUndo && invalid.EntryCount == count && before.SequenceEqual(invalid.GetPackagePartBytes(RootPart)), "Late validation leaked imports");
});
Check("Imported resource mappings resolve an independently authored fixture picture and share outer history", () =>
{
    var donor = Open(true); var target = Open(); var bundle = Bundle(donor); StoryImportedImageResource? mapping = null;
    target.RunTransaction(() =>
    {
        mapping = target.ImportImageResources(bundle, target.Slides[0]).Single();
        var xml = XDocument.Parse(Xml(target, SlidePart)); xml.Descendants("shapeLst").Single().Add(new XElement("pic", new XAttribute("g", Guid.NewGuid()), new XAttribute("name", "Fixture binding"), new XAttribute("state", "7"), new XAttribute("zOrder", "0"), new XAttribute("assetG", mapping.AssetId), new XElement("loc", new XAttribute("l", "0"), new XAttribute("t", "0"), new XAttribute("r", "100"), new XAttribute("b", "100"))));
        target.ApplyPackageChanges(new Dictionary<string, byte[]> { [SlidePart] = Bytes(xml.ToString(SaveOptions.DisableFormatting)) }, new Dictionary<string, byte[]>(), []);
    });
    var picture = target.Slides[0].Objects.Single(); Require(picture.ImagePartName == "asset:" + mapping!.AssetId && target.GetMediaBytes(picture.ImagePartName)!.SequenceEqual(Image()), "Imported registry could not resolve returned asset mapping");
    var reopened = StoryProject.Open(Save(target)); Require(reopened.GetMediaBytes(reopened.Slides[0].Objects.Single().ImagePartName!)!.SequenceEqual(Image()), "Mapped fixture binding failed save/reopen");
    target.Undo(); Require(!target.CanUndo && target.Slides[0].Objects.Count == 0, "Outer import/object fixture transaction was not atomic"); Exact(target);
});
Check("Owned PNG media creates one independent picture without duplicating package resources", () =>
{
    var donor = Open(true); var target = Open(); var imported = target.ImportImageResources(Bundle(donor), target.Slides[0]).Single();
    var entryCount = target.EntryCount; var media = target.Media.Single(); var imageHash = Hash(target.GetMediaBytes(media.PartName)!);
    var preservedParts = new[] { RootPart, RelPart, "[Content_Types].xml", "unknown.bin" }
        .ToDictionary(part => part, part => Hash(target.GetPackagePartBytes(part)));
    Require(target.CanCreatePictureFromMedia(target.Slides[0], media), "Fresh target-owned PNG was not eligible for picture creation");
    var picture = target.CreatePictureFromMedia(target.Slides[0], media, new StoryPictureCreationOptions { Name = "Placed image", X = 25, Y = 35, Width = 200, Height = 100 });
    Require(picture.Name == "Placed image" && picture.X == 25 && picture.Y == 35 && picture.Width == 200 && picture.Height == 100
        && picture.ImagePartName == "asset:" + imported.AssetId && target.EntryCount == entryCount && target.Media.Count == 1
        && Hash(target.GetMediaBytes(media.PartName)!) == imageHash, "Picture placement changed owned PNG bytes/catalog or geometry");
    Require(preservedParts.All(part => part.Value == Hash(target.GetPackagePartBytes(part.Key))), "Picture placement modified a non-slide part");
    var reopened = StoryProject.Open(Save(target));
    var reopenedPicture = reopened.Slides[0].Objects.Single();
    Require(reopenedPicture.Id == picture.Id && reopened.GetMediaBytes(reopenedPicture.ImagePartName!)!.SequenceEqual(Image()), "Placed picture failed save/reopen");
    target.Undo(); Require(target.Slides[0].Objects.Count == 0 && target.Media.Count == 1 && target.CanUndo, "Picture Undo crossed the existing import action");
    target.Redo(); Require(target.Slides[0].Objects.Single().Id == picture.Id && target.EntryCount == entryCount, "Picture Redo changed identity or duplicated resources");
});
Check("Imported picture replacement restores the prior binding and removes the new resource on Undo", () =>
{
    var target = Open();
    var bundle = StoryImageResourceBundle.FromPng(Image());
    var picture = target.ImportAndPlacePicture(bundle, target.Slides[0]);
    var before = target.GetPackagePartBytes(SlidePart);
    var originalPart = target.Media.Single().PartName;
    Require(target.CanImportPictureReplacement(picture), "A simple picture should accept a file replacement");
    target.ImportPictureReplacement(picture, bundle);
    var replaced = target.Slides[0].Objects.Single();
    Require(target.Media.Count == 2 && replaced.Id == picture.Id && replaced.ImagePartName != picture.ImagePartName,
        "Replacement failed to establish a new asset while retaining the picture");
    var newReference = replaced.ImagePartName;
    var replacementPart = target.Media.Single(item => target.FindMediaUses(item.PartName).Any(use => use.ObjectId == picture.Id)).PartName;
    Require(replacementPart != originalPart && target.FindMediaUses(originalPart).Count == 0,
        "An identical-byte replacement resolved to the original asset's part");
    var reopened = StoryProject.Open(Save(target));
    Require(reopened.Media.Count == 2 && reopened.Slides[0].Objects.Single().Id == picture.Id
        && reopened.Slides[0].Objects.Single().ImagePartName == newReference
        && reopened.GetMediaBytes(newReference!)!.SequenceEqual(Image()), "Save Copy did not retain the replacement and its resource");
    target.Undo();
    Require(target.Media.Count == 1 && before.SequenceEqual(target.GetPackagePartBytes(SlidePart)), "Undo did not restore the pre-import package state");
    target.Redo();
    Require(target.Media.Count == 2 && target.Slides[0].Objects.Single().ImagePartName == newReference, "Redo changed replacement identity");
});
Check("Opened layer image restore stays scoped to its layer through Undo and Redo", () =>
{
    var donor = Open(true);
    var xml = XDocument.Parse(Xml(donor, SlidePart));
    var shapes = xml.Root!.Element("shapeLst")!;
    var layerPicture = new XElement(shapes.Element("pic")!);
    layerPicture.SetAttributeValue("g", "33333333-3333-4333-8333-333333333333");
    layerPicture.SetAttributeValue("verG", "44444444-4444-4444-8444-444444444444");
    xml.Root.Add(new XElement("sldLayerLst", new XElement("sldLayer", new XAttribute("g", "details"),
        new XAttribute("name", "Details"), new XElement("shapeLst", layerPicture))));
    var target = Open(true, extras: new() { [SlidePart] = Bytes(xml.ToString(SaveOptions.DisableFormatting)) });
    StoryObject LayerPicture() => target.Slides[0].Layers.Single().Objects.Single();
    var original = LayerPicture().ImagePartName;
    target.ImportPictureReplacement(LayerPicture(), StoryImageResourceBundle.FromPng(Image()));
    var replacement = LayerPicture().ImagePartName;
    Require(replacement != original && target.CanRestoreOpenedPictureImage(LayerPicture()), "Layer restore was unavailable");
    target.RestoreOpenedPictureImage(LayerPicture());
    Require(LayerPicture().ImagePartName == original && target.Slides[0].Objects.Single().ImagePartName == original
        && target.Media.Count == 2, "Layer restore changed an unrelated object or resource");
    target.Undo(); Require(LayerPicture().ImagePartName == replacement, "Layer restore Undo lost the replacement");
    target.Redo(); Require(LayerPicture().ImagePartName == original, "Layer restore Redo lost the original binding");
    var saved = StoryProject.Open(Save(target));
    var savedPicture = saved.Slides[0].Layers.Single().Objects.Single();
    Require(savedPicture.Id == LayerPicture().Id && savedPicture.ImagePartName == original
        && saved.GetMediaBytes(savedPicture.ImagePartName!)!.SequenceEqual(Image())
        && !saved.CanRestoreOpenedPictureImage(savedPicture), "Reopen did not establish the saved layer binding as its baseline");
});
Check("Restore rejects an ambiguous opened shape list without changing the package", () =>
{
    var donor = Open(true);
    var xml = Xml(donor, SlidePart).Replace("</sld>", "<shapeLst/></sld>", StringComparison.Ordinal);
    var target = Open(true, extras: new() { [SlidePart] = Bytes(xml) });
    target.ImportPictureReplacement(target.Slides[0].Objects.Single(), StoryImageResourceBundle.FromPng(Image()));
    var before = Xml(target, SlidePart);
    var item = target.Slides[0].Objects.Single();
    Require(!target.CanRestoreOpenedPictureImage(item), "Duplicate original shape lists offered restore");
    Reject(() => target.RestoreOpenedPictureImage(item));
    Require(Xml(target, SlidePart) == before && target.Media.Count == 2, "Rejected restore changed the binding or media");
});
Check("Newly created pictures cannot restore an opened binding", () =>
{
    var target = Open();
    var picture = target.ImportAndPlacePicture(StoryImageResourceBundle.FromPng(Image()), target.Slides[0]);
    var before = Xml(target, SlidePart);
    Require(!target.CanRestoreOpenedPictureImage(picture), "A new picture offered an opened binding");
    Reject(() => target.RestoreOpenedPictureImage(picture));
    Require(Xml(target, SlidePart) == before && target.Media.Count == 1, "Rejected restore changed the package");
});
Check("Restore opened image preserves the frame and keeps a separate Undo step", () =>
{
    var target = Open(true);
    var original = FileHash(target.FilePath);
    var picture = target.Slides[0].Objects.Single();
    Require(!target.CanRestoreOpenedPictureImage(picture), "An unchanged picture offered restore");
    target.ImportPictureReplacement(picture, StoryImageResourceBundle.FromPng(Image()));
    picture = target.Slides[0].Objects.Single();
    target.UpdateBounds(picture, 30, 40, 21, 31);
    var before = Xml(target, SlidePart);
    picture = target.Slides[0].Objects.Single();
    Require(target.CanRestoreOpenedPictureImage(picture), "The original image was not available");
    target.RestoreOpenedPictureImage(picture);
    var restored = target.Slides[0].Objects.Single();
    Require(restored.ImagePartName == "asset:" + Asset && restored.X == 30 && restored.Y == 40
        && restored.Width == 21 && restored.Height == 31 && target.Media.Count == 2
        && FileHash(target.FilePath) == original, "Restore changed the frame, media inventory or source");
    target.Undo();
    Require(Xml(target, SlidePart) == before && target.Media.Count == 2, "Restore Undo modified another edit");
});
Check("Picture replacement edits only the asset binding and Undo restores exact bytes", () =>
{
    var target = Open();
    var bundle = StoryImageResourceBundle.FromPng(Image());
    var picture = target.ImportAndPlacePicture(bundle, target.Slides[0]);
    var previous = target.Media.Single().PartName;
    var alternative = target.ImportImageResources(bundle, target.Slides[0]).Single();
    var media = target.Media.Single(item => item.PartName == alternative.PartName);
    var current = target.Slides[0].Objects.Single();
    var before = Xml(target, SlidePart);
    var oldAsset = (string)XDocument.Parse(before).Descendants("pic").Single().Attribute("assetG")!;
    Require(target.CanReplacePictureMedia(current, media), "The replacement PNG should be eligible");
    target.ReplacePictureMedia(current, media);
    Require(Xml(target, SlidePart) == before.Replace(oldAsset, alternative.AssetId, StringComparison.Ordinal)
        && target.Media.Count == 2 && target.GetMediaBytes(previous)!.SequenceEqual(Image())
        && target.Slides[0].Objects.Single().Id == picture.Id, "Replacement changed more than the picture binding");
    target.Undo();
    Require(Xml(target, SlidePart) == before && target.CanRedo, "Undo did not restore the exact original picture");
    target.ReplacePictureMedia(target.Slides[0].Objects.Single(), target.Media.Single(item => item.PartName == previous));
    Require(target.CanRedo && Xml(target, SlidePart) == before, "Replacing with the current image changed history");
});
// Round 13: dedicated cases for checklist items that had no named test.
string Md5Hex(byte[] b) => Convert.ToHexString(MD5.HashData(b));
string Declare(string asset, string hex) => "<media g='" + asset + "' type='Png'><md5Checksum><stream>" + hex + "</stream></md5Checksum></media>";
byte[] Png(int width, int height)
{
    // Minimal 8-bit grayscale PNG built here, independent of the code under test.
    static uint Crc(byte[] data) { uint c = 0xFFFFFFFF; foreach (var b in data) { c ^= b; for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; } return ~c; }
    static byte[] Be(uint v) => [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];
    using var output = new MemoryStream(); output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
    void Chunk(string type, byte[] data) { var body = Encoding.ASCII.GetBytes(type).Concat(data).ToArray(); output.Write(Be((uint)data.Length)); output.Write(body); output.Write(Be(Crc(body))); }
    Chunk("IHDR", [.. Be((uint)width), .. Be((uint)height), 8, 0, 0, 0, 0]);
    using var raw = new MemoryStream(); using (var z = new ZLibStream(raw, CompressionLevel.Optimal, true)) for (var y = 0; y < height; y++) { z.WriteByte(0); z.Write(new byte[width]); }
    Chunk("IDAT", raw.ToArray()); Chunk("IEND", []); return output.ToArray();
}
Check("Restore requires a nonempty version GUID that still matches the opened picture", () =>
{
    var donor = Open(true);
    var zeroVersion = Xml(donor, SlidePart).Replace("verG='22222222-2222-4222-8222-222222222222'", "verG='00000000-0000-0000-0000-000000000000'", StringComparison.Ordinal);
    var target = Open(true, extras: new() { [SlidePart] = Bytes(zeroVersion) });
    target.ImportPictureReplacement(target.Slides[0].Objects.Single(), StoryImageResourceBundle.FromPng(Image()));
    var before = Xml(target, SlidePart);
    Require(!target.CanRestoreOpenedPictureImage(target.Slides[0].Objects.Single()), "An empty version GUID offered restore");
    Reject(() => target.RestoreOpenedPictureImage(target.Slides[0].Objects.Single()));
    Require(Xml(target, SlidePart) == before, "Rejected restore changed the picture");
    var upper = Open(true, extras: new() { [SlidePart] = Bytes(Xml(donor, SlidePart).Replace("22222222-2222-4222-8222-222222222222", "22222222-2222-4222-8222-222222222222".ToUpperInvariant(), StringComparison.Ordinal)) });
    upper.ImportPictureReplacement(upper.Slides[0].Objects.Single(), StoryImageResourceBundle.FromPng(Image()));
    Require(upper.CanRestoreOpenedPictureImage(upper.Slides[0].Objects.Single()), "An upper-case but matching version GUID blocked restore");
});
Check("A lower-case PNG checksum still verifies and resolves the picture's image", () =>
{
    var target = Open(true, Declare(Asset, Md5Hex(Image()).ToLowerInvariant()));
    var picture = target.Slides[0].Objects.Single();
    Require(target.CanTransformPicturePixels(picture) && target.CanImportPictureReplacement(picture)
        && target.GetMediaBytes(target.Media.Single().PartName)!.SequenceEqual(Image()), "Lower-case checksum hex did not resolve the image");
    var wrong = Open(true, Declare(Asset, new string('0', 32)));
    Require(!wrong.CanTransformPicturePixels(wrong.Slides[0].Objects.Single()), "A mismatched checksum still allowed pixel transforms");
});
Check("Choosing the same asset GUID in different letter case is a no-op that keeps Redo", () =>
{
    var donor = Open(true);
    var upperAsset = Xml(donor, SlidePart).Replace("assetG='" + Asset + "'", "assetG='" + Asset.ToUpperInvariant() + "'", StringComparison.Ordinal);
    var target = Open(true, extras: new() { [SlidePart] = Bytes(upperAsset) });
    var picture = target.Slides[0].Objects.Single();
    target.UpdateBounds(picture, 11, 21, 200, 100); target.Undo();
    var before = Xml(target, SlidePart);
    var media = target.Media.Single();
    Require(!target.CanReplacePictureMedia(target.Slides[0].Objects.Single(), media), "The current image in another letter case was offered as a replacement");
    target.ReplacePictureMedia(target.Slides[0].Objects.Single(), media);
    Require(Xml(target, SlidePart) == before && target.CanRedo, "A same-asset replacement changed the slide or discarded Redo");
});
Check("Default picture size fits the canvas and keeps at least one pixel for extreme aspect ratios", () =>
{
    var target = Open();
    var wide = target.ImportAndPlacePicture(StoryImageResourceBundle.FromPng(Png(3000, 1)), target.Slides[0]);
    Require(Math.Abs(wide.Width - 640) < 0.001 && wide.Height == 1, $"3000×1 placed as {wide.Width}×{wide.Height}, expected 640×1");
    var tall = target.ImportAndPlacePicture(StoryImageResourceBundle.FromPng(Png(1, 2000)), target.Slides[0]);
    Require(tall.Width == 1 && Math.Abs(tall.Height - 460) < 0.001, $"1×2000 placed as {tall.Width}×{tall.Height}, expected 1×460");
    var small = target.ImportAndPlacePicture(StoryImageResourceBundle.FromPng(Png(40, 30)), target.Slides[0]);
    Require(small.Width == 40 && small.Height == 30, "A picture smaller than the canvas was resized");
});
Check("New pictures take the lowest free positive numeric ID on the target list", () =>
{
    // Existing numeric IDs 1 and 3 plus a negative one; the first two placements must take 2 and then 4.
    var slide = "<sld g='slide' name='Slide'><shapeLst>"
        + "<pic id='1' g='55555555-5555-4555-8555-555555555551' verG='66666666-6666-4666-8666-666666666661' name='One' state='7' zOrder='0' assetG='" + Asset + "'><loc l='0' t='0' r='5' b='5'/></pic>"
        + "<pic id='3' g='55555555-5555-4555-8555-555555555553' verG='66666666-6666-4666-8666-666666666663' name='Three' state='7' zOrder='1' assetG='" + Asset + "'><loc l='0' t='0' r='5' b='5'/></pic>"
        + "<pic id='-4' g='55555555-5555-4555-8555-555555555554' verG='66666666-6666-4666-8666-666666666664' name='Negative' state='7' zOrder='2' assetG='" + Asset + "'><loc l='0' t='0' r='5' b='5'/></pic>"
        + "</shapeLst></sld>";
    var target = Open(extras: new() { [SlidePart] = Bytes(slide) });
    var bundle = StoryImageResourceBundle.FromPng(Image());
    var first = target.ImportAndPlacePicture(bundle, target.Slides[0]);
    var second = target.ImportAndPlacePicture(bundle, target.Slides[0]);
    string Id(StoryObject o) => (string)XDocument.Parse(Xml(target, SlidePart)).Descendants("pic").Single(p => (string?)p.Attribute("g") == o.Id).Attribute("id")!;
    Require(Id(first) == "2" && Id(second) == "4", $"New picture IDs were {Id(first)} and {Id(second)}, expected 2 and 4");
});
Check("Duplicate slide relationship IDs leave the mapped image unresolved for editing", () =>
{
    var rels = "<Relationships xmlns='" + RelNs + "'><Relationship Id='source-media' Type='media' Target='/" + Media + "'/><Relationship Id='source-media' Type='media' Target='/" + Media + "'/></Relationships>";
    var target = Open(true, extras: new() { [RelPart] = Bytes(rels) });
    var picture = target.Slides[0].Objects.Single();
    var before = Xml(target, SlidePart);
    Require(!target.CanTransformPicturePixels(picture) && !target.CanImportPictureReplacement(picture), "An ambiguous relationship ID still offered image edits");
    Reject(() => target.ImportPictureReplacement(picture, StoryImageResourceBundle.FromPng(Image())));
    Require(Xml(target, SlidePart) == before && !target.CanUndo, "A rejected replacement changed the package or history");
});
Check("Import and place commits one history action and rolls back failed placement", () =>
{
    var target = Open();
    var original = FileHash(target.FilePath);
    var bundle = StoryImageResourceBundle.FromPng(Image());
    var picture = target.ImportAndPlacePicture(bundle, target.Slides[0]);
    Require(target.Media.Count == 1 && target.GetMediaBytes(picture.ImagePartName!)!.SequenceEqual(Image()), "Placed picture did not resolve its imported bytes");
    target.Undo();
    Require(!target.CanUndo && target.CanRedo && target.Media.Count == 0 && target.Slides[0].Objects.Count == 0, "Import and place was not one action");
    Reject(() => target.ImportAndPlacePicture(bundle, target.Slides[0], new StoryPictureCreationOptions { X = double.NaN }));
    Require(!target.CanUndo && target.CanRedo && target.Media.Count == 0 && target.Slides[0].Objects.Count == 0, "Failed placement leaked imported media or changed history");
    Exact(target);
    target.Redo();
    Require(target.Slides[0].Objects.Single().Id == picture.Id && FileHash(target.FilePath) == original, "Redo changed picture identity or original source");
});
Check("Picture placement rejects foreign media and invalid options without discarding Redo", () =>
{
    var target = Open(true);
    var foreign = StoryProject.Open(target.FilePath);
    var media = target.Media.Single();
    var picture = target.CreatePictureFromMedia(target.Slides[0], media);
    target.Undo();
    var slide = target.Slides[0];
    var before = target.GetPackagePartBytes(SlidePart);
    Require(!target.CanCreatePictureFromMedia(slide, foreign.Media.Single()), "Foreign media was offered for placement");
    Reject(() => target.CreatePictureFromMedia(slide, foreign.Media.Single()));
    Reject(() => target.CreatePictureFromMedia(slide, target.Media.Single(), new StoryPictureCreationOptions { Width = double.NaN }));
    Require(target.CanRedo && !target.CanUndo && before.SequenceEqual(target.GetPackagePartBytes(SlidePart)), "Rejected placement changed package/history");
    target.Redo();
    Require(target.Slides[0].Objects.Any(item => item.Id == picture.Id), "Redo lost the placed picture");
});
Check("Picture placement rejects an unrelated slide relationship type", () =>
{
    var target = Open(true, extras: new()
    {
        [RelPart] = Bytes("<Relationships xmlns='" + RelNs + "'><Relationship Id='unrelated' Type='unknown' Target='/" + Media + "'/></Relationships>")
    });
    var media = target.Media.Single();
    Require(!target.CanCreatePictureFromMedia(target.Slides[0], media), "An unrelated relationship enabled picture placement");
    Reject(() => target.CreatePictureFromMedia(target.Slides[0], media));
    Require(!target.CanUndo, "Rejected relationship created a history entry");
    Exact(target);
});
Check("Picture placement rejects duplicate names for slide relationships", () =>
{
    var target = Open(true, extras: new()
    {
        [RelPart] = Bytes("<Relationships xmlns='" + RelNs + "'><Relationship Id='duplicate' Type='media' Target='/" + Media
            + "'/><Relationship Id='duplicate' Type='media' Target='/" + Media + "'/></Relationships>")
    });
    var media = target.Media.Single();
    Require(!target.CanCreatePictureFromMedia(target.Slides[0], media), "Ambiguous relationship identity enabled placement");
    Reject(() => target.CreatePictureFromMedia(target.Slides[0], media));
    Require(!target.CanUndo, "Rejected relationship created an edit");
});
Check("Picture placement remains isolated to the selected layer", () =>
{
    var target = Open(extras: new()
    {
        [SlidePart] = Bytes("<sld g='slide' name='Slide'><shapeLst/><sldLayerLst><sldLayer g='details' name='Details'><shapeLst/></sldLayer></sldLayerLst></sld>")
    });
    target.ImportImageResources(StoryImageResourceBundle.FromPng(Image()), target.Slides[0]);
    var picture = target.CreatePictureFromMedia(target.Slides[0], target.Media.Single(),
        new StoryPictureCreationOptions { IsDecorative = true }, "details");
    Require(target.Slides[0].Objects.Count == 0 && target.Slides[0].Layers.Single().Objects.Single().Id == picture.Id,
        "Picture placement targeted the base slide or lost the layer");
    var source = XDocument.Parse(Xml(target, SlidePart)).Descendants("pic").Single();
    Require((string?)source.Attribute("acc") == "false", "Decorative picture inclusion was not stored");
    target.Undo();
    Require(target.Slides[0].Layers.Single().Objects.Count == 0 && target.Media.Count == 1, "Layer picture Undo crossed the import boundary");
});
Check("Selected-object clipboard transports optional bounded resources and still reads legacy envelopes", () =>
{
    var donor = Open(true); var data = Clipboard(donor); Require(data.ImageResources?.ImageCount == 1, "Copy did not capture the mapped PNG resource payload");
    var recipient = Open(); var read = recipient.ReadObjectClipboard(data.ToJson()); Require(read.ImageResources?.TotalBytes == Image().Length, "Selected-object envelope lost resources");
    var legacy = JsonNode.Parse(data.ToJson())!.AsObject(); legacy.Remove("portableResources"); Require(recipient.ReadObjectClipboard(legacy.ToJsonString()).ImageResources == null, "Legacy source-session envelope is no longer readable");
    var forged = JsonNode.Parse(data.ToJson())!; forged["images"]![0]!["MediaHash"] = new string('0', 64); Reject(() => recipient.ReadObjectClipboard(forged.ToJsonString()));
    File.Delete(donor.FilePath); var imported = recipient.ImportImageResources(read.ImageResources!, recipient.Slides[0]).Single(); Require(recipient.GetMediaBytes(imported.PartName)!.SequenceEqual(Image()), "Selected clipboard resources still opened their source file");
});
Check("Optional snapshots preserve same-session Copy for unknown and oversized resources", () =>
{
    var unknown = Open(true, "<media g='" + Asset + "' type='Png' sourceOwner='unmapped'/>"); var data = Clipboard(unknown); Require(data.ImageResources == null && unknown.CanPasteObjects(data, unknown.Slides[0]), "Unknown resource snapshot broke existing source-session Copy");
    var large = new byte[1024 * 1024 + 1]; Image().CopyTo(large, 0);
    var declaration = "<media g='" + Asset + "' type='Png'><md5Checksum><stream>" + Convert.ToHexString(MD5.HashData(large)) + "</stream></md5Checksum></media>";
    var donor = Open(true, declaration, new() { [Media] = large }); var snapshot = Clipboard(donor); Require(snapshot.ImageResources == null && donor.CanPasteObjects(snapshot, donor.Slides[0]), "Resource budget broke existing Copy instead of retaining a session snapshot");
});
Check("Foreign closed PNG picture paste imports and remaps the object and resource atomically", () =>
{
    var donor = Open(true); var sourceHash = FileHash(donor.FilePath); var target = Open(); var data = target.ReadObjectClipboard(Clipboard(donor).ToJson());
    Require(target.CanPasteObjects(data, target.Slides[0]), "Closed foreign PNG picture was not eligible");
    var added = target.PasteObjects(data, target.Slides[0], dx: 30, dy: 40).Single();
    Require(added.Id != donor.Slides[0].Objects.Single().Id && added.X == 40 && added.Y == 60 && added.Name.EndsWith(" copy"), "Picture identities, offset or name were not remapped");
    Require(added.ImagePartName != Media && target.GetMediaBytes(added.ImagePartName!)!.SequenceEqual(Image()) && target.Media.Count == 1, "Picture asset was not target-owned");
    Require(FileHash(donor.FilePath) == sourceHash && !donor.CanUndo, "Foreign paste changed source history/bytes");
    var reopened = StoryProject.Open(Save(target)); Require(reopened.Slides[0].Objects.Single().ImagePartName != null && reopened.GetMediaBytes(reopened.Slides[0].Objects.Single().ImagePartName!)!.SequenceEqual(Image()), "Foreign picture failed save/reopen");
    target.Undo(); Require(!target.CanUndo && target.Media.Count == 0 && target.Slides[0].Objects.Count == 0, "Picture/resource import was not one Undo"); Exact(target);
    target.Redo(); Require(target.Slides[0].Objects.Single().Id == added.Id, "Redo changed target object identity");
});
Check("Foreign picture paste supports target layers and collision-safe repeated imports", () =>
{
    var donor = Open(true); var target = Open(); var layer = Guid.NewGuid().ToString(); var xml = XDocument.Parse(Xml(target, SlidePart));
    xml.Root!.Add(new XElement("sldLayerLst", new XElement("sldLayer", new XAttribute("g", layer), new XAttribute("name", "Details"), new XElement("shapeLst"))));
    target.ApplyPackageChanges(new Dictionary<string, byte[]> { [SlidePart] = Bytes(xml.ToString(SaveOptions.DisableFormatting)) }, new Dictionary<string, byte[]>(), []);
    var data = target.ReadObjectClipboard(Clipboard(donor).ToJson()); var first = target.PasteObjects(data, target.Slides[0], layer).Single(); var second = target.PasteObjects(data, target.Slides[0], layer).Single();
    Require(first.LayerId == layer && second.LayerId == layer && first.Id != second.Id && first.ImagePartName != second.ImagePartName && target.Media.Count == 2, "Layer or repeated picture ownership collided");
    target.Undo(); target.Undo(); target.Undo(); Exact(target);
});
Check("Mixed closed text, shape and PNG selections paste in source order with one atomic history action", () =>
{
    var donor = Open(true); var picture = donor.Slides[0].Objects.Single();
    var shape = donor.CreateObject(donor.Slides[0], new StoryObjectCreationOptions { Type = StoryNewObjectType.Rectangle, Name = "Picture", Text = "Portable label", X = 240, Y = 20, Width = 160, Height = 100 });
    var target = Open(); var data = target.ReadObjectClipboard(donor.CopyObjects([shape, picture]).ToJson());
    Require(target.CanPasteObjects(data, target.Slides[0]), "Closed mixed picture/shape selection was not eligible");
    var added = target.PasteObjects(data, target.Slides[0], dx: 30, dy: 40);
    Require(added.Count == 2 && (added[0].Kind is "pic" or "picture" or "image") && added[1].Kind == "rect", "Mixed source stacking order changed");
    Require(added[1].Text == "Portable label" && added[0].X == 40 && added[1].X == 270, "Mixed content or offsets changed");
    Require(added.Select(item => item.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 2, "Mixed target names collided");
    var nodes = XDocument.Parse(Xml(target, SlidePart)).Descendants().Where(node => added.Any(item => item.Id == (string?)node.Attribute("g"))).ToArray();
    Require(nodes.Select(node => (string?)node.Attribute("id")).All(value => int.TryParse(value, out _))
        && nodes.Select(node => (string?)node.Attribute("id")).Distinct().Count() == 2, "Mixed numeric identities collided");
    Require(target.Media.Count == 1 && target.GetMediaBytes(added[0].ImagePartName!)!.SequenceEqual(Image()), "Mixed picture lost target-owned media");
    var reopened = StoryProject.Open(Save(target)); Require(reopened.Slides[0].Objects.Count == 2 && reopened.Media.Count == 1, "Mixed paste failed save/reopen");
    target.Undo(); Require(!target.CanUndo && target.Slides[0].Objects.Count == 0 && target.Media.Count == 0, "Mixed paste was not one Undo"); Exact(target);
    target.Redo(); Require(target.Slides[0].Objects.Select(item => item.Id).SequenceEqual(added.Select(item => item.Id)), "Mixed Redo changed target identities/order");
});
Check("Repeated mixed paste resolves target names, numeric identities and media parts without collisions", () =>
{
    var donor = Open(true); var picture = donor.Slides[0].Objects.Single();
    var text = donor.CreateObject(donor.Slides[0], new StoryObjectCreationOptions { Type = StoryNewObjectType.TextBox, Name = "Picture", Text = "Caption", X = 240, Y = 20, Width = 180, Height = 80 });
    var target = Open(); var data = target.ReadObjectClipboard(donor.CopyObjects([picture, text]).ToJson());
    var first = target.PasteObjects(data, target.Slides[0]); var second = target.PasteObjects(data, target.Slides[0]);
    var all = target.Slides[0].Objects; Require(all.Count == 4 && all.Select(item => item.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 4, "Repeated mixed names collided");
    var numeric = XDocument.Parse(Xml(target, SlidePart)).Descendants().Where(node => node.Parent?.Name.LocalName == "shapeLst").Select(node => (string?)node.Attribute("id")).ToArray();
    Require(numeric.All(value => int.TryParse(value, out _)) && numeric.Distinct().Count() == 4, "Repeated mixed numeric IDs collided");
    Require(target.Media.Count == 2 && first[0].ImagePartName != second[0].ImagePartName, "Repeated mixed media ownership collided");
    target.Undo(); Require(target.Slides[0].Objects.Count == 2 && target.Media.Count == 1, "Second mixed Undo crossed transaction boundary");
    target.Undo(); Exact(target);
});
Check("Mixed selection rejects an unmapped text dependency before importing any picture resource", () =>
{
    var donor = Open(true); var picture = donor.Slides[0].Objects.Single();
    var text = donor.CreateObject(donor.Slides[0], new StoryObjectCreationOptions { Type = StoryNewObjectType.TextBox, Name = "Caption", Text = "Portable caption" });
    var envelope = JsonNode.Parse(donor.CopyObjects([picture, text]).ToJson())!;
    var objects = XDocument.Parse(envelope["xml"]!.GetValue<string>()); objects.Root!.Elements().Single(node => node.Name.LocalName == "textBox").SetAttributeValue("styleG", Guid.NewGuid());
    envelope["xml"] = objects.ToString(SaveOptions.DisableFormatting);
    var target = Open(); var data = target.ReadObjectClipboard(envelope.ToJsonString());
    Require(!target.CanPasteObjects(data, target.Slides[0]), "Unmapped mixed text dependency exposed Paste");
    Reject(() => target.PasteObjects(data, target.Slides[0]));
    Require(!target.CanUndo && target.Slides[0].Objects.Count == 0 && target.Media.Count == 0, "Rejected mixed dependency imported partial content"); Exact(target);
});
Check("Foreign Cut snapshot creates independent target history and leaves source Cut ownership separate", () =>
{
    var donor = Open(true); var selected = donor.Slides[0].Objects.Single(); var cut = donor.CopyObjects([selected], true); donor.DeleteObjects([selected]);
    var target = Open(); var added = target.PasteObjects(target.ReadObjectClipboard(cut.ToJson()), target.Slides[0]).Single();
    Require(!added.Name.EndsWith(" copy") && donor.Slides[0].Objects.Count == 0 && donor.CanUndo && target.CanUndo, "Cut/Paste histories or naming were merged");
    target.Undo(); Require(donor.Slides[0].Objects.Count == 0, "Target Undo restored source content"); donor.Undo(); Require(donor.Slides[0].Objects.Count == 1, "Source Undo did not restore Cut content");
});
void RejectForeignPicture(Action<XElement> mutate)
{
    var donor = Open(true); var json = JsonNode.Parse(Clipboard(donor).ToJson())!;
    var xml = XDocument.Parse(json["xml"]!.GetValue<string>()); mutate(xml.Root!.Elements().Single());
    json["xml"] = xml.ToString(SaveOptions.DisableFormatting);
    var target = Open(); var before = target.GetPackagePartBytes(SlidePart); StoryObjectClipboard? data = null;
    try { data = target.ReadObjectClipboard(json.ToJsonString()); }
    catch (Exception error) when (error is NotSupportedException or InvalidDataException or System.Xml.XmlException) { }
    if (data != null)
    {
        Require(!target.CanPasteObjects(data, target.Slides[0]), "Unmapped foreign picture was eligible");
        Reject(() => target.PasteObjects(data, target.Slides[0]));
    }
    Require(!target.CanUndo && target.Media.Count == 0 && target.GetPackagePartBytes(SlidePart).SequenceEqual(before), "Rejected picture changed target graph/history"); Exact(target);
}
Check("Foreign picture rejects unknown appearance, resources and literal relationships at its actual paste boundary", () =>
{
    RejectForeignPicture(n => n.SetAttributeValue("crop", "unknown"));
    RejectForeignPicture(n => n.SetAttributeValue("thumbG", Asset));
    RejectForeignPicture(n => n.Add(new XElement("unknown")));
    RejectForeignPicture(n => n.SetAttributeValue("relId", "unresolved"));
});
Check("Foreign picture rejects ambiguous repeated sections and nested timing ownership", () =>
{
    RejectForeignPicture(n => n.Add(new XElement(n.Element("loc")!)));
    RejectForeignPicture(n => n.Add(new XElement("tmProps", new XElement("tmCtx", new XAttribute("g", Guid.NewGuid())))));
    RejectForeignPicture(n => n.Add(new XElement("tmCtx", new XAttribute("g", Guid.NewGuid()))));
    RejectForeignPicture(n => n.Add(new XComment("Unmapped source metadata")));
});
Check("Foreign picture rejects unresolved state and unsupported appearance flags", () =>
{
    foreach (var pair in new[] { ("initState", "foreign-state"), ("typeName", "foreign-style"), ("editCtx", "foreign-context"), ("rot", "45"), ("shdw", "true"), ("handCur", "true"), ("acc", "unknown") })
        RejectForeignPicture(n => n.SetAttributeValue(pair.Item1, pair.Item2));
});
Check("Foreign picture rejects nonpositive and excessive source geometry before importing media", () =>
{
    RejectForeignPicture(n => n.Element("loc")!.SetAttributeValue("r", "0"));
    RejectForeignPicture(n => n.Element("loc")!.SetAttributeValue("b", "NaN"));
    RejectForeignPicture(n => n.Element("loc")!.SetAttributeValue("r", "100001"));
    RejectForeignPicture(n => n.Add(new XElement("sldSz", new XAttribute("w", "-1"), new XAttribute("h", "720"))));
});
Check("Foreign picture rejects unmapped timing numbers and flags without importing resources", () =>
{
    foreach (var pair in new[] { ("min", "NaN"), ("cur", "-1"), ("min", "86400001"), ("visible", "inherited"), ("hideAll", "unknown") })
        RejectForeignPicture(n => n.Add(new XElement("tmProps", new XAttribute(pair.Item1, pair.Item2))));
    RejectForeignPicture(n => n.Add(new XElement("tmCtxLst", new XAttribute("version", "unknown"))));
});
Check("Foreign picture late insertion and outer failures roll back resources, content types and Redo", () =>
{
    var donor = Open(true); var target = Open(); var data = target.ReadObjectClipboard(Clipboard(donor).ToJson()); target.RenameScene(target.Scenes[0], "Redo"); target.Undo();
    Reject(() => target.RunTransaction(() => { target.PasteObjects(data, target.Slides[0]); throw new InvalidOperationException("Injected outer failure"); }));
    Require(target.Media.Count == 0 && target.Slides[0].Objects.Count == 0 && target.CanRedo && !target.CanUndo, "Outer failure leaked picture resources/history");
    target.Redo(); Require(target.Scenes[0].Name == "Redo", "Outer failure lost Redo branch");
});
Check("Standalone PNG bytes import without any donor project or source filename", () =>
{
    var bytes = Image(); var captured = StoryImageResourceBundle.FromPng(bytes); var json = captured.ToJson(); bytes[0] = 0;
    Require(captured.ToJson() == json && captured.ImageCount == 1, "Captured standalone bytes were mutable");
    var target = Open(); var imported = target.ImportImageResources(StoryImageResourceBundle.FromJson(json), target.Slides[0]).Single();
    Require(target.GetMediaBytes(imported.PartName)!.SequenceEqual(Image()) && target.Media.Count == 1 && target.Slides[0].Objects.Count == 0, "Standalone preload failed or created a picture object");
    Require(StoryProject.Open(Save(target)).GetMediaBytes(imported.PartName)!.SequenceEqual(Image()), "Standalone resource did not survive save/reopen"); target.Undo(); Exact(target);
});
Check("Standalone snapshots have independent identities and can be imported repeatedly", () =>
{
    var a = StoryImageResourceBundle.FromPng(Image()); var b = StoryImageResourceBundle.FromPng(Image()); Require(a.ToJson() != b.ToJson(), "Separate captures reused transport identity");
    var target = Open(); var first = target.ImportImageResources(a, target.Slides[0]).Single(); var second = target.ImportImageResources(a, target.Slides[0]).Single();
    Require(first.AssetId != second.AssetId && first.PartName != second.PartName && target.GetMediaBytes(first.PartName)!.SequenceEqual(target.GetMediaBytes(second.PartName)!), "Repeated standalone import collided"); target.Undo(); target.Undo(); Exact(target);
});
Check("Standalone PNG capture rejects empty, invalid and oversized input without rewriting bytes", () =>
{
    Reject(() => StoryImageResourceBundle.FromPng(null!)); Reject(() => StoryImageResourceBundle.FromPng([]));
    foreach (var bytes in new[] { new byte[1048577], new byte[] { 1, 2, 3 }, Image()[..^1] })
    { var before = Hash(bytes); Reject(() => StoryImageResourceBundle.FromPng(bytes)); Require(Hash(bytes) == before, "Failed capture rewrote caller bytes"); }
});

Check("Mapped media uses identify base and layer objects without changing source or history", () =>
{
    var p = Open(true); var before = FileHash(p.FilePath); var uses = p.FindMediaUses(Media);
    Require(uses.Count == 1 && uses[0].ObjectId == p.Slides[0].Objects.Single().Id && uses[0].SlidePartName == SlidePart && uses[0].LayerId == "" && uses[0].CanSelectObject, "Base image use did not resolve to its selectable object");
    var layerId = Guid.NewGuid().ToString(); var objectId = Guid.NewGuid().ToString();
    var node = XDocument.Parse(Xml(p, SlidePart)); node.Root!.Add(new XElement("sldLayerLst", new XElement("sldLayer", new XAttribute("g", layerId), new XAttribute("name", "Details"), new XElement("shapeLst", new XElement("pic", new XAttribute("g", objectId), new XAttribute("name", "Layer picture"), new XAttribute("assetG", Asset), new XAttribute("zOrder", "0"), new XElement("loc", new XAttribute("l", "10"), new XAttribute("t", "10"), new XAttribute("r", "110"), new XAttribute("b", "110")))))));
    p.ApplyPackageChanges(new Dictionary<string, byte[]> { [SlidePart] = Bytes(node.ToString(SaveOptions.DisableFormatting)) }, new Dictionary<string, byte[]>(), []);
    uses = p.FindMediaUses(Media); Require(uses.Count == 2 && uses.Any(u => u.LayerId == layerId && u.ObjectId == objectId && u.LayerName == "Details"), "Layer use did not resolve its source context");
    p.Undo(); Require(p.FindMediaUses(Media).Count == 1 && FileHash(p.FilePath) == before, "Usage lookup changed history/source"); Exact(p);
});
Check("Preloaded unused media reports no mapped object use and unknown part names reject", () =>
{
    var p = Open(); var imported = p.ImportImageResources(StoryImageResourceBundle.FromPng(Image()), p.Slides[0]).Single();
    Require(p.FindMediaUses(imported.PartName).Count == 0, "Preloading fabricated an object use");
    Reject(() => p.FindMediaUses("story/media/missing.png")); Reject(() => p.FindMediaUses("../outside.png")); Reject(() => p.FindMediaUses(""));
    p.Undo(); Reject(() => p.FindMediaUses(imported.PartName)); Exact(p);
});
Check("Mapped usage updates after deletion, Undo, Redo and independent Save Copy", () =>
{
    var p = Open(true); var source = p.GetPackagePartBytes(SlidePart);
    p.ApplyPackageChanges(new Dictionary<string, byte[]> { [SlidePart] = Bytes("<sld g='slide' name='Slide'><shapeLst/></sld>") }, new Dictionary<string, byte[]>(), []);
    Require(p.FindMediaUses(Media).Count == 0 && StoryProject.Open(Save(p)).FindMediaUses(Media).Count == 0, "Removed object's mapped use stayed cached");
    p.Undo(); Require(p.FindMediaUses(Media).Count == 1 && p.GetPackagePartBytes(SlidePart).SequenceEqual(source), "Undo lost media use");
    p.Redo(); Require(p.FindMediaUses(Media).Count == 0, "Redo left stale media use"); p.Undo(); Exact(p);
});

Check("Baseline JPEG snapshots accept independent grayscale and YCbCr inputs with exact immutable evidence", () =>
{
    using var vectors = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "tests/portable-image-resources/jpeg-import-vectors.json"), Encoding.UTF8));
    foreach (var vector in vectors.RootElement.GetProperty("vectors").EnumerateArray().Where(item => item.GetProperty("valid").GetBoolean()))
    {
        var source = Convert.FromBase64String(vector.GetProperty("base64").GetString()!); var original = source.ToArray();
        var snapshot = StoryJpegImportSnapshot.FromBytes(source); source[0] = 0;
        Require(snapshot.Width == vector.GetProperty("width").GetInt32() && snapshot.Height == vector.GetProperty("height").GetInt32()
            && snapshot.Components == vector.GetProperty("components").GetInt32() && snapshot.ByteLength == original.Length
            && snapshot.Sha256 == vector.GetProperty("sha256").GetString() && snapshot.CopyBytes().SequenceEqual(original), "JPEG snapshot lost dimensions/identity or retained caller bytes: " + vector.GetProperty("name").GetString());
        var copy = snapshot.CopyBytes(); copy[^1] = 0;
        Require(snapshot.CopyBytes().SequenceEqual(original), "A returned JPEG byte array changed private snapshot evidence");
    }
});
Check("JPEG headers, tables, entropy MCU coverage, padding and unsupported metadata fail closed", () =>
{
    using var vectors = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "tests/portable-image-resources/jpeg-import-vectors.json"), Encoding.UTF8));
    foreach (var vector in vectors.RootElement.GetProperty("vectors").EnumerateArray().Where(item => !item.GetProperty("valid").GetBoolean()))
    {
        var source = Convert.FromBase64String(vector.GetProperty("base64").GetString()!); var hash = Hash(source);
        Reject(() => StoryJpegImportSnapshot.FromBytes(source));
        Require(Hash(source) == hash, "Rejected JPEG changed its input: " + vector.GetProperty("name").GetString());
    }
});
Check("JPEG input cannot bypass PNG resource validation or its own raw byte limit", () =>
{
    using var vectors = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "tests/portable-image-resources/jpeg-import-vectors.json"), Encoding.UTF8));
    var jpeg = Convert.FromBase64String(vectors.RootElement.GetProperty("vectors")[0].GetProperty("base64").GetString()!);
    Reject(() => StoryImageResourceBundle.FromPng(jpeg)); Reject(() => StoryJpegImportSnapshot.FromBytes(Image()));
    Reject(() => StoryJpegImportSnapshot.FromBytes(new byte[StoryJpegImportSnapshot.MaxBytes + 1])); Reject(() => StoryJpegImportSnapshot.FromBytes(null!));
});

Check("New courses are written entirely by TramaRamo: no bundled template, images, player settings or other application's names (round 82)", () =>
{
    // Until round 81 a new course was copied from an embedded Storyline-saved course (its masters, layouts, player settings,
    // a thumbnail and a slide image). Round 82 authors every part in StoryNewCourseParts.cs.
    Require(typeof(StoryProject).Assembly.GetManifestResourceNames().All(name => !name.Contains("template", StringComparison.OrdinalIgnoreCase)),
        "The Core still embeds a course template");
    var path = Path.Combine(temp, "new-course-" + Guid.NewGuid().ToString("N") + ".story");
    var project = StoryProject.CreateNew(path, new StoryNewProjectOptions { Title = "Own parts", Author = "Tester" });
    using var archive = ZipFile.OpenRead(path);
    var names = archive.Entries.Select(entry => entry.FullName).ToArray();
    Require(names.All(name => name.EndsWith(".xml", StringComparison.Ordinal) || name.EndsWith(".rels", StringComparison.Ordinal) || name.EndsWith(".psmdcp", StringComparison.Ordinal))
        && !names.Any(name => name.Contains("playerProps", StringComparison.Ordinal) || name.Contains("featureManifest", StringComparison.Ordinal) || name.Contains("thumbnail", StringComparison.Ordinal)),
        "A new course held a non-XML member or a Storyline player, feature or thumbnail part: " + string.Join(", ", names));
    foreach (var entry in archive.Entries)
    {
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8); var text = reader.ReadToEnd();
        Require(!text.Contains("Storyline", StringComparison.OrdinalIgnoreCase) && !text.Contains("Articulate", StringComparison.OrdinalIgnoreCase) && !text.Contains("thumbnail=", StringComparison.Ordinal),
            "A new course part names another application or carries a thumbnail: " + entry.FullName);
    }
    Require(project.Media.Count == 0 && project.Slides.Count == 1 && project.Slides[0].Objects.Count == 0, "The new course was not one empty slide without media");
});
Check("JPEG snapshot cancellation preserves caller bytes and the original API remains usable", () =>
{
    using var vectors = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "tests/portable-image-resources/jpeg-import-vectors.json"), Encoding.UTF8));
    var bytes = Convert.FromBase64String(vectors.RootElement.GetProperty("vectors")[0].GetProperty("base64").GetString()!); var hash = Hash(bytes);
    using var cancellation = new CancellationTokenSource(); cancellation.Cancel(); var rejected = false;
    try { StoryJpegImportSnapshot.FromBytes(bytes, cancellation.Token); } catch (OperationCanceledException) { rejected = true; }
    Func<byte[], StoryJpegImportSnapshot> legacy = StoryJpegImportSnapshot.FromBytes;
    Require(rejected && Hash(bytes) == hash && legacy(bytes).Sha256 == hash, "Cancellation changed input or broke the original snapshot method-group contract");
});

Check("Pixel transforms need a mapped PNG of at most 1 MiB with PNG bytes, while file replacement stays available", () =>
{
    // Padding after IEND keeps the PNG signature and lets the resource size sit exactly at, or one byte over, the limit.
    byte[] Padded(int length) { var bytes = new byte[length]; Image().CopyTo(bytes, 0); return bytes; }
    StoryProject With(byte[] bytes) => Open(true, Declare(Asset, Md5Hex(bytes)), new() { [Media] = bytes });
    var limit = 1024 * 1024;
    var atLimit = With(Padded(limit)); var atLimitPicture = atLimit.Slides[0].Objects.Single();
    Require(atLimit.CanTransformPicturePixels(atLimitPicture) && atLimit.CanImportPictureReplacement(atLimitPicture), "A 1 MiB PNG was refused for pixel transforms");
    var over = With(Padded(limit + 1)); var overPicture = over.Slides[0].Objects.Single();
    Require(!over.CanTransformPicturePixels(overPicture) && over.CanImportPictureReplacement(overPicture), "A PNG one byte over 1 MiB allowed pixel transforms, or lost file replacement");
    byte[] jpegBytes;
    using (var jpegVectors = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "tests/portable-image-resources/jpeg-import-vectors.json"), Encoding.UTF8)))
        jpegBytes = Convert.FromBase64String(jpegVectors.RootElement.GetProperty("vectors")[0].GetProperty("base64").GetString()!);
    var mislabeled = With(jpegBytes); var mislabeledPicture = mislabeled.Slides[0].Objects.Single();
    Require(!mislabeled.CanTransformPicturePixels(mislabeledPicture) && mislabeled.CanImportPictureReplacement(mislabeledPicture), "Non-PNG bytes in a .png resource allowed pixel transforms, or lost file replacement");
    const string JpegMedia = "story/media/photo.jpg";
    // Built without the donor PNG resource, so the picture can only resolve to the JPEG.
    var jpeg = Open(false, "<media g='" + Asset + "' type='Jpeg'><md5Checksum><stream>" + Md5Hex(jpegBytes) + "</stream></md5Checksum></media>", new()
    {
        [JpegMedia] = jpegBytes,
        [SlidePart] = Bytes("<sld g='slide' name='Slide'><shapeLst><pic g='11111111-1111-4111-8111-111111111111' verG='22222222-2222-4222-8222-222222222222' name='Picture' state='7' zOrder='0' assetG='" + Asset + "'><loc l='10' t='20' r='210' b='120'/></pic></shapeLst></sld>"),
        [RelPart] = Bytes("<Relationships xmlns='" + RelNs + "'><Relationship Id='source-media' Type='media' Target='/" + JpegMedia + "'/></Relationships>"),
        ["[Content_Types].xml"] = Bytes("<Types xmlns='" + TypeNs + "'><Default Extension='xml' ContentType='application/xml'/><Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/><Default Extension='bin' ContentType='application/octet-stream'/><Default Extension='png' ContentType='image/png'/><Default Extension='jpg' ContentType='image/jpeg'/></Types>")
    });
    var jpegPicture = jpeg.Slides[0].Objects.Single();
    Require(jpegPicture.ImagePartName != null && jpeg.GetMediaBytes(jpegPicture.ImagePartName)!.SequenceEqual(jpegBytes), "The JPEG fixture did not map its picture to the JPEG resource");
    Require(!jpeg.CanTransformPicturePixels(jpegPicture), "A JPEG-bound picture allowed pixel transforms");
    Require(jpeg.CanImportPictureReplacement(jpegPicture), "A JPEG-bound picture lost file replacement");
    Require(!atLimit.CanUndo && !over.CanUndo && !mislabeled.CanUndo && !jpeg.CanUndo, "Checking eligibility changed history");
});

var report = new { timestamp_utc = DateTimeOffset.UtcNow, core_sha256 = Hash(File.ReadAllBytes(typeof(StoryProject).Assembly.Location)), passed = cases.Count - failures, failed = failures, cases, scope = "Closed PNG resource capture/import, guarded foreign picture objects, mapped usage and bounded baseline JFIF entropy/cancellation preflight. Actual JPEG pixel decode/conversion and native acceptance remain separate WPF/native gates." };
Directory.CreateDirectory(Path.Combine(root, "docs")); CorpusPaths.WriteAllText(Path.Combine(root, "docs/portable-image-resources-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
Console.WriteLine(JsonSerializer.Serialize(report)); if (failures == 0) Directory.Delete(temp, true); return failures == 0 ? 0 : 1;
