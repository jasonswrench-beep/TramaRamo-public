using System.Globalization;
using System.Xml.Linq;

namespace TramaRamo.Core;

public enum StoryAlignment { Left, Center, Right, Top, Middle, Bottom }
public enum StoryAlignmentReference { Selection, Slide }
public enum StoryDistribution { Horizontal, Vertical }
public enum StoryObjectOrder { Front, Back, Forward, Backward }
public enum StoryMatchSize { Width, Height, Both }

public sealed partial class StoryProject
{
    private StoryObject[] ResolveSelection(IEnumerable<StoryObject> selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        var supplied = selection.ToArray();
        if (supplied.Length == 0) throw new ArgumentException("Select at least one object.");
        if (supplied.Any(o => o == null || o.ProjectIdentity != _identity)) throw new InvalidOperationException("Every selected object must belong to the open project.");
        if (supplied.Any(o => o.IsInherited)) throw new NotSupportedException("Inherited and state-visual objects cannot be edited independently.");
        if (supplied.Any(o => o.PartName != supplied[0].PartName || o.LayerId != supplied[0].LayerId))
            throw new NotSupportedException("Arrange objects on the same slide and layer together.");
        if (supplied.Select(o => o.Id).Distinct(StringComparer.Ordinal).Count() != supplied.Length) throw new ArgumentException("The selection contains duplicate objects.");
        var slide = Slides.SingleOrDefault(s => s.PartName == supplied[0].PartName) ?? throw new InvalidOperationException("The selected slide is no longer available.");
        var objects = supplied[0].LayerId.Length == 0 ? slide.Objects : slide.Layers.SingleOrDefault(l => l.Id == supplied[0].LayerId)?.Objects ?? [];
        return supplied.Select(o => objects.SingleOrDefault(current => current.Id == o.Id) ?? throw new InvalidOperationException("A selected object is no longer available.")).ToArray();
    }

    private void ApplyPlacements(IEnumerable<(StoryObject Object, double X, double Y, double Width, double Height)> changes)
    {
        var patches = new List<(PartDocument Part, TextPatch Patch)>();
        foreach (var change in changes) patches.AddRange(BoundsPatches(change.Object, change.X, change.Y, change.Width, change.Height));
        ApplyEdit(patches);
    }

    public void MoveObjects(IEnumerable<StoryObject> selection, double dx, double dy)
    {
        if (!double.IsFinite(dx) || !double.IsFinite(dy)) throw new ArgumentException("Movement must use finite pixel values.");
        var items = ResolveSelection(selection);
        ApplyEdit(MovementPatches(items, dx, dy));
    }

    public void AlignObjects(IEnumerable<StoryObject> selection, StoryAlignment alignment, StoryAlignmentReference reference = StoryAlignmentReference.Selection)
    {
        if (!Enum.IsDefined(alignment) || !Enum.IsDefined(reference)) throw new ArgumentOutOfRangeException(nameof(alignment));
        var items = ResolveSelection(selection);
        if (items.Any(o => Math.Abs(o.Rotation) > .00000001)) throw new NotSupportedException("Alignment of rotated objects is not available yet. Their exact position can still be edited.");
        var left = reference == StoryAlignmentReference.Slide ? 0 : items.Min(o => o.X);
        var top = reference == StoryAlignmentReference.Slide ? 0 : items.Min(o => o.Y);
        var right = reference == StoryAlignmentReference.Slide ? CanvasWidth : items.Max(o => o.X + o.Width);
        var bottom = reference == StoryAlignmentReference.Slide ? CanvasHeight : items.Max(o => o.Y + o.Height);
        ApplyPlacements(items.Select(o => (o,
            alignment switch { StoryAlignment.Left => left, StoryAlignment.Center => (left + right - o.Width) / 2, StoryAlignment.Right => right - o.Width, _ => o.X },
            alignment switch { StoryAlignment.Top => top, StoryAlignment.Middle => (top + bottom - o.Height) / 2, StoryAlignment.Bottom => bottom - o.Height, _ => o.Y }, o.Width, o.Height)));
    }

    public void DistributeObjects(IEnumerable<StoryObject> selection, StoryDistribution direction)
    {
        if (!Enum.IsDefined(direction)) throw new ArgumentOutOfRangeException(nameof(direction));
        var items = ResolveSelection(selection);
        if (items.Length < 3) throw new ArgumentException("Select at least three objects to distribute evenly.");
        if (items.Any(o => Math.Abs(o.Rotation) > .00000001)) throw new NotSupportedException("Distribution of rotated objects is not available yet.");
        var horizontal = direction == StoryDistribution.Horizontal;
        items = horizontal ? items.OrderBy(o => o.X).ToArray() : items.OrderBy(o => o.Y).ToArray();
        var first = horizontal ? items[0].X : items[0].Y;
        var last = horizontal ? items[^1].X + items[^1].Width : items[^1].Y + items[^1].Height;
        var gap = (last - first - items.Sum(o => horizontal ? o.Width : o.Height)) / (items.Length - 1);
        var cursor = first;
        var placements = new List<(StoryObject, double, double, double, double)>();
        foreach (var item in items)
        {
            placements.Add((item, horizontal ? cursor : item.X, horizontal ? item.Y : cursor, item.Width, item.Height));
            cursor += (horizontal ? item.Width : item.Height) + gap;
        }
        ApplyPlacements(placements);
    }

    public void MatchObjectSize(IEnumerable<StoryObject> selection, StoryMatchSize dimension)
    {
        if (!Enum.IsDefined(dimension)) throw new ArgumentOutOfRangeException(nameof(dimension));
        var items = ResolveSelection(selection);
        if (items.Length < 2) throw new ArgumentException("Select at least two objects. The last selected object supplies the target size.");
        var target = items[^1];
        if (items.Any(o => !o.CanResizeBounds)) throw new NotSupportedException("All selected objects must support simple resizing.");
        ApplyPlacements(items.Select(o => (o, o.X, o.Y, dimension is StoryMatchSize.Width or StoryMatchSize.Both ? target.Width : o.Width,
            dimension is StoryMatchSize.Height or StoryMatchSize.Both ? target.Height : o.Height)));
    }

    public void ReorderObjects(IEnumerable<StoryObject> selection, StoryObjectOrder order)
    {
        if (!Enum.IsDefined(order)) throw new ArgumentOutOfRangeException(nameof(order));
        var items = ResolveSelection(selection);
        if (items.Any(o => !o.CanReorder || o.IsInherited || o.IsVisualContainer)) throw new NotSupportedException("Only supported top-level objects can change stacking order. Grouped and interaction-owned content is preserved.");
        var part = GetOwnedPart(items[0].PartName);
        var elements = part.CurrentElements(_edits);
        var selectedNodes = items.Select(o => elements[o.ElementIndex]).ToArray();
        var shapes = selectedNodes[0].Parent;
        if (shapes?.Name.LocalName != "shapeLst" || selectedNodes.Any(n => !ReferenceEquals(n.Parent, shapes))) throw new NotSupportedException("The selected objects do not share a supported stacking container.");
        var roots = shapes.Elements().Where(e => A(e, "parentG").Length == 0).ToArray();
        if (roots.Any(e => A(e, "g").Length == 0 || !double.IsFinite(Number(e, "zOrder", double.NaN))) || roots.Select(e => A(e, "g")).Distinct(StringComparer.OrdinalIgnoreCase).Count() != roots.Length)
            throw new NotSupportedException("This stacking container has unmapped order metadata and is preserved read-only.");
        var before = roots.OrderBy(e => Number(e, "zOrder", 0)).ToArray();
        var selected = selectedNodes.ToHashSet();
        var after = before.ToList();
        if (order == StoryObjectOrder.Front) after = before.Where(e => !selected.Contains(e)).Concat(before.Where(selected.Contains)).ToList();
        else if (order == StoryObjectOrder.Back) after = before.Where(selected.Contains).Concat(before.Where(e => !selected.Contains(e))).ToList();
        else if (order == StoryObjectOrder.Forward)
        {
            for (var i = after.Count - 2; i >= 0; i--)
                if (selected.Contains(after[i]) && !selected.Contains(after[i + 1])) (after[i], after[i + 1]) = (after[i + 1], after[i]);
        }
        else
        {
            for (var i = 1; i < after.Count; i++)
                if (selected.Contains(after[i]) && !selected.Contains(after[i - 1])) (after[i], after[i - 1]) = (after[i - 1], after[i]);
        }
        if (before.SequenceEqual(after)) return;
        var patches = after.Select((node, index) => (part, part.Original.Attribute(part.Original.Elements[part.CurrentIndex(node)], "zOrder", index.ToString(CultureInfo.InvariantCulture)))).ToArray();
        ApplyEdit(patches);
    }
}
