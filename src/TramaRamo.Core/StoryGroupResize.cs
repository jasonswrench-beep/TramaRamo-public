using System.Globalization;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    /// <summary>
    /// Reports whether the current mapped group can use the deliberately closed,
    /// state-free coordinated resize contract.
    /// </summary>
    public bool CanResizeGroup(StoryGroup? group)
    {
        if (group == null) return false;
        try
        {
            var current = ResolveGroup(group);
            _ = GroupResizePatches(current, current.X, current.Y, current.Width, current.Height);
            return true;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// Scales every owned base geometry around the current top-level group bounds.
    /// Stateful, inherited, embedded, rotated and otherwise unclosed ownership is
    /// rejected before any edit is applied.
    /// </summary>
    public void UpdateGroupBounds(StoryGroup group, double x, double y, double width, double height)
    {
        ApplyEdit(GroupResizePatches(group, x, y, width, height));
    }

    private List<(PartDocument Part, TextPatch Patch)> GroupResizePatches(StoryGroup group, double x, double y, double width, double height)
    {
        group = ResolveGroup(group);
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(width) || !double.IsFinite(height)
            || width <= 0 || height <= 0)
            throw new ArgumentException("Group bounds must use finite positions and positive finite sizes.");
        if (Math.Abs(x) > 100000 || Math.Abs(y) > 100000 || width > 100000 || height > 100000
            || !double.IsFinite(group.X) || !double.IsFinite(group.Y) || !double.IsFinite(group.Width) || !double.IsFinite(group.Height)
            || group.Width <= 0 || group.Height <= 0)
            throw new ArgumentException("Group bounds must remain within the mapped 100000-pixel coordinate range.");

        var slide = Slides.SingleOrDefault(candidate => candidate.PartName == group.PartName)
            ?? throw new InvalidOperationException("This slide is no longer available.");
        var scope = group.LayerId.Length == 0
            ? slide.Objects
            : slide.Layers.SingleOrDefault(layer => layer.Id == group.LayerId)?.Objects
                ?? throw new InvalidOperationException("This layer is no longer available.");
        var memberById = group.MemberIds
            .Select(id => scope.SingleOrDefault(item => item.Id == id)
                ?? throw new InvalidOperationException("A mapped group member is no longer available."))
            .ToDictionary(item => item.Id, StringComparer.Ordinal);
        if (memberById.Count != group.MemberIds.Count)
            throw new NotSupportedException("The group does not have unique closed member ownership.");
        if (memberById.Values.Any(item => item.IsInherited || item.IsVisualContainer || item.StateNames.Count > 0
            || item.StateVisuals.Count > 0 || item.StatePreviews.Count > 0))
            throw new NotSupportedException("Only state-free, non-inherited mapped visual members can be resized as a group.");

        var scaleX = width / group.Width;
        var scaleY = height / group.Height;
        if (!double.IsFinite(scaleX) || !double.IsFinite(scaleY) || scaleX <= 0 || scaleY <= 0)
            throw new ArgumentException("The requested group scale is outside the mapped range.");

        var part = GetOwnedPart(group.PartName);
        var elements = part.CurrentElements(_edits);
        var patches = new List<(PartDocument Part, TextPatch Patch)>();
        foreach (var index in group.GeometryIndices)
        {
            var loc = elements[index];
            var owner = loc.Parent ?? throw new NotSupportedException("A group geometry owner is missing.");
            var ownerId = A(owner, "g");
            if (owner.Name.LocalName == "group")
            {
                if (Number(owner, "rot", -1) is not (0 or -1) || Child(owner, "stateLst")?.HasElements == true
                    || Child(owner, "shapeLst")?.HasElements == true)
                    throw new NotSupportedException("Rotated, stateful or embedded group ownership cannot be resized.");
            }
            else
            {
                if (!memberById.ContainsKey(ownerId) || Number(owner, "rot", -1) is not (0 or -1)
                    || Child(owner, "stateLst")?.HasElements == true || Child(owner, "shapeLst")?.HasElements == true
                    || Child(owner, "childLst")?.HasElements == true)
                    throw new NotSupportedException("A member has stateful, rotated or embedded geometry ownership.");
            }

            var left = Number(loc, "l", double.NaN);
            var top = Number(loc, "t", double.NaN);
            var right = Number(loc, "r", double.NaN);
            var bottom = Number(loc, "b", double.NaN);
            if (!double.IsFinite(left) || !double.IsFinite(top) || !double.IsFinite(right) || !double.IsFinite(bottom))
                throw new NotSupportedException("A group member has incomplete geometry.");
            var nextLeft = x + (left - group.X) * scaleX;
            var nextTop = y + (top - group.Y) * scaleY;
            var nextRight = x + (right - group.X) * scaleX;
            var nextBottom = y + (bottom - group.Y) * scaleY;
            if (new[] { nextLeft, nextTop, nextRight, nextBottom }.Any(value => !double.IsFinite(value) || Math.Abs(value) > 100000))
                throw new ArgumentException("Every resized group coordinate must be finite and within 100000 pixels.");

            var original = part.Original.Elements[index];
            AddCoordinate("l", left, nextLeft);
            AddCoordinate("t", top, nextTop);
            AddCoordinate("r", right, nextRight);
            AddCoordinate("b", bottom, nextBottom);
            var moved = Math.Abs(Math.Min(nextLeft, nextRight) - Math.Min(left, right)) > .00000001
                || Math.Abs(Math.Min(nextTop, nextBottom) - Math.Min(top, bottom)) > .00000001;
            var resized = Math.Abs(Math.Abs(nextRight - nextLeft) - Math.Abs(right - left)) > .00000001
                || Math.Abs(Math.Abs(nextBottom - nextTop) - Math.Abs(bottom - top)) > .00000001;
            AddGeometryFlags(part, owner, moved, resized, patches);

            void AddCoordinate(string key, double before, double after)
            {
                if (Math.Abs(after - before) > .00000001)
                    patches.Add((part, part.Original.Attribute(original, key, after.ToString("0.########", CultureInfo.InvariantCulture))));
            }
        }
        return patches;
    }
}
