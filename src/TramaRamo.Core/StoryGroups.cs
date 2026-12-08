using System.Globalization;
using System.Xml.Linq;

namespace TramaRamo.Core;

/// <summary>An existing top-level source group. Members remain ordinary slide objects.</summary>
public sealed class StoryGroup
{
    public string Id { get; internal set; } = "";
    public string Name { get; internal set; } = "";
    public string PartName { get; internal set; } = "";
    public string LayerId { get; internal set; } = "";
    public double X { get; internal set; }
    public double Y { get; internal set; }
    public double Width { get; internal set; }
    public double Height { get; internal set; }
    public IReadOnlyList<string> MemberIds { get; internal set; } = [];
    public bool CanMove { get; internal set; }
    public string UnsupportedReason { get; internal set; } = "";
    internal Guid ProjectIdentity { get; set; }
    internal IReadOnlyList<int> GeometryIndices { get; set; } = [];
    public override string ToString() => Name;
}

public sealed partial class StoryProject
{
    private IReadOnlyList<StoryGroup> ReadGroups(PartDocument part, XElement owner, string layerId, IReadOnlyList<StoryObject> objects)
    {
        var shapes = Child(owner, "shapeLst");
        if (shapes == null) return [];
        var nodes = shapes.Elements().ToArray();
        // Security review T-L2: models by element index once, instead of a scan of every object for every group member.
        var objectsByElement = objects.GroupBy(o => o.ElementIndex).ToDictionary(g => g.Key, g => g.ToArray());
        var declared = nodes.Where(n => A(n, "g").Length > 0).GroupBy(n => A(n, "g"), StringComparer.OrdinalIgnoreCase).ToArray();
        var byId = declared.ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        var incoming = nodes.SelectMany(n => (Child(n, "childLst")?.Elements().Where(c => c.Name.LocalName == "g") ?? [])
            .Select(c => (Id: c.Value.Trim(), Owner: n))).GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Owner).ToArray(), StringComparer.OrdinalIgnoreCase);
        var result = new List<StoryGroup>();
        foreach (var root in nodes.Where(n => n.Name.LocalName == "group" && A(n, "parentG").Length == 0))
        {
            var loc = Child(root, "loc");
            var group = new StoryGroup { Id = A(root, "g"), Name = A(root, "name", "Group").Trim(), PartName = part.Name, LayerId = layerId, ProjectIdentity = _identity,
                X = Number(loc, "l", 0), Y = Number(loc, "t", 0), Width = Number(loc, "r", 0) - Number(loc, "l", 0), Height = Number(loc, "b", 0) - Number(loc, "t", 0) };
            var geometry = new List<int>(); var members = new List<string>(); var visited = new HashSet<XElement>();
            try
            {
                if (group.Id.Length == 0 || incoming.ContainsKey(group.Id)) throw new NotSupportedException("The group's top-level ownership is ambiguous.");
                Visit(root, null, 0);
                if (members.Count == 0) throw new NotSupportedException("The group has no mapped visual members.");
                group.MemberIds = members; group.GeometryIndices = geometry; group.CanMove = true;
            }
            catch (NotSupportedException error) { group.UnsupportedReason = error.Message; }
            result.Add(group);

            void Visit(XElement node, XElement? parent, int depth)
            {
                var id = A(node, "g");
                if (depth > 32 || !visited.Add(node) || visited.Count > 10000) throw new NotSupportedException("The group has cyclic, repeated or excessive ownership.");
                if (id.Length == 0 || !byId.TryGetValue(id, out var matches) || matches.Length != 1) throw new NotSupportedException("A group member has an ambiguous identity.");
                var location = Child(node, "loc");
                _ = GeometryFlags(node);
                if (new[] { "l", "t", "r", "b" }.Any(k => !double.IsFinite(Number(location, k, double.NaN)))) throw new NotSupportedException("A group member has incomplete geometry.");
                if (parent != null)
                {
                    var p = Child(parent, "loc");
                    if (Math.Min(Number(location, "l", 0), Number(location, "r", 0)) < Number(p, "l", 0) - .01 || Math.Max(Number(location, "l", 0), Number(location, "r", 0)) > Number(p, "r", 0) + .01 ||
                        Math.Min(Number(location, "t", 0), Number(location, "b", 0)) < Number(p, "t", 0) - .01 || Math.Max(Number(location, "t", 0), Number(location, "b", 0)) > Number(p, "b", 0) + .01)
                        throw new NotSupportedException("The group does not establish supported slide-coordinate member bounds.");
                }
                geometry.Add(part.CurrentIndex(location!));
                if (node.Name.LocalName != "group")
                {
                    var model = objectsByElement.TryGetValue(part.CurrentIndex(node), out var found) && found.Length == 1 ? found[0] : null;
                    if (model == null || model.IsInherited || model.IsVisualContainer || Child(node, "childLst")?.HasElements == true ||
                        node.Name.LocalName is not ("shape" or "textBox" or "btn" or "pic" or "picture" or "image" or "line" or "freeform" or "freeForm" or "oval" or "ellipse" or "radio" or "checkBox" or "checkbox" or "check" or
                            "rect" or "roundRect" or "triangle" or "trapezoid" or "cloudCallout" or "moon" or "blockArc" or "roundRectCallout" or "ovalCallout" or "importedVector" or "textEntry" or "feedbackTextBox" or "feedBackBtn"))
                        throw new NotSupportedException("A group member has unmapped composite or visual ownership.");
                    members.Add(model.Id); return;
                }
                if (Number(location, "r", 0) <= Number(location, "l", 0) || Number(location, "b", 0) <= Number(location, "t", 0) ||
                    Number(node, "rot", -1) is not (0 or -1) || Child(node, "stateLst")?.HasElements == true || Child(node, "shapeLst")?.HasElements == true)
                    throw new NotSupportedException("Mirrored, rotated, stateful or embedded group transforms are not mapped yet.");
                var children = Child(node, "childLst")?.Elements().ToArray() ?? [];
                if (children.Length == 0 || children.Any(c => c.Name.LocalName != "g") || children.Select(c => c.Value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != children.Length)
                    throw new NotSupportedException("The group needs unique explicit child references.");
                var ids = children.Select(c => c.Value.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (!nodes.Where(n => A(n, "parentG").Equals(id, StringComparison.OrdinalIgnoreCase)).Select(n => A(n, "g")).ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(ids))
                    throw new NotSupportedException("The group's child references and parent ownership disagree.");
                foreach (var child in children)
                {
                    var childId = child.Value.Trim();
                    if (!byId.TryGetValue(childId, out var candidates) || candidates.Length != 1 || !incoming.TryGetValue(childId, out var owners) || owners.Length != 1 || !ReferenceEquals(owners[0], node))
                        throw new NotSupportedException("A group member is missing or belongs to multiple containers.");
                    Visit(candidates[0], node, depth + 1);
                }
            }
        }
        return result;
    }

    private IReadOnlyList<StoryGroup> GroupsAt(string partName, string layerId)
    {
        var slide = Slides.SingleOrDefault(s => s.PartName == partName) ?? throw new InvalidOperationException("This slide is no longer available.");
        return layerId.Length == 0 ? slide.Groups : slide.Layers.SingleOrDefault(l => l.Id == layerId)?.Groups ?? [];
    }

    public StoryGroup? FindContainingGroup(StoryObject item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.ProjectIdentity != _identity) throw new InvalidOperationException("This object does not belong to the open project.");
        return GroupsAt(item.PartName, item.LayerId).SingleOrDefault(g => g.MemberIds.Contains(item.Id));
    }

    private StoryGroup ResolveGroup(StoryGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (group.ProjectIdentity != _identity) throw new InvalidOperationException("This group does not belong to the open project.");
        var current = GroupsAt(group.PartName, group.LayerId).SingleOrDefault(g => g.Id == group.Id) ?? throw new InvalidOperationException("This group is no longer available.");
        if (!current.CanMove) throw new NotSupportedException(current.UnsupportedReason);
        return current;
    }

    private List<(PartDocument Part, TextPatch Patch)> GroupMovementPatches(StoryGroup group, double dx, double dy)
    {
        group = ResolveGroup(group);
        if (!double.IsFinite(dx) || !double.IsFinite(dy)) throw new ArgumentException("Movement must use finite pixel values.");
        var part = GetOwnedPart(group.PartName); var elements = part.CurrentElements(_edits);
        var patches = new List<(PartDocument, TextPatch)>();
        foreach (var index in group.GeometryIndices)
        {
            var loc = elements[index]; var original = part.Original.Elements[index];
            foreach (var key in new[] { "l", "t", "r", "b" })
            {
                var before = Number(loc, key, double.NaN); var after = before + (key is "l" or "r" ? dx : dy);
                if (!double.IsFinite(after) || Math.Abs(after) > 100000) throw new ArgumentException("Every moved group coordinate must be finite and within 100000 pixels.");
                if (Math.Abs(after - before) > .00000001) patches.Add((part, part.Original.Attribute(original, key, after.ToString("0.########", CultureInfo.InvariantCulture))));
            }
            AddGeometryFlags(part, loc.Parent!, Math.Abs(dx) > .00000001 || Math.Abs(dy) > .00000001, false, patches);
        }
        return patches;
    }

    public void UpdateGroupPosition(StoryGroup group, double x, double y)
    {
        var current = ResolveGroup(group);
        ApplyEdit(GroupMovementPatches(current, x - current.X, y - current.Y));
    }

    private List<(PartDocument Part, TextPatch Patch)> MovementPatches(StoryObject[] items, double dx, double dy)
    {
        var selected = items.Select(o => o.Id).ToHashSet(StringComparer.Ordinal);
        var handledGroups = new HashSet<string>(StringComparer.Ordinal);
        var patches = new List<(PartDocument, TextPatch)>();
        foreach (var item in items)
        {
            var group = FindContainingGroup(item);
            if (group == null) { patches.AddRange(BoundsPatches(item, item.X + dx, item.Y + dy, item.Width, item.Height)); continue; }
            if (!group.MemberIds.All(selected.Contains)) throw new NotSupportedException("Select the entire group to move its members together.");
            if (handledGroups.Add(group.Id)) patches.AddRange(GroupMovementPatches(group, dx, dy));
        }
        return patches;
    }

    public bool CanMoveObjects(IEnumerable<StoryObject> selection)
    {
        try { _ = MovementPatches(ResolveSelection(selection), 0, 0); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException) { return false; }
    }
}
