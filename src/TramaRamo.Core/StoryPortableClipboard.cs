using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private sealed record PortableObject(string SourceId, StoryObjectCreationOptions Options, double Duration, double SourceOrder, PortableRichText Text);
    // Explicit system family names only: no theme tokens, font GUIDs, embedded
    // font registrations, URI font sources, or arbitrary style expressions.
    private static readonly HashSet<string> PortableFontFamilies = new(StringComparer.Ordinal)
        { "Arial", "Calibri", "Times New Roman", "Verdana", "Tahoma", "Georgia", "Courier New", "Trebuchet MS", "Segoe UI" };

    // Successful proofs depend only on the immutable selected snapshot, never
    // on an open source project or a destination model. Weak keys release old
    // clipboard plans rather than retaining a succession of large payloads.
    private static readonly ConditionalWeakTable<StoryObjectClipboard, PortableObject[]> PortableClipboardPlans = new();
    private static PortableObject[] PortableClipboardObjects(StoryObjectClipboard data) =>
        PortableClipboardPlans.GetValue(data, static snapshot => ValidatePortableClipboardObjects(snapshot));

    private static PortableObject[] ValidatePortableClipboardObjects(StoryObjectClipboard data)
    {
        var result = new List<PortableObject>();
        var identities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var richRecords = 100000;
        foreach (var node in data.Nodes.Where(n => n.Name.LocalName is not ("pic" or "picture" or "image"))
            .OrderBy(n => Number(n, "zOrder", 0)).ThenBy(data.Source.Index))
        {
            var type = node.Name.LocalName switch
            {
                "textBox" => StoryNewObjectType.TextBox, "rect" => StoryNewObjectType.Rectangle,
                "roundRect" => StoryNewObjectType.RoundedRectangle, "oval" => StoryNewObjectType.Oval,
                _ => throw new NotSupportedException("This object is outside the closed cross-project text/basic-shape contract.")
            };
            var location = Child(node, "loc");
            var richText = ReadPortableRichText(node, ref richRecords);
            var background = Child(node, "bG");
            string Color(string fill) => "#" + A(Child(Child(Child(background, fill), "clr"), "srgbClr"), "val");
            var options = new StoryObjectCreationOptions
            {
                Type = type, Name = A(node, "name"), Text = richText.PlainText,
                X = Number(location, "l", double.NaN), Y = Number(location, "t", double.NaN),
                Width = Number(location, "r", double.NaN) - Number(location, "l", double.NaN),
                Height = Number(location, "b", double.NaN) - Number(location, "t", double.NaN),
                FontFamily = richText.ResizeFontFamily, FontSize = double.Parse(richText.ResizeFontSize, CultureInfo.InvariantCulture), TextColor = "#102037",
                FillColor = type == StoryNewObjectType.TextBox ? "#D6EEEC" : Color("solidFill"),
                StrokeColor = type == StoryNewObjectType.TextBox ? "#236E69" : Color("solidLine"), IsDecorative = A(node, "acc") == "false"
            };
            ValidateCreationOptions(options);
            if (!PortableFontFamilies.Contains(options.FontFamily))
                throw new NotSupportedException("This font requires a separate cross-project font ownership contract.");
            var timing = Child(node, "tmProps"); var textTiming = Child(Child(node, "tmCtxLst"), "txtTmCtx");
            var sourceIds = new[] { A(node, "g"), A(node, "verG"), A(timing, "g"), A(timing, "verG"), A(textTiming, "g"), A(textTiming, "verG") };
            if (sourceIds.Any(id => !Guid.TryParseExact(id, "D", out var parsed) || parsed == Guid.Empty || !identities.Add(id)))
                throw new NotSupportedException("Portable objects require distinct owned object and timing GUIDs.");
            var duration = Number(timing, "min", double.NaN); var order = Number(node, "zOrder", double.NaN);
            var canvas = Child(node, "sldSz"); var width = Number(canvas, "w", double.NaN); var height = Number(canvas, "h", double.NaN);
            if (!int.TryParse(A(node, "id"), NumberStyles.None, CultureInfo.InvariantCulture, out var numericId) || numericId < 1
                || !double.IsFinite(duration) || duration is <1 or >86400000 || !double.IsFinite(order) || Math.Abs(order) > 100000000
                || !double.IsFinite(width) || !double.IsFinite(height) || width is <1 or >100000 || height is <1 or >100000)
                throw new NotSupportedException("Portable object timing, order or source geometry is not mapped.");
            var queue = new Queue<string>(sourceIds);
            // The rich text and resize values below come from the source verbatim, so the scale passed here does not affect the check.
            var expected = BuildIndependentObject(options, node.Name.Namespace, queue.Dequeue, numericId, options.Name, order, duration, width, height, 1);
            ApplyPortableRichText(expected, richText, false);
            var actual = new XElement(node);
            // Namespace declarations bind names; they are not project resources.
            // All element/attribute expanded names and all payload remain checked.
            foreach (var declaration in actual.DescendantsAndSelf().Attributes().Where(a => a.IsNamespaceDeclaration).ToArray()) declaration.Remove();
            if (!XNode.DeepEquals(actual, expected))
                throw new NotSupportedException("This object has formatting, metadata or references outside the closed cross-project contract. Its source is preserved.");
            result.Add(new(A(node, "g"), options, duration, order, richText));
        }
        return result.ToArray();
    }

    private (PartDocument Part, LexicalXml Xml, XElement Container) PortableClipboardTarget(StoryObjectClipboard data, StorySlide slide, string layerId)
    {
        if (data.ImageResources != null)
        {
            ValidatePortablePictureClipboard(data);
            var mixedPlan = PortableClipboardObjects(data);
            var mixedTarget = mixedPlan.Length == 0 ? ObjectInsertionTarget(slide, layerId) : CreationTarget(slide, layerId);
            if (mixedPlan.Length > 0 && mixedTarget.Container.Name.Namespace != XNamespace.None)
                throw new NotSupportedException("Mixed portable pictures and factory objects require one unqualified destination object namespace.");
            var ownedIds = data.Nodes.SelectMany(node => node.DescendantsAndSelf().Where(element => ReferenceEquals(element, node) || IsOwnedTiming(element, node)))
                .SelectMany(element => element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration && attribute.Name.Namespace == XNamespace.None
                    && attribute.Name.LocalName is "g" or "verG" && attribute.Value.Length > 0 && !IsEmptySourceId(attribute.Value)))
                .Select(attribute => attribute.Value).ToArray();
            if (ownedIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() != ownedIds.Length)
                throw new NotSupportedException("Mixed portable objects require distinct source-owned identities across the complete selection.");
            var mixedNumericId = mixedTarget.Container.Elements().Select(n => int.TryParse(A(n, "id"), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0).DefaultIfEmpty(0).Max();
            var mixedOrder = mixedTarget.Container.Elements().Select(n => Number(n, "zOrder", 0)).DefaultIfEmpty(-1).Max();
            if (mixedNumericId > int.MaxValue - data.Nodes.Length || mixedOrder + data.Nodes.Length > 100000000)
                throw new NotSupportedException("The target has no remaining portable numeric IDs or stacking positions.");
            return mixedTarget;
        }
        var plan = PortableClipboardObjects(data);
        var target = CreationTarget(slide, layerId);
        var numericId = target.Container.Elements().Select(n => int.TryParse(A(n, "id"), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0).DefaultIfEmpty(0).Max();
        var order = target.Container.Elements().Select(n => Number(n, "zOrder", 0)).DefaultIfEmpty(-1).Max();
        if (numericId > int.MaxValue - plan.Length || order + plan.Length > 100000000)
            throw new NotSupportedException("The target has no remaining portable numeric IDs or stacking positions.");
        return target;
    }

    private IReadOnlyList<StoryObject> PastePortableObjects(StoryObjectClipboard data, StorySlide slide, string layerId, double dx, double dy)
    {
        if (data.ImageResources != null) return PastePortablePictures(data, slide, layerId, dx, dy);
        var plan = PortableClipboardObjects(data);
        var target = PortableClipboardTarget(data, slide, layerId);
        var order = target.Container.Elements().Select(n => Number(n, "zOrder", 0)).DefaultIfEmpty(-1).Max();
        if (Math.Abs(order) > 100000000 || order + plan.Length > 100000000)
            throw new NotSupportedException("The target stacking order is outside the portable range.");
        var numericId = target.Container.Elements().Select(n => int.TryParse(A(n, "id"), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0).DefaultIfEmpty(0).Max();
        var reserved = _entrySizes.Keys.Where(IsXmlPart).SelectMany(name => GetPart(name).Current(_edits).Descendants().Attributes())
            .Select(a => a.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Never reuse even a source GUID which is absent from the destination.
        reserved.UnionWith(data.Nodes.SelectMany(n => n.DescendantsAndSelf()).Attributes().Select(a => a.Value));
        string Id() { string id; do { id = Guid.NewGuid().ToString(); } while (!reserved.Add(id)); return id; }
        var names = target.Container.Elements().Select(n => A(n, "name")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var additions = new List<string>(); var ids = new List<string>();
        foreach (var item in plan)
        {
            var options = item.Options with { X = item.Options.X + dx, Y = item.Options.Y + dy };
            ValidateCreationOptions(options);
            var stem = options.Name.Trim(); if (stem.Length == 0) stem = "Object";
            if (!data.IsCut) stem = stem[..Math.Min(stem.Length, 250)] + " copy";
            var name = stem; var suffix = 2;
            while (!names.Add(name))
            {
                var ending = " " + (suffix++).ToString(CultureInfo.InvariantCulture);
                name = stem[..Math.Min(stem.Length, 255 - ending.Length)] + ending;
            }
            var node = BuildIndependentObject(options, target.Container.Name.Namespace, Id, checked(++numericId), name, ++order,
                item.Duration, CanvasWidth, CanvasHeight, FontScale);
            ApplyPortableRichText(node, ScaleForPaste(item.Text, data), true);
            ValidateStructuralNode(node); ids.Add(A(node, "g")); additions.Add(node.ToString(SaveOptions.DisableFormatting));
        }
        var text = LexicalXml.Apply(target.Xml.Text, [target.Xml.AppendChild(target.Container, string.Concat(additions))]);
        IReadOnlyList<StoryObject>? added = null;
        RunTransaction(() =>
        {
            ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
            var current = Slides.Single(s => s.PartName == target.Part.Name);
            var objects = layerId.Length == 0 ? current.Objects : current.Layers.Single(l => l.Id == layerId).Objects;
            added = ids.Select(id => objects.Single(o => o.Id == id)).ToArray();
        });
        return added!;
    }
}
