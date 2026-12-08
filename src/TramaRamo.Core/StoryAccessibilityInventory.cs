using System.Xml.Linq;

namespace TramaRamo.Core;

public enum StoryAccessibilityInclusion
{
    Included,
    Excluded,
    Unspecified
}

public sealed record StoryAccessibilityInventory(
    string SlidePartName,
    string SlideId,
    string SlideName,
    string SceneName,
    string LayerId,
    string LayerName,
    string ObjectId,
    string ObjectName,
    string ObjectKind,
    int SourceOrder,
    string AccessibilitySourceValue,
    StoryAccessibilityInclusion Inclusion,
    bool HasMappedText,
    string MappedText,
    bool HasMappedImage,
    string? MappedImagePartName);

public sealed partial class StoryProject
{
    /// <summary>
    /// Audits only the exact source accessibility-inclusion flag on unique
    /// direct objects. It does not infer alt text or reading/focus order.
    /// </summary>
    public IReadOnlyList<StoryAccessibilityInventory> GetAccessibilityInventory()
    {
        var result = new List<StoryAccessibilityInventory>();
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

                foreach (var owner in owners)
                {
                    var shapeLists = owner.Owner.Elements().Where(element => element.Name.LocalName == "shapeLst").ToArray();
                    if (shapeLists.Length != 1) continue;
                    var sources = shapeLists[0].Elements().Where(element => element.Name.LocalName != "g").ToArray();
                    if (sources.Length > 512) continue;
                    foreach (var item in sources.Select((element, order) => (element, order)))
                    {
                        var objectId = A(item.element, "g");
                        var accessibility = A(item.element, "acc");
                        if (!Guid.TryParseExact(objectId, "D", out var objectGuid) || objectGuid == Guid.Empty
                            || A(item.element, "parentG").Length > 0
                            || allSourceIds.Count(id => id.Equals(objectId, StringComparison.OrdinalIgnoreCase)) != 1
                            || accessibility is not ("" or "true" or "false")) continue;
                        var models = owner.Models.Where(model => model.ProjectIdentity == _identity
                            && model.PartName == slide.PartName && model.LayerId == owner.LayerId
                            && !model.IsInherited && model.Id.Equals(objectId, StringComparison.OrdinalIgnoreCase)
                            && model.Kind == item.element.Name.LocalName).ToArray();
                        if (models.Length != 1) continue;
                        var model = models[0];
                        var inclusion = accessibility switch
                        {
                            "true" => StoryAccessibilityInclusion.Included,
                            "false" => StoryAccessibilityInclusion.Excluded,
                            _ => StoryAccessibilityInclusion.Unspecified
                        };
                        result.Add(new StoryAccessibilityInventory(slide.PartName, slide.Id, slide.Name, slide.SceneName,
                            owner.LayerId, owner.LayerName, objectId, A(item.element, "name"), item.element.Name.LocalName,
                            item.order, accessibility, inclusion, model.Text.Length > 0, model.Text,
                            model.ImagePartName != null, model.ImagePartName));
                        if (result.Count > 4096) return Array.Empty<StoryAccessibilityInventory>();
                    }
                }
            }
            catch (Exception error) when (error is InvalidDataException or InvalidOperationException or IOException or NotSupportedException)
            {
                // An ambiguous owner contributes no closed inventory record.
            }
        }
        return result.GroupBy(item => (item.SlidePartName, item.ObjectId), new AccessibilityOwnerComparer())
            .Where(group => group.Count() == 1).Select(group => group.Single()).ToList().AsReadOnly();
    }

    private sealed class AccessibilityOwnerComparer : IEqualityComparer<(string SlidePartName, string ObjectId)>
    {
        public bool Equals((string SlidePartName, string ObjectId) left, (string SlidePartName, string ObjectId) right) =>
            left.SlidePartName.Equals(right.SlidePartName, StringComparison.Ordinal)
            && left.ObjectId.Equals(right.ObjectId, StringComparison.OrdinalIgnoreCase);
        public int GetHashCode((string SlidePartName, string ObjectId) value) =>
            HashCode.Combine(StringComparer.Ordinal.GetHashCode(value.SlidePartName), StringComparer.OrdinalIgnoreCase.GetHashCode(value.ObjectId));
    }
}
