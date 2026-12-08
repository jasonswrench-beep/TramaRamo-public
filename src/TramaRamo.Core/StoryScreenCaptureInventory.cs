using System.Security.Cryptography;
using System.Xml.Linq;

namespace TramaRamo.Core;

/// <summary>
/// Exact package evidence for one direct static screen-capture frame and its
/// immediately following capture subframe. This is not a recording/playback
/// model and deliberately excludes cursor, action and interaction semantics.
/// </summary>
public sealed record StoryScreenCaptureFrameInventory(
    string SlidePartName,
    string SlideId,
    string SlideName,
    string SceneName,
    string LayerId,
    string LayerName,
    string BackgroundObjectId,
    string BackgroundObjectName,
    int BackgroundSourceOrder,
    string SubframeObjectId,
    string SubframeObjectName,
    int SubframeSourceOrder,
    string SharedPosterAssetId,
    string RelationshipId,
    string PosterPartName,
    string PosterExtension,
    string ContentTypeSourceKind,
    string ContentTypeSourceKey,
    string ContentTypeSourceValue,
    long PosterSize,
    string PosterSha256);

/// <summary>
/// Exact package evidence for one direct recMouse image resource. No cursor
/// path, click, timing or recording/frame association is interpreted.
/// </summary>
public sealed record StoryScreenCaptureMouseInventory(
    string SlidePartName,
    string SlideId,
    string SlideName,
    string SceneName,
    string LayerId,
    string LayerName,
    string ObjectId,
    string ObjectName,
    int SourceOrder,
    string AssetId,
    string RelationshipId,
    string MediaPartName,
    string MediaExtension,
    string ContentTypeSourceKind,
    string ContentTypeSourceKey,
    string ContentTypeSourceValue,
    long MediaSize,
    string Sha256);

public sealed partial class StoryProject
{
    /// <summary>
    /// Returns only a closed, direct backPic/actSubFrm pair whose shared image
    /// resource is proven by one owning-slide internal media relationship.
    /// It does not infer a raw recording, playback mode, frame timing, cursor
    /// movement, click action, caption, trigger or editable recording session.
    /// </summary>
    public IReadOnlyList<StoryScreenCaptureFrameInventory> GetScreenCaptureFrameInventory()
    {
        var result = new List<StoryScreenCaptureFrameInventory>();
        var mediaByPart = Media.GroupBy(item => item.PartName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        var contentTypes = ClosedContentTypeEvidence(mediaByPart.Keys);
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);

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

                foreach (var owner in owners)
                {
                    var shapeLists = owner.Owner.Elements().Where(element => element.Name.LocalName == "shapeLst").ToArray();
                    if (shapeLists.Length != 1) continue;
                    var sources = shapeLists[0].Elements().Where(element => element.Name.LocalName != "g").ToArray();
                    if (sources.Count(element => element.Name.LocalName is "backPic" or "actSubFrm") > 64) continue;

                    for (var order = 0; order + 1 < sources.Length; order++)
                    {
                        var background = sources[order]; var subframe = sources[order + 1];
                        if (background.Name.LocalName != "backPic" || subframe.Name.LocalName != "actSubFrm") continue;
                        var backgroundId = A(background, "g"); var subframeId = A(subframe, "g");
                        var assetId = A(background, "assetG");
                        if (!Guid.TryParseExact(backgroundId, "D", out var backgroundGuid) || backgroundGuid == Guid.Empty
                            || !Guid.TryParseExact(subframeId, "D", out var subframeGuid) || subframeGuid == Guid.Empty
                            || backgroundId.Equals(subframeId, StringComparison.OrdinalIgnoreCase)
                            || !Guid.TryParseExact(assetId, "D", out var assetGuid) || assetGuid == Guid.Empty
                            || !A(subframe, "thumbG").Equals(assetId, StringComparison.OrdinalIgnoreCase)
                            || A(background, "parentG").Length > 0 || A(subframe, "parentG").Length > 0
                            || allSourceIds.Count(id => id.Equals(backgroundId, StringComparison.OrdinalIgnoreCase)) != 1
                            || allSourceIds.Count(id => id.Equals(subframeId, StringComparison.OrdinalIgnoreCase)) != 1)
                            continue;

                        var backgroundModels = owner.Models.Where(model => model.ProjectIdentity == _identity
                            && model.PartName == slide.PartName && model.LayerId == owner.LayerId && !model.IsInherited
                            && model.Id.Equals(backgroundId, StringComparison.OrdinalIgnoreCase) && model.Kind == "backPic").ToArray();
                        var subframeModels = owner.Models.Where(model => model.ProjectIdentity == _identity
                            && model.PartName == slide.PartName && model.LayerId == owner.LayerId && !model.IsInherited
                            && model.Id.Equals(subframeId, StringComparison.OrdinalIgnoreCase) && model.Kind == "actSubFrm").ToArray();
                        if (backgroundModels.Length != 1 || subframeModels.Length != 1) continue;

                        var stem = ImageResourceStem(assetId);
                        if (stem == null) continue;
                        var matches = new List<(string RelationshipId, StoryMedia Media)>();
                        foreach (var relationship in relationships)
                        {
                            if (!mediaByPart.TryGetValue(relationship.Value, out var mediaMatches) || mediaMatches.Length != 1) continue;
                            var media = mediaMatches[0];
                            if (media.Size <= 0 || media.Size > 64 * 1024 * 1024 || !IsImage(media.PartName)
                                || Path.GetFileNameWithoutExtension(media.PartName) != stem) continue;
                            if (!hashes.TryGetValue(media.PartName, out var hash))
                            {
                                var bytes = GetMediaBytes(media.PartName);
                                if (bytes == null || bytes.LongLength != media.Size) continue;
                                hash = Convert.ToHexString(SHA256.HashData(bytes));
                                hashes.Add(media.PartName, hash);
                            }
                            matches.Add((relationship.Key, media));
                        }
                        if (matches.Count != 1) continue;
                        var match = matches[0];
                        var typeKind = ""; var typeKey = ""; var typeValue = "";
                        if (contentTypes.TryGetValue(match.Media.PartName, out var type))
                        {
                            typeKind = type.Kind; typeKey = type.Key; typeValue = type.Value;
                        }
                        result.Add(new StoryScreenCaptureFrameInventory(slide.PartName, slide.Id, slide.Name,
                            slide.SceneName, owner.LayerId, owner.LayerName, backgroundId, backgroundModels[0].Name,
                            order, subframeId, subframeModels[0].Name, order + 1, assetId, match.RelationshipId,
                            match.Media.PartName, Path.GetExtension(match.Media.PartName).ToLowerInvariant(),
                            typeKind, typeKey, typeValue, match.Media.Size, hashes[match.Media.PartName]));
                        if (result.Count > 4096) return Array.Empty<StoryScreenCaptureFrameInventory>();
                    }
                }
            }
            catch (Exception error) when (error is InvalidDataException or InvalidOperationException
                       or IOException or NotSupportedException)
            {
                // Ambiguous ownership contributes no closed evidence record.
            }
        }

        return result.GroupBy(item => (item.SlidePartName, item.BackgroundObjectId, item.SubframeObjectId))
            .Where(group => group.Count() == 1).Select(group => group.Single()).ToList().AsReadOnly();
    }

    /// <summary>
    /// Returns closed resource evidence for unique direct recMouse objects.
    /// It deliberately does not associate them with a recording or frame and
    /// does not interpret cursor movement, click, timing or playback behavior.
    /// </summary>
    public IReadOnlyList<StoryScreenCaptureMouseInventory> GetScreenCaptureMouseInventory()
    {
        var result = new List<StoryScreenCaptureMouseInventory>();
        var mediaByPart = Media.GroupBy(item => item.PartName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        var contentTypes = ClosedContentTypeEvidence(mediaByPart.Keys);
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);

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

                foreach (var owner in owners)
                {
                    var shapeLists = owner.Owner.Elements().Where(element => element.Name.LocalName == "shapeLst").ToArray();
                    if (shapeLists.Length != 1) continue;
                    var sources = shapeLists[0].Elements().Where(element => element.Name.LocalName != "g").ToArray();
                    if (sources.Count(element => element.Name.LocalName == "recMouse") > 64) continue;
                    foreach (var item in sources.Select((element, order) => (element, order))
                                 .Where(item => item.element.Name.LocalName == "recMouse"))
                    {
                        var objectId = A(item.element, "g"); var assetId = A(item.element, "assetG");
                        if (!Guid.TryParseExact(objectId, "D", out var objectGuid) || objectGuid == Guid.Empty
                            || !Guid.TryParseExact(assetId, "D", out var assetGuid) || assetGuid == Guid.Empty
                            || A(item.element, "parentG").Length > 0
                            || allSourceIds.Count(id => id.Equals(objectId, StringComparison.OrdinalIgnoreCase)) != 1)
                            continue;
                        var models = owner.Models.Where(model => model.ProjectIdentity == _identity
                            && model.PartName == slide.PartName && model.LayerId == owner.LayerId && !model.IsInherited
                            && model.Id.Equals(objectId, StringComparison.OrdinalIgnoreCase) && model.Kind == "recMouse").ToArray();
                        if (models.Length != 1) continue;
                        var stem = ImageResourceStem(assetId);
                        if (stem == null) continue;

                        var matches = new List<(string RelationshipId, StoryMedia Media, string Hash)>();
                        foreach (var relationship in relationships)
                        {
                            if (!mediaByPart.TryGetValue(relationship.Value, out var mediaMatches) || mediaMatches.Length != 1) continue;
                            var media = mediaMatches[0];
                            if (media.Size <= 0 || media.Size > 16 * 1024 * 1024 || !IsImage(media.PartName)
                                || Path.GetFileNameWithoutExtension(media.PartName) != stem) continue;
                            if (!hashes.TryGetValue(media.PartName, out var hash))
                            {
                                var bytes = GetMediaBytes(media.PartName);
                                if (bytes == null || bytes.LongLength != media.Size) continue;
                                hash = Convert.ToHexString(SHA256.HashData(bytes));
                                hashes.Add(media.PartName, hash);
                            }
                            matches.Add((relationship.Key, media, hash));
                        }
                        if (matches.Count != 1) continue;
                        var match = matches[0];
                        var typeKind = ""; var typeKey = ""; var typeValue = "";
                        if (contentTypes.TryGetValue(match.Media.PartName, out var type))
                        {
                            typeKind = type.Kind; typeKey = type.Key; typeValue = type.Value;
                        }
                        result.Add(new StoryScreenCaptureMouseInventory(slide.PartName, slide.Id, slide.Name,
                            slide.SceneName, owner.LayerId, owner.LayerName, objectId, models[0].Name, item.order,
                            assetId, match.RelationshipId, match.Media.PartName,
                            Path.GetExtension(match.Media.PartName).ToLowerInvariant(), typeKind, typeKey, typeValue,
                            match.Media.Size, match.Hash));
                        if (result.Count > 4096) return Array.Empty<StoryScreenCaptureMouseInventory>();
                    }
                }
            }
            catch (Exception error) when (error is InvalidDataException or InvalidOperationException
                       or IOException or NotSupportedException)
            {
                // Ambiguous ownership contributes no closed evidence record.
            }
        }

        return result.GroupBy(item => (item.SlidePartName, item.ObjectId))
            .Where(group => group.Count() == 1).Select(group => group.Single()).ToList().AsReadOnly();
    }
}
