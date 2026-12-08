using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using TramaRamo.Core;

// Fixed identities independently observed in original ZIP/XML. This checker does
// not reproduce the resource-name encoding algorithm used by the importer.
string quiz = CorpusPaths.Resolve(@"{cmm125-2017}\M5\Sample Quiz Module 5.story");
string assessment = CorpusPaths.Resolve(@"{articulate-projects}\T&D Skill Assessment - SL2 Backup.story");
string module = CorpusPaths.Resolve(@"{cmm125-2017}\M1\Module 1 - CA.story");
var actual = new[]
{
    new AssetCase("point-monster", quiz, "story/slides/slide4.xml", "e88166ae-2601-4e30-854e-57ceb79f2a43", "d51ae60c-fd73-4f62-af04-56c5049c35b3", "story/media/R6oZYHQ7gW5s.png", 316502, "C8C92F49883BF48427F8389C4A474ED2"),
    new AssetCase("green-monster", quiz, "story/slides/slide3.xml", "8a006d13-7995-44db-ac6f-352e6e5dba66", "c3ca5f67-1431-4218-95db-32d3c99818c1", "story/media/R5fof0iQIcFT.png", 447399, "5232B44B0DDA59F284ADE2094C23A320"),
    new AssetCase("directions-green", quiz, "story/slides/slide2.xml", "fde98a4a-8b65-4c62-b63d-09e161b17d57", "0f911a83-e068-4d45-affc-d62e33faacbe", "story/media/R6dJyGEu8FJj.png", 195113, "2402F77235885C831DACC4C49E1903CC"),
    new AssetCase("directions-blue", quiz, "story/slides/slide2.xml", "2f4ca74f-d56e-4536-a106-7657397a276a", "97382b28-ab20-43b2-8311-9cfbe074aedb", "story/media/R5oLyXZhFPNQ.png", 222084, "6966A277BAA0878B0FB75EBF2F97BDE4"),
    new AssetCase("title-video-poster", quiz, "story/slides/slide.xml", "1cd5fad4-0445-42e8-a29b-b7edb85d5a43", "824646f2-af6b-4ec3-a1c2-2a5aed4fcf14", "story/media/R6lGBOSYJshe.jpg", 11673, "FAFB8831F5CE99E7A6A3E70759D7FD15"),
    new AssetCase("recompressed-line", quiz, "story/slides/slide4.xml", "1c2de13c-b47a-4025-84e0-37e5cb0cdd1c", "b5b4a301-87c7-4ca7-b2d7-1296eb3c23f8", "story/media/R6a1pzjU1DO5.png", 11780, "F22AF0EDB5BFAC528023C7F4FC0593CC"),
    new AssetCase("older-book-cover", assessment, "story/slides/slide16.xml", "6ec37421-ad54-4d73-8e8c-b406ae01a122", "b4dba989-b62f-4909-94a7-38f8c1270a3b", "story/media/R6GmJK4E4yK1.jpg", 571853, "90A61CB96E679CEFB5D61B36A0595245"),
    new AssetCase("module-intro-poster", module, "story/slides/slide.xml", "330887ae-22ee-4547-805f-384059a8e65f", "c21c123b-b2bc-43ac-871f-7de7c5f650fa", "story/media/R5oEHLjlb4Hb.jpg", 9978, "50F46B71A838D9141B64FFD91880AD21")
};
var assertions = 0;
var reports = new List<object>();
void Check(bool condition, string message) { assertions++; if (!condition) throw new InvalidOperationException(message); }
static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
static string Md5(byte[] bytes) => Convert.ToHexString(MD5.HashData(bytes));
var sources = actual.Select(a => a.Source).Distinct().ToDictionary(p => p, p => (Before: Hash(p), Project: StoryProject.Open(p)));
foreach (var item in actual)
{
    var project = sources[item.Source].Project;
    var model = project.Slides.Single(s => s.PartName == item.Slide).Objects.Single(o => o.Id == item.Object);
    Check(model.ImagePartName == item.Member, item.Label + ": parsed image member differs");
    var parsedBytes = project.GetMediaBytes(model.ImagePartName!);
    var aliasBytes = project.GetMediaBytes("asset:" + item.Asset);
    Check(parsedBytes?.Length == item.Length && Md5(parsedBytes) == item.Md5, item.Label + ": parsed image bytes differ");
    Check(aliasBytes != null && parsedBytes!.SequenceEqual(aliasBytes), item.Label + ": hashless asset alias differs");
    using var zip = ZipFile.OpenRead(item.Source);
    using var stream = zip.GetEntry(item.Member)!.Open();
    using var raw = new MemoryStream(); stream.CopyTo(raw);
    Check(parsedBytes!.SequenceEqual(raw.ToArray()), item.Label + ": bytes differ from independently read original ZIP member");
    reports.Add(new { label = item.Label, status = "passed", member = item.Member, bytes = item.Length, md5 = item.Md5 });
}
foreach (var pair in sources)
    Check(pair.Value.Before == Hash(pair.Key) && !pair.Value.Project.IsDirty, "Original source changed during asset inspection");

const string knownGuid = "d51ae60c-fd73-4f62-af04-56c5049c35b3";
const string knownMember = "story/media/R6oZYHQ7gW5s.png";
const string collisionGuid = "d51ae60c-fd73-4f62-0000-000000000001";
var firstBytes = new byte[] { 137, 80, 78, 71, 65, 83, 83, 69, 84, 65 };
var preferredBytes = new byte[] { 137, 80, 78, 71, 65, 83, 83, 69, 84, 66 };
var temp = Path.Combine(Path.GetTempPath(), "StoryCanvas-image-assets-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);

string Fixture(string label, string objectAsset, string[] registry, bool ownerRelationship = true, bool ambiguous = false, string? checksum = null, bool addPreferred = false)
{
    var path = Path.Combine(temp, label + ".story");
    using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
    void Add(string name, byte[] bytes) { using var entry = zip.CreateEntry(name).Open(); entry.Write(bytes); }
    void Xml(string name, XElement element) => Add(name, Encoding.UTF8.GetBytes(element.ToString(SaveOptions.DisableFormatting)));
    var media = registry.Select(g => new XElement("media", new XAttribute("g", g), new XAttribute("type", "Png"), new XAttribute("bytes", "999999"),
        checksum != null && g == knownGuid ? new XElement("md5Checksum", new XElement("stream", checksum)) : null));
    Xml("story/story.xml", new XElement("story", new XElement("sceneLst"), new XElement("mediaLst", media)));
    Xml("story/slides/slide.xml", new XElement("sld", new XAttribute("g", "source-slide"), new XAttribute("name", "Asset identity fixture"),
        new XElement("shapeLst", new XElement("pic", new XAttribute("g", "picture"), new XAttribute("name", "Fixture image"), new XAttribute("assetG", objectAsset),
            new XElement("loc", new XAttribute("l", "0"), new XAttribute("t", "0"), new XAttribute("r", "100"), new XAttribute("b", "100"))))));
    var relationships = new XElement("Relationships");
    if (ownerRelationship) relationships.Add(new XElement("Relationship", new XAttribute("Id", "not-referenced-by-shape"), new XAttribute("Target", "/" + knownMember)));
    if (ambiguous && ownerRelationship) relationships.Add(new XElement("Relationship", new XAttribute("Id", "also-not-referenced"), new XAttribute("Target", "/story/media/R6oZYHQ7gW5s.jpg")));
    if (addPreferred) relationships.Add(new XElement("Relationship", new XAttribute("Id", "preferred-not-referenced"), new XAttribute("Target", "/story/media/preferred.png")));
    Xml("story/slides/_rels/slide.xml.rels", relationships);
    Add(knownMember, firstBytes);
    if (ambiguous) Add("story/media/R6oZYHQ7gW5s.jpg", preferredBytes);
    if (addPreferred) Add("story/media/preferred.png", preferredBytes);
    return path;
}

foreach (var label in new[] { "valid-wrong-size", "unknown-guid", "unregistered", "malformed-guid", "zero-guid", "no-owner-relationship", "ambiguous-extension", "guid-stem-collision", "checksum-priority", "unavailable-checksum" })
{
    var objectAsset = label switch { "unknown-guid" => "00000000-0000-4000-8000-000000000001", "malformed-guid" => "not-a-guid", "zero-guid" => Guid.Empty.ToString(), _ => knownGuid };
    var registry = label switch { "unregistered" => Array.Empty<string>(), "guid-stem-collision" => new[] { knownGuid, collisionGuid }, _ => new[] { objectAsset } };
    var checksum = label == "checksum-priority" ? Md5(preferredBytes) : label == "unavailable-checksum" ? new string('F', 32) : null;
    var path = Fixture(label, objectAsset, registry, label != "no-owner-relationship", label == "ambiguous-extension", checksum, label == "checksum-priority");
    var before = Hash(path);
    var project = StoryProject.Open(path);
    var image = project.Slides.Single().Objects.Single().ImagePartName;
    var alias = project.GetMediaBytes("asset:" + objectAsset);
    if (label == "valid-wrong-size")
    {
        Check(image == knownMember && alias != null && alias.SequenceEqual(firstBytes), "Exact registered resource failed with deliberately incorrect size metadata");
    }
    else if (label == "checksum-priority")
    {
        Check(image == "asset:" + knownGuid && alias != null && alias.SequenceEqual(preferredBytes), "Existing checksum did not take priority over derived filename");
        Check(!alias!.SequenceEqual(firstBytes), "Checksum priority chose wrong named image");
    }
    else if (label == "unavailable-checksum")
        Check(image == "asset:" + knownGuid && alias == null, "Unavailable authoritative checksum fell through to named resource");
    else if (label == "no-owner-relationship")
    {
        Check(image == null, "Parsed object accepted a resource without its owning relationship");
        Check(alias != null && alias.SequenceEqual(firstBytes), "Global declared asset alias unexpectedly required an owner relationship");
    }
    else Check(image == null && alias == null, label + ": unresolved/ambiguous identity was assigned an image");
    Check(before == Hash(path) && !project.IsDirty, label + ": asset lookup mutated the source");
    reports.Add(new { label, status = "passed" });
    File.Delete(path);
}
var result = JsonSerializer.Serialize(new { passed = true, assertions, actualAssets = actual.Length, syntheticCases = 10, cases = reports }, new JsonSerializerOptions { WriteIndented = true });
var destination = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine(temp, "image-asset-check-results.json"));
Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
File.WriteAllText(destination, result + "\n", Encoding.UTF8);
Console.WriteLine(result);

sealed record AssetCase(string Label, string Source, string Slide, string Object, string Asset, string Member, int Length, string Md5);
