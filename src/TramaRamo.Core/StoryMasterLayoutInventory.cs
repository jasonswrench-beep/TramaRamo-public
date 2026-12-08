using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed record StoryMasterLayoutSlideUse(
    string SlidePartName,
    string SlideId,
    string SlideName,
    string SceneName,
    int SlideIndex);

/// <summary>Exact read-only ownership evidence from story theme through master to layout.</summary>
public sealed record StoryMasterLayoutInventory(
    string ThemeRelationshipId,
    string ThemePartName,
    string ThemeName,
    string MasterRelationshipId,
    string MasterPartName,
    string MasterName,
    string MasterRole,
    string LayoutRelationshipId,
    string LayoutPartName,
    string LayoutObjectId,
    string LayoutId,
    string LayoutName,
    string LayoutRole,
    IReadOnlyList<StoryMasterLayoutSlideUse> DirectSlideUses);

public sealed partial class StoryProject
{
    /// <summary>
    /// Inventories only unambiguous internal theme/master/layout ownership and
    /// direct base-slide layoutG use. No theme, master, layout, placeholder,
    /// background or slide source is changed.
    /// </summary>
    public IReadOnlyList<StoryMasterLayoutInventory> GetMasterLayoutInventory()
    {
        try
        {
            const int maxThemes = 64, maxMasters = 256, maxLayouts = 2048, maxUses = 16384;
            if (!_entrySizes.ContainsKey("story/_rels/story.xml.rels")) return Array.Empty<StoryMasterLayoutInventory>();
            var storyRelationships = ClosedRelationships("story/_rels/story.xml.rels");
            if (storyRelationships == null) return Array.Empty<StoryMasterLayoutInventory>();
            var themeLinks = storyRelationships.Where(link => link.Type == "theme" && link.Mode is "" or "Internal").ToArray();
            if (themeLinks.Length is < 1 or > maxThemes) return Array.Empty<StoryMasterLayoutInventory>();

            var layoutParts = _entrySizes.Keys.Where(name => name.StartsWith("story/slideLayouts/", StringComparison.Ordinal)
                    && name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !name.Contains("/_rels/", StringComparison.Ordinal))
                .Take(maxLayouts + 1).ToArray();
            if (layoutParts.Length > maxLayouts) return Array.Empty<StoryMasterLayoutInventory>();
            var layouts = new Dictionary<string, (string Part, XElement Root)>(StringComparer.OrdinalIgnoreCase);
            var ambiguousLayoutIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in layoutParts)
            {
                var root = GetPart(part).Current(_edits).Root;
                var id = A(root, "internalG");
                if (root?.Name.LocalName != "layout" || !Guid.TryParseExact(id, "D", out var guid) || guid == Guid.Empty) continue;
                if (!layouts.TryAdd(id, (part, root))) ambiguousLayoutIds.Add(id);
            }
            foreach (var id in ambiguousLayoutIds) layouts.Remove(id);

            var masterCandidates = new List<(string ThemeRel, string ThemePart, string ThemeName, string MasterRel, string MasterPart)>();
            foreach (var themeLink in themeLinks)
            {
                var themePart = RelationshipTarget("story/story.xml", themeLink.Target);
                if (!themePart.StartsWith("story/theme/", StringComparison.Ordinal) || !_entrySizes.ContainsKey(themePart)) continue;
                var theme = GetPart(themePart).Current(_edits).Root;
                var list = Child(theme, "mstrIdLst");
                var relationshipPart = RelationshipPartFor(themePart);
                var links = relationshipPart != null ? ClosedRelationships(relationshipPart) : null;
                if (theme?.Name.LocalName != "theme" || list == null || links == null || list.Elements().Count() > maxMasters) continue;
                foreach (var reference in list.Elements())
                {
                    if (reference.Name.LocalName != "sldId") continue;
                    var relationshipId = reference.Value.Trim();
                    var matches = links.Where(link => link.Id == relationshipId && link.Type == "slideMaster"
                        && link.Mode is "" or "Internal").ToArray();
                    if (matches.Length != 1) continue;
                    var masterPart = RelationshipTarget(themePart, matches[0].Target);
                    if (!masterPart.StartsWith("story/slideMasters/", StringComparison.Ordinal) || !_entrySizes.ContainsKey(masterPart)) continue;
                    masterCandidates.Add((themeLink.Id, themePart, A(theme, "name"), relationshipId, masterPart));
                    if (masterCandidates.Count > maxMasters) return Array.Empty<StoryMasterLayoutInventory>();
                }
            }

            var uniqueMasters = masterCandidates.GroupBy(candidate => candidate.MasterPart, StringComparer.Ordinal)
                .Where(group => group.Count() == 1).Select(group => group.Single()).ToArray();
            var result = new List<StoryMasterLayoutInventory>(); var totalUses = 0;
            foreach (var candidate in uniqueMasters)
            {
                var master = GetPart(candidate.MasterPart).Current(_edits).Root;
                var relationshipPart = RelationshipPartFor(candidate.MasterPart);
                var links = relationshipPart != null ? ClosedRelationships(relationshipPart) : null;
                if (master?.Name.LocalName != "master" || links == null) continue;
                foreach (var link in links.Where(link => link.Type == "slideLayout" && link.Mode is "" or "Internal"))
                {
                    var layoutPart = RelationshipTarget(candidate.MasterPart, link.Target);
                    var owned = layouts.Where(item => item.Value.Part == layoutPart).ToArray();
                    if (owned.Length != 1) continue;
                    var layoutId = owned[0].Key; var layout = owned[0].Value.Root;
                    var uses = new List<StoryMasterLayoutSlideUse>();
                    foreach (var slide in Slides)
                    {
                        var root = GetPart(slide.PartName).Current(_edits).Root;
                        if (A(root, "layoutG").Equals(layoutId, StringComparison.OrdinalIgnoreCase))
                            uses.Add(new StoryMasterLayoutSlideUse(slide.PartName, slide.Id, slide.Name, slide.SceneName, slide.Index));
                    }
                    totalUses = checked(totalUses + uses.Count);
                    if (totalUses > maxUses || result.Count >= maxLayouts) return Array.Empty<StoryMasterLayoutInventory>();
                    result.Add(new StoryMasterLayoutInventory(candidate.ThemeRel, candidate.ThemePart, candidate.ThemeName,
                        candidate.MasterRel, candidate.MasterPart, A(master, "name"), A(master, "role"), link.Id,
                        layoutPart, A(layout, "g"), layoutId, A(layout, "name"), A(layout, "role"), uses.AsReadOnly()));
                }
            }
            return result.OrderBy(item => item.ThemePartName, StringComparer.Ordinal)
                .ThenBy(item => item.MasterPartName, StringComparer.Ordinal)
                .ThenBy(item => item.LayoutPartName, StringComparer.Ordinal).ToList().AsReadOnly();
        }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException
                   or IOException or NotSupportedException or System.Xml.XmlException or UriFormatException or OverflowException)
        {
            return Array.Empty<StoryMasterLayoutInventory>();
        }
    }

    private sealed record ClosedRelationship(string Id, string Type, string Target, string Mode);

    private ClosedRelationship[]? ClosedRelationships(string relationshipPart)
    {
        if (!_entrySizes.TryGetValue(relationshipPart, out var size) || size <= 0 || size > 4 * 1024 * 1024) return null;
        var root = GetPart(relationshipPart).Current(_edits).Root;
        if (root?.Name != XName.Get("Relationships", PackageRelationshipsNamespace)) return null;
        var result = new List<ClosedRelationship>(); var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in root.Elements())
        {
            if (element.Name.LocalName != "Relationship") return null;
            var id = A(element, "Id"); var type = A(element, "Type"); var target = A(element, "Target"); var mode = A(element, "TargetMode");
            if (id.Length == 0 || type.Length == 0 || target.Length == 0 || mode is not ("" or "Internal" or "External") || !ids.Add(id)) return null;
            result.Add(new ClosedRelationship(id, type, target, mode));
            if (result.Count > 4096) return null;
        }
        return result.ToArray();
    }

    private string? RelationshipPartFor(string ownerPart)
    {
        var slash = ownerPart.LastIndexOf('/');
        if (slash < 0) return null;
        var part = ownerPart[..(slash + 1)] + "_rels/" + ownerPart[(slash + 1)..] + ".rels";
        return _entrySizes.ContainsKey(part) ? part : null;
    }
}
