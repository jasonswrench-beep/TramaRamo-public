using System.Security.Cryptography;

namespace TramaRamo.Core;

/// <summary>
/// Exact direct inbound package-relationship evidence for one caption-like
/// resource. This record does not assert that the source part or any object in
/// it owns or presents the resource.
/// </summary>
public sealed record StoryCaptionInboundRelationship(
    string SourcePartName,
    string RelationshipPartName,
    string RelationshipId,
    string RelationshipType,
    string TargetSourceValue,
    string TargetModeSourceValue,
    string ResolvedTargetPartName);

/// <summary>
/// Detached package evidence for one bounded caption-like resource. Format is
/// the exact lower-case package extension only; language and synchronized-media
/// ownership are intentionally unresolved.
/// </summary>
public sealed record StoryCaptionResourceInventory(
    string PartName,
    string FileName,
    string FormatExtension,
    string ContentTypeSourceKind,
    string ContentTypeSourceKey,
    string ContentTypeSourceValue,
    long Size,
    string Sha256,
    IReadOnlyList<StoryCaptionInboundRelationship> InboundRelationships);

public sealed partial class StoryProject
{
    private sealed record PackageContentTypeEvidence(string Kind, string Key, string Value);

    private static readonly HashSet<string> CaptionResourceExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".srt", ".vtt", ".sbv", ".sub"
    };

    /// <summary>
    /// Returns exact, read-only evidence for bounded caption-like members under
    /// story/media and any closed direct inbound internal relationships. It does
    /// not parse caption text, infer language, bind a resource to an audio/video
    /// object, invent transcript ownership, author captions or publish output.
    /// </summary>
    public IReadOnlyList<StoryCaptionResourceInventory> GetCaptionResourceInventory()
    {
        lock (_mediaGate)
        {
            var resources = _entrySizes
                .Where(pair => pair.Key.StartsWith("story/media/", StringComparison.Ordinal)
                    && !pair.Key.EndsWith('/')
                    && CaptionResourceExtensions.Contains(Path.GetExtension(pair.Key))
                    && pair.Value > 0 && pair.Value <= 8 * 1024 * 1024)
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .ToArray();
            if (resources.Length > 1024) return Array.Empty<StoryCaptionResourceInventory>();

            var inbound = resources.ToDictionary(pair => pair.Key,
                _ => new List<StoryCaptionInboundRelationship>(), StringComparer.Ordinal);
            var relationshipParts = _entrySizes
                .Where(pair => pair.Key.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)
                    && pair.Value > 0 && pair.Value <= 4 * 1024 * 1024)
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .ToArray();
            if (relationshipParts.Length > 4096) return Array.Empty<StoryCaptionResourceInventory>();

            var contentTypes = ClosedContentTypeEvidence(resources.Select(item => item.Key));

            var totalRelationships = 0;
            foreach (var relationshipPart in relationshipParts)
            {
                try
                {
                    var sourcePart = RelationshipOwner(relationshipPart.Key);
                    if (sourcePart.Length == 0 || !_entrySizes.ContainsKey(sourcePart)) continue;
                    var root = GetPart(relationshipPart.Key).Current(_edits).Root;
                    var elements = root?.Elements().Where(element => element.Name.LocalName == "Relationship").ToArray();
                    if (root?.Name.LocalName != "Relationships" || elements == null || elements.Length > 1024
                        || root.Elements().Any(element => element.Name.LocalName != "Relationship")) continue;
                    var ids = new HashSet<string>(StringComparer.Ordinal);
                    var evidence = new List<(string Target, StoryCaptionInboundRelationship Relationship)>();
                    var valid = true;
                    foreach (var relationship in elements)
                    {
                        var id = A(relationship, "Id");
                        var type = A(relationship, "Type");
                        var target = A(relationship, "Target");
                        var mode = A(relationship, "TargetMode");
                        if (id.Length == 0 || type.Length == 0 || target.Length == 0 || !ids.Add(id)
                            || mode.Length > 0
                                && !mode.Equals("Internal", StringComparison.OrdinalIgnoreCase)
                                && !mode.Equals("External", StringComparison.OrdinalIgnoreCase))
                        {
                            valid = false;
                            break;
                        }
                        if (mode.Equals("External", StringComparison.OrdinalIgnoreCase)) continue;
                        var resolved = RelationshipTarget(sourcePart, target);
                        if (!inbound.ContainsKey(resolved)) continue;
                        evidence.Add((resolved, new StoryCaptionInboundRelationship(sourcePart,
                            relationshipPart.Key, id, type, target, mode, resolved)));
                    }
                    if (!valid) continue;
                    totalRelationships = checked(totalRelationships + evidence.Count);
                    if (totalRelationships > 4096) return Array.Empty<StoryCaptionResourceInventory>();
                    foreach (var item in evidence) inbound[item.Target].Add(item.Relationship);
                }
                catch (Exception error) when (error is InvalidDataException or InvalidOperationException
                           or IOException or NotSupportedException or System.Xml.XmlException)
                {
                    // A malformed or ambiguous relationship part contributes no
                    // ownership-like evidence. The resource record remains exact.
                }
            }

            var result = new List<StoryCaptionResourceInventory>(resources.Length);
            foreach (var resource in resources)
            {
                var bytes = ReadBytes(resource.Key, 8 * 1024 * 1024);
                if (bytes.LongLength != resource.Value) return Array.Empty<StoryCaptionResourceInventory>();
                var relationships = inbound[resource.Key]
                    .OrderBy(item => item.SourcePartName, StringComparer.Ordinal)
                    .ThenBy(item => item.RelationshipPartName, StringComparer.Ordinal)
                    .ThenBy(item => item.RelationshipId, StringComparer.Ordinal)
                    .ToList().AsReadOnly();
                var typeKind = ""; var typeKey = ""; var typeValue = "";
                if (contentTypes.TryGetValue(resource.Key, out var type))
                {
                    typeKind = type.Kind; typeKey = type.Key; typeValue = type.Value;
                }
                result.Add(new StoryCaptionResourceInventory(resource.Key, Path.GetFileName(resource.Key),
                    Path.GetExtension(resource.Key).ToLowerInvariant(), typeKind, typeKey, typeValue, resource.Value,
                    Convert.ToHexString(SHA256.HashData(bytes)), relationships));
            }
            return result.AsReadOnly();
        }
    }

    private IReadOnlyDictionary<string, PackageContentTypeEvidence> ClosedContentTypeEvidence(IEnumerable<string> partNames)
    {
        var wanted = partNames.Distinct(StringComparer.Ordinal).Take(4097).ToArray();
        var result = new Dictionary<string, PackageContentTypeEvidence>(StringComparer.Ordinal);
        if (wanted.Length > 4096 || !_entrySizes.TryGetValue("[Content_Types].xml", out var typeSize)
            || typeSize <= 0 || typeSize > 4 * 1024 * 1024) return result;
        try
        {
            var root = GetPart("[Content_Types].xml").Current(_edits).Root;
            var defaults = new Dictionary<string, (string Key, string Value)>(StringComparer.OrdinalIgnoreCase);
            var overrides = new Dictionary<string, (string Key, string Value)>(StringComparer.Ordinal);
            var entries = root?.Elements().ToArray();
            var valid = root?.Name.LocalName == "Types" && entries != null && entries.Length <= 4096;
            foreach (var entry in entries ?? [])
            {
                var value = A(entry, "ContentType");
                if (entry.Name.LocalName == "Default")
                {
                    var key = A(entry, "Extension");
                    if (key.Length == 0 || value.Length == 0 || !defaults.TryAdd(key, (key, value))) valid = false;
                }
                else if (entry.Name.LocalName == "Override")
                {
                    var raw = A(entry, "PartName");
                    var key = Uri.UnescapeDataString(raw.TrimStart('/'));
                    if (raw.Length == 0 || key.Length == 0 || value.Length == 0 || !overrides.TryAdd(key, (raw, value))) valid = false;
                }
                else valid = false;
            }
            if (!valid) return result;
            foreach (var partName in wanted)
            {
                if (overrides.TryGetValue(partName, out var exact))
                    result.Add(partName, new PackageContentTypeEvidence("Override", exact.Key, exact.Value));
                else if (defaults.TryGetValue(Path.GetExtension(partName).TrimStart('.'), out var fallback))
                    result.Add(partName, new PackageContentTypeEvidence("Default", fallback.Key, fallback.Value));
            }
        }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException
                   or IOException or NotSupportedException or System.Xml.XmlException or UriFormatException)
        {
            // An ambiguous type catalog contributes no format declaration.
            result.Clear();
        }
        return result;
    }
}
