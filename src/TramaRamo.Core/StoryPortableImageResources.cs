using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace TramaRamo.Core;

// Serialized records contain strings only. Decoded bytes are private immutable
// versions, never arrays returned to a caller or shared with package history.
internal sealed record PortablePngRecord(string AssetId, string SourcePart, string Sha256, string Data);

/// <summary>A bounded self-contained PNG resource snapshot, independent of its source file.</summary>
public sealed class StoryImageResourceBundle
{
    internal const int MaxBytes = 1024 * 1024, MaxJsonBytes = 2 * 1024 * 1024, MaxImages = 64;
    private readonly PortablePngRecord[] _records;
    internal IReadOnlyList<PortablePngRecord> Records => Array.AsReadOnly(_records);
    public int ImageCount => _records.Length;
    public long TotalBytes { get; }
    public long TotalPixels { get; }

    internal StoryImageResourceBundle(IEnumerable<PortablePngRecord> records)
    {
        _records = records.ToArray();
        if (_records.Length is < 1 or > MaxImages) throw new NotSupportedException("Capture between one and 64 PNG resources.");
        var identities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0, pixels = 0;
        foreach (var record in _records)
        {
            if (record == null || !Guid.TryParseExact(record.AssetId, "D", out var id) || id == Guid.Empty || !identities.Add(record.AssetId)
                || record.SourcePart == null || !record.SourcePart.StartsWith("story/media/", StringComparison.Ordinal)
                || !record.SourcePart.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                || record.Sha256 == null || record.Sha256.Length != 64 || record.Sha256.Any(c => !Uri.IsHexDigit(c))
                || record.Data == null || record.Data.Length > ((MaxBytes + 2) / 3) * 4)
                throw new InvalidDataException("The PNG resource snapshot has invalid or ambiguous ownership.");
            PreservingZip.ValidateAddedName(record.SourcePart);
            var bytes = Decode(record);
            total += bytes.LongLength;
            pixels += ReadPngSize(bytes);
            if (pixels > 64000000) throw new NotSupportedException("The aggregate PNG dimensions exceed 64 million pixels.");
            if (total > MaxBytes) throw new NotSupportedException("The PNG resource snapshot exceeds the 1 MiB aggregate limit.");
        }
        TotalBytes = total; TotalPixels = pixels;
        if (Encoding.UTF8.GetByteCount(ToJson()) > MaxJsonBytes) throw new NotSupportedException("The PNG resource envelope exceeds 2 MiB.");
    }

    internal static byte[] Decode(PortablePngRecord record)
    {
        var bytes = Convert.FromBase64String(record.Data);
        if (bytes.Length > MaxBytes || Convert.ToBase64String(bytes) != record.Data
            || !Convert.ToHexString(SHA256.HashData(bytes)).Equals(record.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The PNG snapshot bytes do not match their immutable hash.");
        // Chunk/CRC/critical-order bounds; bitmap decoding remains a WPF gate.
        ReadPngSize(bytes);
        return bytes;
    }

    private static long ReadPngSize(byte[] bytes) => StoryPortablePng.Validate(bytes);

    public string ToJson() => JsonSerializer.Serialize(new { format = "StoryCanvas.PngResources", version = 1, images = _records });

    /// <summary>Snapshots a standalone PNG without retaining its filename or opening a source project.</summary>
    public static StoryImageResourceBundle FromPng(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length > MaxBytes) throw new NotSupportedException("Choose a PNG file no larger than 1 MiB.");
        // Caller changes cannot affect a captured version or its hash.
        var snapshot = (byte[])bytes.Clone();
        StoryPortablePng.Validate(snapshot);
        var asset = Guid.NewGuid().ToString();
        return new([new PortablePngRecord(asset, "story/media/import-" + Guid.NewGuid().ToString("N") + ".png",
            Convert.ToHexString(SHA256.HashData(snapshot)), Convert.ToBase64String(snapshot))]);
    }

    /// <summary>Reads a closed data envelope; no paths, URLs or source projects are opened.</summary>
    public static StoryImageResourceBundle FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > MaxJsonBytes || Encoding.UTF8.GetByteCount(json) > MaxJsonBytes)
            throw new NotSupportedException("The PNG resource envelope exceeds 2 MiB.");
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
        var root = document.RootElement;
        static void Fields(JsonElement element, params string[] fields)
        {
            if (element.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected a PNG resource record.");
            var names = element.EnumerateObject().Select(p => p.Name).ToArray();
            if (names.Length != fields.Length || names.Distinct(StringComparer.Ordinal).Count() != names.Length || names.Any(n => !fields.Contains(n, StringComparer.Ordinal)))
                throw new InvalidDataException("Unknown or repeated PNG resource metadata is not supported.");
        }
        Fields(root, "format", "version", "images");
        if (root.GetProperty("format").GetString() != "StoryCanvas.PngResources" || root.GetProperty("version").GetInt32() != 1)
            throw new NotSupportedException("This PNG resource snapshot format is not supported.");
        var images = root.GetProperty("images");
        if (images.ValueKind != JsonValueKind.Array || images.GetArrayLength() is < 1 or > MaxImages)
            throw new NotSupportedException("Capture between one and 64 PNG resources.");
        var records = new List<PortablePngRecord>();
        foreach (var image in images.EnumerateArray())
        {
            Fields(image, "AssetId", "SourcePart", "Sha256", "Data");
            records.Add(new(image.GetProperty("AssetId").GetString()!, image.GetProperty("SourcePart").GetString()!, image.GetProperty("Sha256").GetString()!, image.GetProperty("Data").GetString()!));
        }
        return new(records);
    }
}

public sealed record StoryImportedImageResource(string SourceAssetId, string AssetId, string PartName, string RelationshipId);

public sealed partial class StoryProject
{
    /// <summary>Captures only selected mapped PNG resources under the closed registry contract.</summary>
    public StoryImageResourceBundle CaptureClipboardImageResources(StoryObjectClipboard data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.ProjectIdentity != _identity) throw new InvalidOperationException("Capture resources from their owning open project.");
        if (data.Images.Count is < 1 or > StoryImageResourceBundle.MaxImages
            || data.Images.Any(i => !_entrySizes.ContainsKey(i.PartName) || !i.PartName.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            || data.Images.Sum(i => _entrySizes[i.PartName]) > StoryImageResourceBundle.MaxBytes)
            throw new NotSupportedException("Choose up to 64 mapped PNG resources totaling at most 1 MiB.");
        ValidateClipboardNodes(data); ValidateClipboardImages(data, true);
        var records = new List<PortablePngRecord>();
        long total = 0;
        foreach (var image in data.Images)
        {
            var declaration = _story.Current(_edits).Descendants().Single(e => e.Name.LocalName == "media" && A(e, "g").Equals(image.AssetId, StringComparison.OrdinalIgnoreCase));
            if (declaration.Name.Namespace != _story.Current(_edits).Root!.Name.Namespace || A(declaration, "type") != "Png"
                || declaration.Attributes().Any(a => !a.IsNamespaceDeclaration && (a.Name.Namespace != XNamespace.None || a.Name.LocalName is not ("g" or "type"))))
                throw new NotSupportedException("This image declaration requires an additional resource ownership contract.");
            var checksum = Child(declaration, "md5Checksum");
            var expected = new XElement(declaration.Name, new XAttribute("g", image.AssetId), new XAttribute("type", "Png"));
            if (checksum != null && (Child(checksum, "stream")?.Value.Length != 32))
                throw new NotSupportedException("The source PNG checksum declaration is not mapped.");
            if (checksum != null)
                expected.Add(new XElement(declaration.Name.Namespace + "md5Checksum", new XElement(declaration.Name.Namespace + "stream", Child(checksum, "stream")?.Value ?? "")));
            var actual = new XElement(declaration);
            foreach (var a in actual.DescendantsAndSelf().Attributes().Where(a => a.IsNamespaceDeclaration).ToArray()) a.Remove();
            foreach (var whitespace in actual.DescendantNodes().OfType<XText>().Where(t => t.Parent?.HasElements == true && string.IsNullOrWhiteSpace(t.Value)).ToArray()) whitespace.Remove();
            // Unknown text/comments/children/attributes cannot carry source ownership into a new project.
            if (!XNode.DeepEquals(actual, expected)) throw new NotSupportedException("Unknown image registry metadata is not portable.");
            var bytes = GetMediaBytes(image.PartName) ?? throw new InvalidDataException("The image bytes are missing.");
            total += bytes.LongLength;
            if (total > StoryImageResourceBundle.MaxBytes) throw new NotSupportedException("The PNG resource snapshot exceeds the 1 MiB aggregate limit.");
            records.Add(new(image.AssetId, image.PartName, image.MediaHash, Convert.ToBase64String(bytes)));
        }
        return new(records);
    }

    /// <summary>
    /// Imports resources only, not selected objects. Object transfer must prove
    /// its own dependency closure before using the returned asset mapping.
    /// </summary>
    public IReadOnlyList<StoryImportedImageResource> ImportImageResources(StoryImageResourceBundle bundle, StorySlide slide)
    {
        ArgumentNullException.ThrowIfNull(bundle);
        var target = ObjectInsertionTarget(slide, "");
        var story = GetPart("story/story.xml"); var storyXml = StructuralXmlFor(story); var storyRoot = storyXml.Document.Root!;
        var lists = storyRoot.Elements().Where(e => e.Name.LocalName == "mediaLst" && e.Name.Namespace == storyRoot.Name.Namespace).ToArray();
        if (lists.Length != 1 || storyRoot.Elements().Count(e => e.Name.LocalName == "mediaLst") != 1)
            throw new NotSupportedException("A unique mapped project media registry is required before importing resources.");
        const string typesName = "[Content_Types].xml", typesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";
        if (!_entrySizes.ContainsKey(typesName)) throw new NotSupportedException("A mapped content-type catalog is required before importing resources.");
        var types = GetPart(typesName); var typesXml = StructuralXmlFor(types); var typesRoot = typesXml.Document.Root!;
        XNamespace typesNs = typesNamespace;
        if (typesRoot.Name != typesNs + "Types" || typesRoot.Elements().Any(e => e.Name != typesNs + "Default" && e.Name != typesNs + "Override"))
            throw new NotSupportedException("The target content-type namespace is not mapped.");
        var relName = RelationshipPart(target.Part.Name); var hasRels = _entrySizes.ContainsKey(relName);
        var relPart = hasRels ? GetPart(relName) : null;
        var relXml = hasRels ? StructuralXmlFor(relPart!) : new LexicalXml("<Relationships xmlns=\"" + RelationshipsNamespace + "\"/>");
        var relRoot = relXml.Document.Root!; XNamespace relNs = RelationshipsNamespace;
        if (relRoot.Name != relNs + "Relationships" || relRoot.Elements().Any(e => e.Name != relNs + "Relationship"))
            throw new NotSupportedException("The destination relationship namespace is not mapped.");
        var relationIds = relRoot.Elements().Select(e => A(e, "Id")).ToHashSet(StringComparer.Ordinal);
        if (relationIds.Contains("") || relationIds.Count != relRoot.Elements().Count()) throw new InvalidDataException("The target relationship IDs are ambiguous.");
        var relOverride = typesRoot.Elements(typesNs + "Override").Where(e => Uri.UnescapeDataString(A(e, "PartName").TrimStart('/')) == relName).ToArray();
        var relDefault = typesRoot.Elements(typesNs + "Default").Where(e => A(e, "Extension").Equals("rels", StringComparison.OrdinalIgnoreCase)).ToArray();
        const string relContentType = "application/vnd.openxmlformats-package.relationships+xml";
        if (relOverride.Length > 1 || relDefault.Length > 1 || hasRels && (relOverride.Length == 1 ? A(relOverride[0], "ContentType") : relDefault.Length == 1 ? A(relDefault[0], "ContentType") : "") != relContentType)
            throw new NotSupportedException("The destination relationship content type is not mapped.");
        var reserved = _entrySizes.Keys.Where(IsXmlPart).SelectMany(n => GetPart(n).Current(_edits).Descendants().Attributes()).Select(a => a.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        reserved.UnionWith(bundle.Records.Select(r => r.AssetId));
        var names = _entrySizes.Keys.Concat(_sourceEntrySizes.Keys).ToHashSet(StringComparer.OrdinalIgnoreCase);
        names.UnionWith(typesRoot.Elements(typesNs + "Override").Select(e => Uri.UnescapeDataString(A(e, "PartName").TrimStart('/'))));
        var additions = new Dictionary<string, byte[]>(); var declarations = new List<string>(); var links = new List<string>(); var contentTypes = new List<string>();
        var result = new List<StoryImportedImageResource>();
        foreach (var resource in bundle.Records)
        {
            var bytes = StoryImageResourceBundle.Decode(resource);
            string id, partName;
            do { id = Guid.NewGuid().ToString(); partName = "story/media/" + ImageResourceStem(id) + ".png"; } while (!reserved.Add(id) || !names.Add(partName));
            string relId; do { relId = "R" + Guid.NewGuid().ToString("N"); } while (!relationIds.Add(relId));
            additions.Add(partName, bytes);
            var ns = storyRoot.Name.Namespace;
            declarations.Add(new XElement(ns + "media", new XAttribute("g", id), new XAttribute("type", "Png"),
                new XElement(ns + "md5Checksum", new XElement(ns + "stream", Convert.ToHexString(MD5.HashData(bytes))))).ToString(SaveOptions.DisableFormatting));
            links.Add(new XElement(relNs + "Relationship", new XAttribute("Id", relId), new XAttribute("Type", "media"), new XAttribute("Target", "/" + string.Join("/", partName.Split('/').Select(Uri.EscapeDataString)))).ToString(SaveOptions.DisableFormatting));
            contentTypes.Add(new XElement(typesNs + "Override", new XAttribute("PartName", "/" + partName), new XAttribute("ContentType", "image/png")).ToString(SaveOptions.DisableFormatting));
            result.Add(new(resource.AssetId, id, partName, relId));
        }
        if (!hasRels)
            contentTypes.Add(new XElement(typesNs + "Override", new XAttribute("PartName", "/" + relName), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")).ToString(SaveOptions.DisableFormatting));
        var replacements = new Dictionary<string, byte[]>
        {
            [story.Name] = story.Encode(LexicalXml.Apply(storyXml.Text, [storyXml.AppendChild(lists[0], string.Concat(declarations))])),
            [typesName] = types.Encode(LexicalXml.Apply(typesXml.Text, [typesXml.AppendChild(typesRoot, string.Concat(contentTypes))]))
        };
        var relText = LexicalXml.Apply(relXml.Text, [relXml.AppendChild(relRoot, string.Concat(links))]);
        if (hasRels) replacements.Add(relName, relPart!.Encode(relText)); else additions.Add(relName, new UTF8Encoding(false).GetBytes(relText));
        ApplyPackageChanges(replacements, additions, []);
        return result.AsReadOnly();
    }
}
