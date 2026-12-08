using System.Globalization;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private static void ValidatePortablePictureClipboard(StoryObjectClipboard data)
    {
        var pictures = data.Nodes.Where(node => node.Name.LocalName is "pic" or "picture" or "image").ToArray();
        if (data.ImageResources == null || data.Images.Count == 0 || pictures.Length == 0 || pictures.Length != data.Images.Count)
            throw new NotSupportedException("Cross-project pictures require one closed PNG resource for each selected picture.");
        var resourceIds = data.ImageResources.Records.Select(r => r.AssetId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var bindingIds = data.Images.Select(i => i.AssetId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!resourceIds.SetEquals(bindingIds))
            throw new InvalidDataException("The picture resource snapshot does not match the selected objects.");
        var owned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in pictures)
        {
            if (node.Name.LocalName is not ("pic" or "picture" or "image") || node.Name.Namespace != XNamespace.None)
                throw new NotSupportedException("Only independent unqualified PNG picture declarations are portable in this increment.");
            var rootAttributes = new HashSet<string>(StringComparer.Ordinal)
                { "g", "verG", "typeName", "id", "name", "state", "zOrder", "assetG", "acc", "rot", "editCtx", "initState", "handCur", "shdw", "parentG" };
            if (node.Attributes().Any(a => !a.IsNamespaceDeclaration && (a.Name.Namespace != XNamespace.None || !rootAttributes.Contains(a.Name.LocalName)))
                || A(node, "parentG").Length != 0)
                throw new NotSupportedException("This picture has root metadata outside the closed portable contract.");
            if (A(node, "initState").Length != 0 || A(node, "typeName").Length != 0
                || A(node, "editCtx") is not ("" or "Normal") || A(node, "rot") is not ("" or "-1" or "0")
                || A(node, "handCur") is not ("" or "false") || A(node, "shdw") is not ("" or "false")
                || A(node, "acc") is not ("" or "true" or "false"))
                throw new NotSupportedException("This picture has unmapped initial-state, rotation, shadow or interaction settings.");
            var asset = A(node, "assetG");
            if (!resourceIds.Contains(asset) || node.DescendantsAndSelf().Attributes().Count(a => a.Name.LocalName == "assetG") != 1
                || node.DescendantsAndSelf().Attributes().Any(a => a.Name.LocalName is "thumbG" or "origThumbG" or "embed" or "relId" or "layoutG" or "masterG" or "styleG" or "fontG"))
                throw new NotSupportedException("This picture has unresolved or multiple project resources.");
            var allowedElements = new HashSet<string>(StringComparer.Ordinal)
                { "loc", "tmProps", "tmCtxLst", "animEffect", "childLst", "trigLst", "stateLst", "sldSz", "hLink", "hLinkLst" };
            if (node.Elements().GroupBy(e => e.Name).Any(g => g.Count() != 1))
                throw new NotSupportedException("A portable picture cannot contain ambiguous repeated source sections.");
            foreach (var element in node.Elements())
            {
                if (element.Name.Namespace != node.Name.Namespace || !allowedElements.Contains(element.Name.LocalName))
                    throw new NotSupportedException("This picture has appearance, crop, state or interaction data outside the closed portable contract.");
                if ((element.Name.LocalName is "animEffect" or "childLst" or "trigLst" or "stateLst" or "hLinkLst")
                    && (element.HasAttributes || element.HasElements || !string.IsNullOrWhiteSpace(element.Value)))
                    throw new NotSupportedException("Interactive or state-backed pictures are not portable yet.");
                if (element.Name.LocalName == "hLink" && (element.HasElements || A(element, "enabled") is not ("" or "false")
                    || (A(element, "trigG").Length > 0 && !IsEmptySourceId(A(element, "trigG")))))
                    throw new NotSupportedException("Linked pictures are not portable yet.");
                var attributes = element.Name.LocalName switch
                {
                    "loc" => new HashSet<string>(["l", "t", "r", "b"], StringComparer.Ordinal),
                    "sldSz" => new HashSet<string>(["w", "h"], StringComparer.Ordinal),
                    "tmProps" => new HashSet<string>(["g", "verG", "cur", "min", "visible", "hideAll"], StringComparer.Ordinal),
                    "tmCtxLst" => new HashSet<string>(["version"], StringComparer.Ordinal),
                    "hLink" => new HashSet<string>(["enabled", "trigG"], StringComparer.Ordinal),
                    _ => []
                };
                if (element.Attributes().Any(a => !a.IsNamespaceDeclaration && (a.Name.Namespace != XNamespace.None || !attributes.Contains(a.Name.LocalName))))
                    throw new NotSupportedException("This picture has child metadata outside the closed portable contract.");
                if (element.Name.LocalName != "tmCtxLst" && element.HasElements
                    || element.Name.LocalName == "tmCtxLst" && (A(element, "version") is not ("" or "2")
                        || element.Elements().Any(e => e.Name.LocalName is not ("tmCtx" or "txtTmCtx"))))
                    throw new NotSupportedException("This picture has unmapped nested timing or source sections.");
            }
            foreach (var timing in node.Descendants().Where(e => e.Name.LocalName is "tmCtx" or "txtTmCtx"))
            {
                var timingAttributes = new HashSet<string>(StringComparer.Ordinal)
                    { "g", "verG", "start", "dur", "min", "max", "hasMax", "alwysShw", "untilEnd", "assetStart", "name" };
                if (timing.Name.Namespace != node.Name.Namespace || timing.Parent?.Name.LocalName != "tmCtxLst" || timing.HasElements
                    || timing.Attributes().Any(a => !a.IsNamespaceDeclaration && (a.Name.Namespace != XNamespace.None || !timingAttributes.Contains(a.Name.LocalName))))
                    throw new NotSupportedException("This picture has timing metadata outside the closed portable contract.");
            }
            foreach (var timing in node.Descendants().Where(e => e.Name.LocalName is "tmProps" or "tmCtx" or "txtTmCtx"))
            {
                foreach (var attribute in timing.Attributes().Where(a => a.Name.LocalName is "cur" or "start" or "dur" or "min" or "max" or "assetStart"))
                    if (!double.TryParse(attribute.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                        || !double.IsFinite(value) || value is < 0 or > 86400000)
                        throw new NotSupportedException("The picture has timing outside the mapped millisecond range.");
                if (timing.Attributes().Where(a => a.Name.LocalName is "visible" or "hideAll" or "hasMax" or "alwysShw" or "untilEnd")
                    .Any(a => a.Value is not ("true" or "false")))
                    throw new NotSupportedException("The picture has an unknown timing flag.");
            }
            if (node.Descendants().Any(e => e.Name.LocalName is not ("tmCtx" or "txtTmCtx") && !ReferenceEquals(e.Parent, node)))
                throw new NotSupportedException("This picture has nested source data outside the closed portable contract.");
            if (node.DescendantNodes().Any(n => n is not XElement && (n is not XText t || !string.IsNullOrWhiteSpace(t.Value))))
                throw new NotSupportedException("Embedded picture text is not portable.");
            var location = Child(node, "loc");
            if (location == null || location.HasElements || location.Attributes().Any(a => a.Name.Namespace != XNamespace.None || a.Name.LocalName is not ("l" or "t" or "r" or "b"))
                || new[] { "l", "t", "r", "b" }.Any(k => !double.IsFinite(Number(location, k, double.NaN))))
                throw new NotSupportedException("Portable pictures require explicit finite geometry.");
            var coordinates = new[] { "l", "t", "r", "b" }.Select(k => Number(location, k, double.NaN)).ToArray();
            if (coordinates.Any(v => Math.Abs(v) > 100000) || coordinates[2] - coordinates[0] is < 1 or > 100000 || coordinates[3] - coordinates[1] is < 1 or > 100000)
                throw new NotSupportedException("Portable picture bounds exceed the supported positive geometry range.");
            var canvas = Child(node, "sldSz");
            if (canvas != null && (canvas.HasElements || canvas.Attributes().Any(a => a.Name.Namespace != XNamespace.None || a.Name.LocalName is not ("w" or "h"))
                || !double.IsFinite(Number(canvas, "w", double.NaN)) || !double.IsFinite(Number(canvas, "h", double.NaN))
                || Number(canvas, "w", 0) is < 1 or > 100000 || Number(canvas, "h", 0) is < 1 or > 100000))
                throw new NotSupportedException("The picture canvas metadata is not mapped.");
            if (!double.IsFinite(Number(node, "zOrder", double.NaN)) || Math.Abs(Number(node, "zOrder", 0)) > 100000000
                || (A(node, "id").Length > 0 && (!int.TryParse(A(node, "id"), NumberStyles.None, CultureInfo.InvariantCulture, out var numeric) || numeric < 1)))
                throw new NotSupportedException("The picture order or numeric identity is outside the portable range.");
            foreach (var element in node.DescendantsAndSelf().Where(e => ReferenceEquals(e, node) || IsOwnedTiming(e, node)))
                foreach (var attribute in element.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.Namespace == XNamespace.None && a.Name.LocalName is "g" or "verG" && a.Value.Length > 0 && !IsEmptySourceId(a.Value)))
                    if (!Guid.TryParseExact(attribute.Value, "D", out var id) || id == Guid.Empty || !owned.Add(attribute.Value))
                        throw new NotSupportedException("Portable pictures require distinct owned GUID identities.");
            if (!owned.Contains(A(node, "g"))) throw new NotSupportedException("The picture has no owned object identity.");
        }
    }

    private IReadOnlyList<StoryObject> PastePortablePictures(StoryObjectClipboard data, StorySlide slide, string layerId, double dx, double dy)
    {
        ValidatePortablePictureClipboard(data);
        var portableObjects = PortableClipboardObjects(data);
        var portableById = portableObjects.ToDictionary(item => item.SourceId, StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<StoryObject>? added = null;
        RunTransaction(() =>
        {
            var mappings = ImportImageResources(data.ImageResources!, slide).ToDictionary(m => m.SourceAssetId, StringComparer.OrdinalIgnoreCase);
            var currentSlide = Slides.Single(s => s.PartName == slide.PartName && s.Id == slide.Id);
            var target = portableObjects.Length == 0 ? ObjectInsertionTarget(currentSlide, layerId) : CreationTarget(currentSlide, layerId);
            var numericId = target.Container.Elements().Select(node => int.TryParse(A(node, "id"), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0).DefaultIfEmpty(0).Max();
            var names = target.Container.Elements().Select(node => A(node, "name")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var temporaryIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string TemporaryId() { string id; do { id = Guid.NewGuid().ToString(); } while (!temporaryIds.Add(id)); return id; }
            string TargetName(string sourceName)
            {
                var stem = sourceName.Trim(); if (stem.Length == 0) stem = "Object";
                if (!data.IsCut) stem = stem[..Math.Min(stem.Length, 250)] + " copy";
                var name = stem; var suffix = 2;
                while (!names.Add(name))
                {
                    var ending = " " + (suffix++).ToString(CultureInfo.InvariantCulture);
                    name = stem[..Math.Min(stem.Length, 255 - ending.Length)] + ending;
                }
                return name;
            }
            var clones = data.Nodes.OrderBy(node => Number(node, "zOrder", 0)).ThenBy(data.Source.Index).Select(source =>
            {
                XElement clone;
                if (source.Name.LocalName is "pic" or "picture" or "image")
                {
                    clone = new XElement(source);
                    var attribute = clone.Attributes().Single(a => a.Name.LocalName == "assetG");
                    attribute.Value = mappings[attribute.Value].AssetId;
                }
                else
                {
                    if (!portableById.TryGetValue(A(source, "g"), out var item))
                        throw new NotSupportedException("A portable object is missing its closed source plan.");
                    clone = BuildIndependentObject(item.Options, target.Container.Name.Namespace, TemporaryId, checked(numericId + 1), item.Options.Name,
                        item.SourceOrder, item.Duration, CanvasWidth, CanvasHeight, FontScale);
                    ApplyPortableRichText(clone, ScaleForPaste(item.Text, data), true);
                }
                clone.SetAttributeValue("id", checked(++numericId).ToString(CultureInfo.InvariantCulture));
                clone.SetAttributeValue("name", TargetName(A(source, "name")));
                foreach (var declaration in clone.DescendantsAndSelf().Attributes().Where(a => a.IsNamespaceDeclaration).ToArray()) declaration.Remove();
                return clone;
            }).ToArray();
            var wrapperText = "<objects>" + string.Concat(clones.Select(n => n.ToString(SaveOptions.DisableFormatting))) + "</objects>";
            var wrapper = new LexicalXml(wrapperText);
            added = InsertObjectCopies(wrapper, wrapper.Document.Root!.Elements().ToArray(), target.Part, target.Xml, target.Container, layerId, dx, dy, false);
        });
        return added!;
    }
}
