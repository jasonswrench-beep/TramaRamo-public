using System.Globalization;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private sealed record StructuralObjects(PartDocument Part, LexicalXml Xml, XElement Container, XElement[] Nodes, StoryObject[] Models);
    private IReadOnlyList<StorySlide>? _structuralCapabilityModels;
    private readonly Dictionary<string, bool> _structuralCapabilities = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LexicalXml> _structuralXml = new(StringComparer.Ordinal);

    private void RefreshStructuralCache()
    {
        if (ReferenceEquals(_structuralCapabilityModels, Slides)) return;
        _structuralCapabilities.Clear(); _structuralXml.Clear(); _structuralCapabilityModels = Slides;
    }

    private LexicalXml StructuralXmlFor(PartDocument part)
    {
        RefreshStructuralCache();
        if (_structuralXml.TryGetValue(part.Name,out var xml)) return xml;
        if (_structuralXml.Count>=8) _structuralXml.Remove(_structuralXml.Keys.First());
        return _structuralXml[part.Name]=new LexicalXml(part.PatchedText(_edits));
    }

    private static bool IsOwnedTiming(XElement element, XElement owner) => element.Name.Namespace == owner.Name.Namespace &&
        (element.Name.LocalName == "tmProps" && ReferenceEquals(element.Parent, owner)
        || element.Name.LocalName is "tmCtx" or "txtTmCtx" && element.Parent?.Name.LocalName == "tmCtxLst"
            && element.Parent.Name.Namespace == owner.Name.Namespace && ReferenceEquals(element.Parent.Parent, owner));

    private StructuralObjects ResolveStructuralObjects(IEnumerable<StoryObject> selection)
    {
        var items = ResolveSelection(selection);
        if (items.Any(o => !o.CanEditBounds || !o.CanReorder || o.IsInherited || o.IsVisualContainer || o.StateNames.Count > 0 || o.StateVisuals.Count > 0 ||
            o.Kind is not ("shape" or "textBox" or "rect" or "roundRect" or "oval" or "ellipse" or "line" or "pic" or "picture" or "image")))
            throw new NotSupportedException("Choose independent simple text, shape or picture objects. Grouped, inherited and interactive content is preserved.");
        var part = GetOwnedPart(items[0].PartName);
        var xml = StructuralXmlFor(part);
        var nodes = items.Select(o => xml.Elements[o.ElementIndex]).ToArray();
        var parent = nodes[0].Parent;
        if (parent?.Name.LocalName != "shapeLst" || nodes.Any(n => !ReferenceEquals(n.Parent, parent) || A(n, "parentG").Length > 0))
            throw new NotSupportedException("The objects do not share an independent slide/layer shape list.");
        foreach (var node in nodes) ValidateStructuralNode(node);
        return new(part, xml, parent, nodes, items);
    }

    private static void ValidateStructuralNode(XElement node)
    {
        if (node.Name.LocalName is not ("shape" or "textBox" or "rect" or "roundRect" or "oval" or "ellipse" or "line" or "pic" or "picture" or "image") || A(node,"parentG").Length>0)
            throw new NotSupportedException("The clipboard contains an unsupported object type or grouped ownership.");
        var loc=Child(node,"loc");
        if (new[]{"l","t","r","b"}.Any(k=>!double.IsFinite(Number(loc,k,double.NaN)))) throw new NotSupportedException("An object has incomplete source geometry.");
        if(node.DescendantsAndSelf().Attributes().Any(a=>!a.IsNamespaceDeclaration && a.Name.Namespace!=XNamespace.None && a.Name.LocalName is "g" or "verG" && a.Value.Length>0))
            throw new NotSupportedException("An object has an unmapped qualified source identity.");
        if (A(node,"g").Length == 0 || IsEmptySourceId(A(node,"g"))) throw new NotSupportedException("An object has no unique source identity.");
        if (node.Elements().Any(e => e.Name.LocalName is "childLst" or "stateLst" or "trigLst" or "hLinkLst" && e.HasElements)
            || node.Descendants().Any(e => e.Name.LocalName == "ph" && (e.HasAttributes || e.HasElements)))
            throw new NotSupportedException("An object has unmapped interaction, state or placeholder ownership.");
        var animation=Child(node,"animEffect"); var link=Child(node,"hLink");
        if (animation is { HasElements:true } or { HasAttributes:true } || A(link,"enabled").Equals("true",StringComparison.OrdinalIgnoreCase)
            || A(link,"trigG").Length>0 && !IsEmptySourceId(A(link,"trigG")))
            throw new NotSupportedException("Animated or linked object structure is not mapped for duplication/deletion yet.");
        foreach (var element in node.DescendantsAndSelf())
            if (!ReferenceEquals(element, node) && !IsOwnedTiming(element, node)
                && element.Attributes().Any(a => !a.IsNamespaceDeclaration && a.Name.LocalName is "g" or "verG" && a.Value.Length > 0))
                throw new NotSupportedException("An object has an unmapped embedded source identity.");
        if (GeometryFlags(node) is uint flags && (flags & 0x10) != 0)
            throw new NotSupportedException("A source-locked object cannot be duplicated or deleted in this build.");
    }

    public bool CanDuplicateObjects(IEnumerable<StoryObject> selection)
    {
        try
        {
            var items = ResolveSelection(selection);
            RefreshStructuralCache();
            var key = items[0].PartName + "\u0001" + items[0].LayerId + "\u0001" + string.Join("\u0001", items.Select(o => o.Id).Order(StringComparer.Ordinal));
            if (_structuralCapabilities.TryGetValue(key, out var cached)) return cached;
            try { _ = ResolveStructuralObjects(items); return _structuralCapabilities[key] = true; }
            catch (NotSupportedException) { return _structuralCapabilities[key] = false; }
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException) { return false; }
    }

    public bool CanDeleteObjects(IEnumerable<StoryObject> selection) => CanDuplicateObjects(selection);

    /// <summary>Duplicates supported source objects, preserving their unknown payload and shared resources.</summary>
    public IReadOnlyList<StoryObject> DuplicateObjects(IEnumerable<StoryObject> selection, double dx = 20, double dy = 20)
    {
        if (!double.IsFinite(dx) || !double.IsFinite(dy)) throw new ArgumentException("Duplicate offsets must be finite.");
        var source = ResolveStructuralObjects(selection);
        return InsertObjectCopies(source.Xml, source.Nodes, source.Part, source.Xml, source.Container, source.Models[0].LayerId, dx, dy, true);
    }

    private IReadOnlyList<StoryObject> InsertObjectCopies(LexicalXml sourceXml, XElement[] nodes, PartDocument targetPart,
        LexicalXml targetXml, XElement container, string layerId, double dx, double dy, bool appendCopyName)
    {
        var roots = container.Elements().Where(n => A(n, "parentG").Length == 0).ToArray();
        if (roots.Any(n => !double.IsFinite(Number(n, "zOrder", double.NaN)))) throw new NotSupportedException("The shape list has unmapped stacking metadata.");
        var top = roots.Select(n => Number(n, "zOrder", 0)).DefaultIfEmpty(-1).Max();
        if (Math.Abs(top) > 100000000 || top + nodes.Length > 100000000) throw new NotSupportedException("The stacking order is outside the supported range.");
        var additions = new List<string>(); var ids = new List<string>();
        var reserved = _parts.Values.SelectMany(p => p.Current(_edits).Descendants().Attributes()).Select(a => a.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string NewId() { string id; do { id = Guid.NewGuid().ToString(); } while (!reserved.Add(id)); return id; }
        var mapping = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in nodes)
            foreach (var element in node.DescendantsAndSelf().Where(e => ReferenceEquals(e, node) || IsOwnedTiming(e, node)))
                foreach (var attribute in element.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.Namespace==XNamespace.None && a.Name.LocalName is "g" or "verG" && a.Value.Length > 0 && !IsEmptySourceId(a.Value)))
                    mapping.TryAdd(attribute.Value, NewId());
        foreach (var node in nodes.OrderBy(n => Number(n, "zOrder", 0)).ThenBy(sourceXml.Index))
        {
            if (!mapping.TryGetValue(A(node, "g"), out var newId)) throw new NotSupportedException("The object has no unique source identity.");
            var patches = new List<TextPatch>();
            foreach (var attribute in node.DescendantsAndSelf().Attributes())
                if (!attribute.IsNamespaceDeclaration && attribute.Name.LocalName is not ("name" or "typeName") && mapping.TryGetValue(attribute.Value, out var mapped))
                {
                    if (attribute.Name.LocalName is "assetG" or "layoutG" or "masterG" or "styleG" or "fontG")
                        throw new NotSupportedException("An object and its shared resource have ambiguous source identities.");
                    patches.Add(sourceXml.Attribute(attribute, mapped));
                }
            // Embedded/encoded references cannot be rewritten by guessing. Exact
            // attribute references above are source-owned and move to new IDs.
            if (node.DescendantNodes().OfType<XText>().Any(t => mapping.Keys.Where(id => Guid.TryParse(id, out _)).Any(id => ContainsSourceReference(t.Value, id))))
                throw new NotSupportedException("An object's embedded text references its source identities; duplicate ownership is not mapped.");
            var location = Child(node, "loc") ?? throw new NotSupportedException("The object has no mapped location.");
            foreach (var key in new[] { "l", "t", "r", "b" })
            {
                var value = Number(location, key, double.NaN) + (key is "l" or "r" ? dx : dy);
                if (!double.IsFinite(value) || Math.Abs(value) > 100000) throw new ArgumentException("Every duplicate coordinate must be finite and within 100000 pixels.");
                patches.Add(sourceXml.Attribute(location, key, value.ToString("0.########", CultureInfo.InvariantCulture)));
            }
            if (GeometryFlags(node) is uint flags && (dx != 0 || dy != 0))
                patches.Add(sourceXml.Attribute(node, "state", (flags | 0x200).ToString(CultureInfo.InvariantCulture)));
            patches.Add(sourceXml.Attribute(node, "zOrder", (++top).ToString("0.########", CultureInfo.InvariantCulture)));
            if (appendCopyName && node.Attribute("name") != null)
            {
                var name = A(node, "name"); if (name.Length > 230) name = name[..230];
                patches.Add(sourceXml.Attribute(node, "name", name + " copy"));
            }
            var span = sourceXml.Spans[sourceXml.Index(node)];
            var local = patches.Select(p => new TextPatch(p.Start - span.Start, p.Length, p.Replacement));
            additions.Add(LexicalXml.Apply(sourceXml.RawElement(node), local)); ids.Add(newId);
        }
        var result = LexicalXml.Apply(targetXml.Text, [targetXml.AppendChild(container, string.Concat(additions))]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [targetPart.Name] = targetPart.Encode(result) }, new Dictionary<string, byte[]>(), Array.Empty<string>());
        var slide = Slides.Single(s => s.PartName == targetPart.Name);
        var objects = layerId.Length == 0 ? slide.Objects : slide.Layers.Single(l => l.Id == layerId).Objects;
        return ids.Select(id => objects.Single(o => o.Id == id)).ToArray();
    }

    /// <summary>Removes only supported independent declarations with no remaining XML references to their owned IDs.</summary>
    public void DeleteObjects(IEnumerable<StoryObject> selection)
    {
        var source = ResolveStructuralObjects(selection);
        var ids = source.Nodes.SelectMany(n => n.DescendantsAndSelf()).Attributes()
            .Where(a => !a.IsNamespaceDeclaration && a.Name.Namespace==XNamespace.None && a.Name.LocalName is "g" or "verG" && a.Value.Length > 0 && !IsEmptySourceId(a.Value)).Select(a => a.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var result = LexicalXml.Apply(source.Xml.Text, source.Nodes.Select(source.Xml.RemoveElement));
        foreach (var name in _entrySizes.Keys.Where(IsXmlPart).ToArray())
        {
            var xml = name == source.Part.Name ? LexicalXml.Parse(result) : GetPart(name).Current(_edits);
            if (xml.Descendants().Attributes().Where(a=>!a.IsNamespaceDeclaration).Any(a => ids.Any(id => ContainsSourceReference(a.Value, id)))
                || xml.DescendantNodes().OfType<XText>().Any(t => ids.Any(id => ContainsSourceReference(t.Value, id))))
                throw new NotSupportedException("A selected object's source identity is still referenced elsewhere in the project. Its content and history are preserved.");
        }
        ApplyPackageChanges(new Dictionary<string, byte[]> { [source.Part.Name] = source.Part.Encode(result) }, new Dictionary<string, byte[]>(), Array.Empty<string>());
    }

    private static bool ContainsSourceReference(string value, string id) => Guid.TryParse(id, out _)
        ? value.Contains(id, StringComparison.OrdinalIgnoreCase) : value.Equals(id, StringComparison.OrdinalIgnoreCase);
    private static bool IsEmptySourceId(string value) => Guid.TryParse(value,out var id) && id==Guid.Empty;
}
