using System.Globalization;
using System.Security.Cryptography;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed record StoryAudioInventory(
    string SlidePartName,
    string SlideId,
    string SlideName,
    string SceneName,
    string LayerId,
    string LayerName,
    string ObjectId,
    string ObjectName,
    int SourceOrder,
    double StartMilliseconds,
    double DurationMilliseconds,
    string AssetId,
    string DeclarationType,
    string RelationshipId,
    string MediaPartName,
    string MediaExtension,
    string ContentTypeSourceKind,
    string ContentTypeSourceKey,
    string ContentTypeSourceValue,
    long MediaSize,
    string Sha256);

public sealed record StoryVideoInventory(
    string SlidePartName,
    string SlideId,
    string SlideName,
    string SceneName,
    string LayerId,
    string LayerName,
    string ObjectId,
    string ObjectName,
    int SourceOrder,
    double StartMilliseconds,
    double DurationMilliseconds,
    string AssetId,
    string RelationshipId,
    string MediaPartName,
    string MediaExtension,
    string ContentTypeSourceKind,
    string ContentTypeSourceKey,
    string ContentTypeSourceValue,
    long MediaSize,
    string Sha256,
    string PosterAssetId,
    string PosterRelationshipId,
    string PosterPartName,
    long PosterSize,
    string PosterSha256,
    string PlaySourceValue,
    string ShowControlsSourceValue,
    string LoopSourceValue,
    string DisplayModeSourceValue,
    string SourceTypeSourceValue);

public sealed partial class StoryProject
{
    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".aac", ".aif", ".aiff", ".m4a", ".mp3", ".ogg", ".wav", ".wma"
    };
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".3g2", ".3gp", ".asf", ".avi", ".dv", ".m1v", ".m2v", ".m4v", ".mov", ".mp4", ".mpe", ".mpeg", ".mpg", ".qt", ".wmv"
    };

    /// <summary>
    /// Returns detached evidence for the deliberately closed direct sound-object subset.
    /// No audio is decoded, played, imported, replaced or edited.
    /// </summary>
    public IReadOnlyList<StoryAudioInventory> GetAudioInventory()
    {
        var result = new List<StoryAudioInventory>();
        var declarations = _story.Current(_edits).Descendants()
            .Where(element => element.Name.LocalName == "media" && A(element, "g").Length > 0)
            .GroupBy(element => A(element, "g"), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.OrdinalIgnoreCase);
        // Round 94: courses saved by older Storyline versions (every sound in the corpus) declare a sound's asset in
        // story.xml as <audio g type bytes> with no checksum. Such a sound is linked only when exactly one of its slide's
        // audio relationships holds a media part of exactly that many bytes, and no other audio part of the slide carries
        // the name Storyline gives the sound's file ("R" + the sound's name).
        var olderDeclarations = _story.Current(_edits).Descendants()
            .Where(element => element.Name.LocalName == "audio" && A(element, "g").Length > 0 && A(element, "type").Length > 0)
            .GroupBy(element => A(element, "g"), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.OrdinalIgnoreCase);
        var mediaByPart = Media.GroupBy(item => item.PartName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        var contentTypes = ClosedContentTypeEvidence(mediaByPart.Keys);
        var evidence = new Dictionary<string, (string Md5, string Sha256)>(StringComparer.Ordinal);
        var unreadable = new HashSet<string>(StringComparer.Ordinal);

        foreach (var slide in Slides)
        {
            try
            {
                var root = GetPart(slide.PartName).Current(_edits).Root;
                if (root == null) continue;
                var owners = new List<(XElement Owner, string LayerId, string LayerName, IReadOnlyList<StoryObject> Models)>();
                owners.Add((root, "", "Base slide", slide.Objects));
                var layers = Child(root, "sldLayerLst")?.Elements()
                    .Where(element => element.Name.LocalName is "sldLayer" or "feedBackLayer").ToArray() ?? [];
                foreach (var layer in layers)
                {
                    var layerId = A(layer, "g");
                    var model = slide.Layers.SingleOrDefault(item => item.Id == layerId);
                    if (model != null) owners.Add((layer, layerId, model.Name, model.Objects));
                }

                var allSourceIds = owners.SelectMany(owner => Child(owner.Owner, "shapeLst")?.Elements() ?? [])
                    .Where(element => element.Name.LocalName != "g")
                    .Select(element => A(element, "g"))
                    .Where(id => id.Length > 0).ToArray();
                var relationships = ClosedMediaRelationships(slide.PartName);

                foreach (var owner in owners)
                {
                    var shapeLists = owner.Owner.Elements().Where(element => element.Name.LocalName == "shapeLst").ToArray();
                    if (shapeLists.Length != 1) continue;
                    var sources = shapeLists[0].Elements().Where(element => element.Name.LocalName != "g").ToArray();
                    if (sources.Count(element => element.Name.LocalName == "sound") > 32) continue;
                    foreach (var item in sources.Select((element, order) => (element, order))
                                 .Where(item => item.element.Name.LocalName == "sound"))
                    {
                        var objectId = A(item.element, "g");
                        var assetId = A(item.element, "assetG");
                        if (!Guid.TryParseExact(objectId, "D", out var objectGuid) || objectGuid == Guid.Empty
                            || !Guid.TryParseExact(assetId, "D", out var assetGuid) || assetGuid == Guid.Empty
                            || A(item.element, "parentG").Length > 0
                            || allSourceIds.Count(id => id.Equals(objectId, StringComparison.OrdinalIgnoreCase)) != 1)
                            continue;
                        XElement declaration; long? declaredBytes = null;
                        if (declarations.TryGetValue(assetId, out var assetDeclarations))
                        {
                            if (assetDeclarations.Length != 1) continue;
                            declaration = assetDeclarations[0];
                        }
                        else if (olderDeclarations.TryGetValue(assetId, out var older) && older.Length == 1
                            && long.TryParse(A(older[0], "bytes"), NumberStyles.None, CultureInfo.InvariantCulture, out var size) && size > 0)
                        {
                            declaration = older[0]; declaredBytes = size;
                        }
                        else continue;

                        var models = owner.Models.Where(model => model.ProjectIdentity == _identity
                            && model.PartName == slide.PartName && model.LayerId == owner.LayerId
                            && !model.IsInherited && model.Id.Equals(objectId, StringComparison.OrdinalIgnoreCase)
                            && model.Kind == "sound").ToArray();
                        if (models.Length != 1) continue;
                        var model = models[0];
                        if (!double.IsFinite(model.StartMs) || model.StartMs < 0 || model.StartMs > 86_400_000
                            || !double.IsFinite(model.DurationMs) || model.DurationMs <= 0 || model.DurationMs > 86_400_000)
                            continue;

                        var checksum = declaration.Descendants().FirstOrDefault(element => element.Name.LocalName == "md5Checksum")?
                            .Elements().FirstOrDefault(element => element.Name.LocalName == "stream")?.Value.Trim() ?? "";
                        if (declaredBytes == null && (checksum.Length != 32 || checksum.Any(character => !Uri.IsHexDigit(character)))) continue;
                        var named = new HashSet<string>(StringComparer.Ordinal);

                        var matches = new List<(string RelationshipId, StoryMedia Media)>();
                        foreach (var relationship in relationships)
                        {
                            if (!mediaByPart.TryGetValue(relationship.Value, out var mediaMatches) || mediaMatches.Length != 1) continue;
                            var media = mediaMatches[0];
                            if (media.Size <= 0 || media.Size > 64 * 1024 * 1024
                                || !AudioExtensions.Contains(Path.GetExtension(media.PartName))) continue;
                            if (Path.GetFileName(media.PartName) == "R" + A(item.element, "name")) named.Add(media.PartName);
                            if (declaredBytes != null && media.Size != declaredBytes) continue;
                            if (!evidence.TryGetValue(media.PartName, out var proof))
                            {
                                if (unreadable.Contains(media.PartName)) continue;
                                var bytes = GetMediaBytes(media.PartName);
                                if (bytes == null) { unreadable.Add(media.PartName); continue; }
                                proof = (Convert.ToHexString(MD5.HashData(bytes)), Convert.ToHexString(SHA256.HashData(bytes)));
                                evidence.Add(media.PartName, proof);
                            }
                            if (declaredBytes == null && !proof.Md5.Equals(checksum, StringComparison.OrdinalIgnoreCase)) continue;
                            matches.Add((relationship.Key, media));
                        }
                        if (matches.Count != 1 || declaredBytes != null && named.Any(part => part != matches[0].Media.PartName)) continue;
                        var match = matches[0];
                        var contentTypeKind = ""; var contentTypeKey = ""; var contentTypeValue = "";
                        if (contentTypes.TryGetValue(match.Media.PartName, out var contentType))
                        {
                            contentTypeKind = contentType.Kind; contentTypeKey = contentType.Key; contentTypeValue = contentType.Value;
                        }
                        result.Add(new StoryAudioInventory(slide.PartName, slide.Id, slide.Name, slide.SceneName,
                            owner.LayerId, owner.LayerName, objectId, model.Name, item.order, model.StartMs, model.DurationMs,
                            assetId, A(declaration, "type"), match.RelationshipId, match.Media.PartName,
                            Path.GetExtension(match.Media.PartName).ToLowerInvariant(), contentTypeKind, contentTypeKey, contentTypeValue, match.Media.Size,
                            evidence[match.Media.PartName].Sha256));
                        if (result.Count > 4096) return Array.Empty<StoryAudioInventory>();
                    }
                }
            }
            catch (Exception error) when (error is InvalidDataException or InvalidOperationException or IOException or NotSupportedException)
            {
                // An ambiguous owner contributes no closed inventory record.
            }
        }

        return result.GroupBy(item => (item.SlidePartName, item.ObjectId), new MediaOwnerComparer())
            .Where(group => group.Count() == 1).Select(group => group.Single()).ToList().AsReadOnly();
    }

    /// <summary>
    /// Returns detached ownership evidence only for direct video objects with
    /// independently mapped primary media and poster resources. Capture and
    /// subframe structures such as actSubFrm remain outside this contract.
    /// </summary>
    public IReadOnlyList<StoryVideoInventory> GetVideoInventory()
    {
        var result = new List<StoryVideoInventory>();
        var mediaByPart = Media.GroupBy(item => item.PartName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        var contentTypes = ClosedContentTypeEvidence(mediaByPart.Keys);
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        var unreadable = new HashSet<string>(StringComparer.Ordinal);

        string? HashFor(StoryMedia media)
        {
            if (hashes.TryGetValue(media.PartName, out var hash)) return hash;
            if (unreadable.Contains(media.PartName)) return null;
            var bytes = GetMediaBytes(media.PartName);
            if (bytes == null) { unreadable.Add(media.PartName); return null; }
            hash = Convert.ToHexString(SHA256.HashData(bytes));
            hashes.Add(media.PartName, hash);
            return hash;
        }

        foreach (var slide in Slides)
        {
            try
            {
                var root = GetPart(slide.PartName).Current(_edits).Root;
                if (root == null) continue;
                var owners = new List<(XElement Owner, string LayerId, string LayerName, IReadOnlyList<StoryObject> Models)>
                    { (root, "", "Base slide", slide.Objects) };
                foreach (var layer in Child(root, "sldLayerLst")?.Elements()
                             .Where(element => element.Name.LocalName is "sldLayer" or "feedBackLayer") ?? [])
                {
                    var layerId = A(layer, "g");
                    var model = slide.Layers.SingleOrDefault(item => item.Id == layerId);
                    if (model != null) owners.Add((layer, layerId, model.Name, model.Objects));
                }
                var allSourceIds = owners.SelectMany(owner => Child(owner.Owner, "shapeLst")?.Elements() ?? [])
                    .Where(element => element.Name.LocalName != "g").Select(element => A(element, "g"))
                    .Where(id => id.Length > 0).ToArray();
                var relationships = ClosedMediaRelationships(slide.PartName);

                (string RelationshipId, StoryMedia Media)? Match(string assetId, bool poster)
                {
                    var stem = ImageResourceStem(assetId);
                    if (stem == null) return null;
                    var matches = new List<(string RelationshipId, StoryMedia Media)>();
                    foreach (var relationship in relationships)
                    {
                        if (!mediaByPart.TryGetValue(relationship.Value, out var mediaMatches) || mediaMatches.Length != 1) continue;
                        var media = mediaMatches[0];
                        var extension = Path.GetExtension(media.PartName);
                        if (media.Size <= 0 || media.Size > 64 * 1024 * 1024
                            || Path.GetFileNameWithoutExtension(media.PartName) != stem
                            || (poster ? !IsImage(media.PartName) : !VideoExtensions.Contains(extension))) continue;
                        if (HashFor(media) == null) continue;
                        matches.Add((relationship.Key, media));
                    }
                    return matches.Count == 1 ? matches[0] : null;
                }

                foreach (var owner in owners)
                {
                    var shapeLists = owner.Owner.Elements().Where(element => element.Name.LocalName == "shapeLst").ToArray();
                    if (shapeLists.Length != 1) continue;
                    var sources = shapeLists[0].Elements().Where(element => element.Name.LocalName != "g").ToArray();
                    if (sources.Count(element => element.Name.LocalName == "video") > 16) continue;
                    foreach (var item in sources.Select((element, order) => (element, order))
                                 .Where(item => item.element.Name.LocalName == "video"))
                    {
                        var objectId = A(item.element, "g");
                        var assetId = A(item.element, "assetG");
                        var posterId = A(item.element, "thumbG");
                        if (!Guid.TryParseExact(objectId, "D", out var objectGuid) || objectGuid == Guid.Empty
                            || !Guid.TryParseExact(assetId, "D", out var assetGuid) || assetGuid == Guid.Empty
                            || !Guid.TryParseExact(posterId, "D", out var posterGuid) || posterGuid == Guid.Empty
                            || assetId.Equals(posterId, StringComparison.OrdinalIgnoreCase)
                            || A(item.element, "parentG").Length > 0
                            || allSourceIds.Count(id => id.Equals(objectId, StringComparison.OrdinalIgnoreCase)) != 1)
                            continue;
                        var models = owner.Models.Where(model => model.ProjectIdentity == _identity
                            && model.PartName == slide.PartName && model.LayerId == owner.LayerId
                            && !model.IsInherited && model.Id.Equals(objectId, StringComparison.OrdinalIgnoreCase)
                            && model.Kind == "video").ToArray();
                        if (models.Length != 1) continue;
                        var model = models[0];
                        if (!double.IsFinite(model.StartMs) || model.StartMs < 0 || model.StartMs > 86_400_000
                            || !double.IsFinite(model.DurationMs) || model.DurationMs <= 0 || model.DurationMs > 86_400_000)
                            continue;
                        var primary = Match(assetId, false); var poster = Match(posterId, true);
                        if (primary == null || poster == null) continue;
                        var primaryHash = HashFor(primary.Value.Media); var posterHash = HashFor(poster.Value.Media);
                        if (primaryHash == null || posterHash == null) continue;
                        var contentTypeKind = ""; var contentTypeKey = ""; var contentTypeValue = "";
                        if (contentTypes.TryGetValue(primary.Value.Media.PartName, out var contentType))
                        {
                            contentTypeKind = contentType.Kind; contentTypeKey = contentType.Key; contentTypeValue = contentType.Value;
                        }
                        result.Add(new StoryVideoInventory(slide.PartName, slide.Id, slide.Name, slide.SceneName,
                            owner.LayerId, owner.LayerName, objectId, model.Name, item.order, model.StartMs, model.DurationMs,
                            assetId, primary.Value.RelationshipId, primary.Value.Media.PartName,
                            Path.GetExtension(primary.Value.Media.PartName).ToLowerInvariant(), contentTypeKind, contentTypeKey, contentTypeValue, primary.Value.Media.Size, primaryHash,
                            posterId, poster.Value.RelationshipId, poster.Value.Media.PartName, poster.Value.Media.Size, posterHash,
                            A(item.element, "play"), A(item.element, "showCtrls"), A(item.element, "loop"),
                            A(item.element, "vidDispMode"), A(item.element, "vidSrcType")));
                        if (result.Count > 2048) return Array.Empty<StoryVideoInventory>();
                    }
                }
            }
            catch (Exception error) when (error is InvalidDataException or InvalidOperationException or IOException or NotSupportedException)
            {
                // An ambiguous owner contributes no closed inventory record.
            }
        }

        return result.GroupBy(item => (item.SlidePartName, item.ObjectId), new MediaOwnerComparer())
            .Where(group => group.Count() == 1).Select(group => group.Single()).ToList().AsReadOnly();
    }

    private IReadOnlyDictionary<string, string> ClosedMediaRelationships(string partName)
    {
        var slash = partName.LastIndexOf('/');
        var folder = slash < 0 ? "" : partName[..(slash + 1)];
        var leaf = partName[(slash + 1)..];
        var relName = folder + "_rels/" + leaf + ".rels";
        if (!_entrySizes.ContainsKey(relName)) return new Dictionary<string, string>();
        var mapped = Relationships(partName);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var relationship in GetPart(relName).Current(_edits).Root?.Elements() ?? [])
        {
            var type = A(relationship, "Type");
            var id = A(relationship, "Id");
            if (A(relationship, "TargetMode").Equals("External", StringComparison.OrdinalIgnoreCase)
                || id.Length == 0 || type is not ("media" or "http://schemas.openxmlformats.org/officeDocument/2006/relationships/media")
                || !mapped.TryGetValue(id, out var target)) continue;
            result.TryAdd(id, target);
        }
        return result;
    }

    private sealed class MediaOwnerComparer : IEqualityComparer<(string SlidePartName, string ObjectId)>
    {
        public bool Equals((string SlidePartName, string ObjectId) left, (string SlidePartName, string ObjectId) right) =>
            left.SlidePartName.Equals(right.SlidePartName, StringComparison.Ordinal)
            && left.ObjectId.Equals(right.ObjectId, StringComparison.OrdinalIgnoreCase);
        public int GetHashCode((string SlidePartName, string ObjectId) value) =>
            HashCode.Combine(StringComparer.Ordinal.GetHashCode(value.SlidePartName), StringComparer.OrdinalIgnoreCase.GetHashCode(value.ObjectId));
    }
}
