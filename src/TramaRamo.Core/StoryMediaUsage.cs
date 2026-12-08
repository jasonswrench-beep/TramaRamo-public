namespace TramaRamo.Core;

public sealed record StoryMediaUse(string MediaPartName, string SlidePartName, string SlideId,
    string SceneName, string SlideName, string LayerId, string LayerName,
    string ObjectId, string ObjectName, string Scope, bool CanSelectObject);

public sealed partial class StoryProject
{
    /// <summary>Current resolved image uses in mapped objects and closed state previews, not opaque source references.</summary>
    public IReadOnlyList<StoryMediaUse> FindMediaUses(string partName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(partName);
        if (!Media.Any(m => m.PartName == partName)) throw new ArgumentException("Choose media from this open project.", nameof(partName));
        var result = new List<StoryMediaUse>();
        bool ReferenceMatches(string? reference)
        {
            if (reference == null) return false;
            lock (_mediaGate) return ResolveMediaPartName(reference) == partName;
        }
        bool Matches(StoryObject item)
        {
            var pending = new Stack<StoryObject>(); var seen = new HashSet<StoryObject>(ReferenceEqualityComparer.Instance); pending.Push(item);
            while (pending.TryPop(out var current))
            {
                if (!seen.Add(current)) continue;
                if (ReferenceMatches(current.ImagePartName)) return true;
                foreach (var visual in current.StateVisuals) pending.Push(visual);
                foreach (var visual in current.StatePreviews.Values.SelectMany(value => value)) pending.Push(visual);
            }
            return false;
        }
        foreach (var slide in Slides)
        {
            if (ReferenceMatches(slide.BackgroundImagePartName))
                result.Add(new(partName, slide.PartName, slide.Id, slide.SceneName, slide.Name, "", "Base slide", "", "Slide background", "Background", false));
            void Add(IEnumerable<StoryObject> objects, string layer, string layerName, bool inherited)
            {
                var selectable = objects.GroupBy(o => o.Id).Where(g => g.Key.Length > 0 && g.Count() == 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
                foreach (var item in objects.Where(Matches))
                    result.Add(new(partName, slide.PartName, slide.Id, slide.SceneName, slide.Name, layer, layerName,
                        item.Id, string.IsNullOrWhiteSpace(item.Name) ? item.Kind : item.Name,
                        inherited || item.IsInherited ? "Inherited artwork" : "Object / mapped state artwork", !inherited && !item.IsInherited && selectable.Contains(item.Id)));
            }
            Add(slide.Objects, "", "Base slide", false); Add(slide.InheritedObjects, "", "Base slide", true);
            foreach (var layer in slide.Layers)
            { Add(layer.Objects, layer.Id, layer.Name, false); Add(layer.InheritedObjects, layer.Id, layer.Name, true); }
        }
        return result.AsReadOnly();
    }
}
