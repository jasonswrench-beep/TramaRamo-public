using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed record StoryPictureCreationOptions
{
    public string Name { get; init; } = "";
    public double X { get; init; } = 40;
    public double Y { get; init; } = 40;
    public double? Width { get; init; }
    public double? Height { get; init; }
    public bool IsDecorative { get; init; }
}

public sealed partial class StoryProject
{
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public bool CanTransformPicturePixels(StoryObject? item)
    {
        if (item == null) return false;
        try
        {
            var (target, asset) = ResolvePictureReplacementTarget(item);
            var binding = CurrentClipboardImage(asset.Value, target.Part.Name);
            // Pixel transforms need a mapped PNG within the 1 MiB resource limit whose bytes really are PNG. This gate is
            // separate from file replacement, which stays available for JPEG, oversized or mislabeled images.
            return binding != null && binding.PartName.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                && _entrySizes.TryGetValue(binding.PartName, out var bytes)
                && bytes is > 0 and <= StoryImageResourceBundle.MaxBytes
                && GetMediaBytes(binding.PartName) is { } data && data.AsSpan().StartsWith(PngSignature);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
            or IOException or InvalidDataException or System.Xml.XmlException) { return false; }
    }

    public bool CanReplacePictureMedia(StoryObject? item, StoryMedia? media)
    {
        if (item == null || media == null) return false;
        try
        {
            var replacement = ResolvePictureReplacement(item, media);
            return !string.Equals(replacement.Asset.Value, replacement.AssetId, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
            or IOException or InvalidDataException or System.Xml.XmlException) { return false; }
    }

    public void ReplacePictureMedia(StoryObject item, StoryMedia media)
    {
        var replacement = ResolvePictureReplacement(item, media);
        if (string.Equals(replacement.Asset.Value, replacement.AssetId, StringComparison.OrdinalIgnoreCase)) return;
        WritePictureAsset(replacement.Target, replacement.Asset, replacement.AssetId);
    }

    private void WritePictureAsset(StructuralObjects target, XAttribute asset, string assetId)
    {
        var text = LexicalXml.Apply(target.Xml.Text, [target.Xml.Attribute(asset, assetId)]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) },
            new Dictionary<string, byte[]>(), []);
    }

    public bool CanRestoreOpenedPictureImage(StoryObject? item)
    {
        if (item == null) return false;
        try { _ = ResolveOpenedPictureImage(item); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
            or IOException or InvalidDataException or System.Xml.XmlException) { return false; }
    }

    public void RestoreOpenedPictureImage(StoryObject item)
    {
        var (target, asset, openedId) = ResolveOpenedPictureImage(item);
        WritePictureAsset(target, asset, openedId);
    }

    private (StructuralObjects Target, XAttribute Asset, string OpenedId) ResolveOpenedPictureImage(StoryObject item)
    {
        var (target, asset) = ResolvePictureReplacementTarget(item);
        if (!_sourceParts.TryGetValue(target.Part.Name, out var opened))
            throw new NotSupportedException("This picture has no matching object in the opened package.");
        var root = opened.Original.Document.Root!;
        var owner = item.LayerId.Length == 0 ? root : root.Elements(root.Name.Namespace + "sldLayerLst")
            .SelectMany(list => list.Elements()).SingleOrDefault(layer => A(layer, "g") == item.LayerId);
        var shapes = owner?.Elements(root.Name.Namespace + "shapeLst").SingleOrDefault();
        var matches = shapes?.Elements()
            .Where(node => A(node, "g") == item.Id).ToArray();
        if (matches is not { Length: 1 } || matches[0].Name != target.Nodes[0].Name
            || matches[0].Attribute("assetG") is not { } prior
            || !Guid.TryParseExact(A(matches[0], "verG"), "D", out var version) || version == Guid.Empty
            || !string.Equals(A(matches[0], "verG"), A(target.Nodes[0], "verG"), StringComparison.OrdinalIgnoreCase)
            || string.Equals(prior.Value, asset.Value, StringComparison.OrdinalIgnoreCase)
            || CurrentClipboardImage(prior.Value, target.Part.Name) is not { } binding
            || !_sourceEntrySizes.ContainsKey(binding.PartName) || _partOverrides.ContainsKey(binding.PartName))
            throw new NotSupportedException("The opened image is already selected or is unavailable under this picture's original ownership.");
        return (target, asset, prior.Value);
    }

    private (StructuralObjects Target, XAttribute Asset, string AssetId) ResolvePictureReplacement(StoryObject item, StoryMedia media)
    {
        var (target, asset) = ResolvePictureReplacementTarget(item);
        var slide = Slides.Single(s => s.PartName == target.Part.Name);
        var resolved = ResolvePictureMedia(slide, media, item.LayerId);
        return (target, asset, resolved.AssetId);
    }

    public bool CanImportPictureReplacement(StoryObject? item)
    {
        if (item == null) return false;
        try { _ = ResolvePictureReplacementTarget(item); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
            or IOException or InvalidDataException or System.Xml.XmlException) { return false; }
    }

    public void ImportPictureReplacement(StoryObject item, StoryImageResourceBundle bundle)
    {
        ArgumentNullException.ThrowIfNull(bundle);
        if (bundle.ImageCount != 1) throw new ArgumentException("Choose one replacement image.", nameof(bundle));
        var (target, _) = ResolvePictureReplacementTarget(item);
        var slide = Slides.Single(s => s.PartName == target.Part.Name);
        RunTransaction(() =>
        {
            var imported = ImportImageResources(bundle, slide).Single();
            var updatedSlide = Slides.Single(s => s.PartName == slide.PartName && s.Id == slide.Id);
            var objects = item.LayerId.Length == 0 ? updatedSlide.Objects : updatedSlide.Layers.Single(l => l.Id == item.LayerId).Objects;
            ReplacePictureMedia(objects.Single(o => o.Id == item.Id), Media.Single(m => m.PartName == imported.PartName));
        });
    }

    private (StructuralObjects Target, XAttribute Asset) ResolvePictureReplacementTarget(StoryObject item)
    {
        var target = ResolveStructuralObjects([item]);
        var node = target.Nodes.Single();
        var asset = node.Attribute("assetG");
        if (node.Name.LocalName != "pic" || asset == null
            || node.Attributes().Any(a => !a.IsNamespaceDeclaration && (a.Name.Namespace != XNamespace.None
                || a.Name.LocalName is not ("g" or "verG" or "id" or "name" or "state" or "zOrder" or "assetG" or "acc")))
            || node.Elements().Count() != 1 || node.Elements().Single().Name != node.Name.Namespace + "loc"
            || node.Elements().Single().HasElements || node.Elements().Single().Attributes().Any(a =>
                a.Name.Namespace != XNamespace.None || a.Name.LocalName is not ("l" or "t" or "r" or "b"))
            || CurrentClipboardImage(asset.Value, target.Part.Name) == null)
            throw new NotSupportedException("Choose an independent picture with a mapped image and simple geometry.");
        return (target, asset);
    }

    /// <summary>Imports one validated PNG resource and places its picture in one history action.</summary>
    public StoryObject ImportAndPlacePicture(StoryImageResourceBundle bundle, StorySlide slide,
        StoryPictureCreationOptions? options = null, string layerId = "")
    {
        ArgumentNullException.ThrowIfNull(bundle);
        if (bundle.ImageCount != 1) throw new ArgumentException("Choose one image to import and place.", nameof(bundle));
        _ = CreationTarget(slide, layerId);
        StoryObject? picture = null;
        RunTransaction(() =>
        {
            var imported = ImportImageResources(bundle, slide).Single();
            var media = Media.Single(item => item.PartName == imported.PartName);
            picture = CreatePictureFromMedia(slide, media, options, layerId);
        });
        return picture!;
    }

    public bool CanCreatePictureFromMedia(StorySlide? slide, StoryMedia? media, string layerId = "")
    {
        if (slide == null || media == null) return false;
        try { _ = ResolvePictureMedia(slide, media, layerId); return true; }
        catch (Exception e) when (e is ArgumentException or InvalidDataException or InvalidOperationException
            or NotSupportedException or IOException or System.Xml.XmlException) { return false; }
    }

    /// <summary>Creates one picture from an already-owned PNG; no package resource is added or changed.</summary>
    public StoryObject CreatePictureFromMedia(StorySlide slide, StoryMedia media,
        StoryPictureCreationOptions? options = null, string layerId = "")
    {
        options ??= new StoryPictureCreationOptions();
        var resolved = ResolvePictureMedia(slide, media, layerId);
        var (pixelWidth, pixelHeight) = resolved.Dimensions;
        var scale = Math.Min(1, Math.Min(Math.Max(1, CanvasWidth - 80) / pixelWidth,
            Math.Max(1, CanvasHeight - 80) / pixelHeight));
        var width = options.Width ?? (options.Height is double requestedHeight
            ? requestedHeight * pixelWidth / pixelHeight : Math.Max(1, pixelWidth * scale));
        var height = options.Height ?? (options.Width is double requestedWidth
            ? requestedWidth * pixelHeight / pixelWidth : Math.Max(1, pixelHeight * scale));
        ValidatePictureOptions(options, width, height);
        var target = resolved.Target;
        var reserved = _entrySizes.Keys.Where(IsXmlPart).SelectMany(part => GetPart(part).Current(_edits).Descendants().Attributes())
            .Select(attribute => attribute.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string Id() { string id; do { id = Guid.NewGuid().ToString(); } while (!reserved.Add(id)); return id; }
        var names = target.Container.Elements().Select(node => A(node, "name")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        ArgumentNullException.ThrowIfNull(options.Name);
        var name = options.Name.Trim();
        if (name.Length == 0) { var index = 1; do { name = "Picture " + index++; } while (names.Contains(name)); }
        else if (names.Contains(name)) throw new ArgumentException("Choose a picture name that is unique on the target slide or layer.");
        var top = target.Container.Elements().Select(node => Number(node, "zOrder", 0)).DefaultIfEmpty(-1).Max();
        var numericIds = target.Container.Descendants().Select(node => int.TryParse(A(node, "id"), NumberStyles.Integer,
            CultureInfo.InvariantCulture, out var value) ? value : 0).Where(value => value > 0).ToHashSet();
        var numericId = 1;
        while (numericIds.Contains(numericId)) numericId = checked(numericId + 1);
        string N(double value) => value.ToString("0.########", CultureInfo.InvariantCulture);
        var ns = target.Container.Name.Namespace; var id = Id();
        var node = new XElement(ns + "pic", new XAttribute("g", id), new XAttribute("verG", Id()),
            new XAttribute("id", numericId), new XAttribute("name", name), new XAttribute("state", "7"),
            new XAttribute("zOrder", N(top + 1)), new XAttribute("assetG", resolved.AssetId),
            new XAttribute("acc", options.IsDecorative ? "false" : "true"),
            new XElement(ns + "loc", new XAttribute("l", N(options.X)), new XAttribute("t", N(options.Y)),
                new XAttribute("r", N(options.X + width)), new XAttribute("b", N(options.Y + height))));
        ValidateStructuralNode(node);
        var text = LexicalXml.Apply(target.Xml.Text, [target.Xml.AppendChild(target.Container, node.ToString(SaveOptions.DisableFormatting))]);
        StoryObject? added = null;
        RunTransaction(() =>
        {
            ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) }, new Dictionary<string, byte[]>(), []);
            var current = Slides.Single(item => item.PartName == target.Part.Name);
            var objects = layerId.Length == 0 ? current.Objects : current.Layers.Single(layer => layer.Id == layerId).Objects;
            added = objects.Single(item => item.Id == id);
        });
        return added!;
    }

    private (string AssetId, (double Width, double Height) Dimensions, (PartDocument Part, LexicalXml Xml, XElement Container) Target) ResolvePictureMedia(
        StorySlide slide, StoryMedia media, string layerId)
    {
        ArgumentNullException.ThrowIfNull(slide); ArgumentNullException.ThrowIfNull(media);
        var current = Media.Where(item => item.PartName == media.PartName).ToArray();
        if (current.Length != 1 || !ReferenceEquals(current[0], media) || media.Size is < 1 or > StoryImageResourceBundle.MaxBytes
            || !media.PartName.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("Choose one current project-owned PNG media item.");
        var root = _story.Current(_edits).Root!;
        var registries = root.Elements().Where(element => element.Name.LocalName == "mediaLst").ToArray();
        if (registries.Length != 1 || registries[0].Name != root.Name.Namespace + "mediaLst")
            throw new NotSupportedException("The project media registry is ambiguous.");
        var declarations = registries[0].Elements(root.Name.Namespace + "media").Where(element =>
            A(element, "type") == "Png" && NamedImageResource(A(element, "g")) == media.PartName).ToArray();
        if (declarations.Length != 1)
            throw new NotSupportedException("The selected PNG has ambiguous or unsupported registry ownership.");
        var assetId = A(declarations[0], "g");
        if (!Guid.TryParseExact(assetId, "D", out var assetGuid) || assetGuid == Guid.Empty)
            throw new NotSupportedException("The selected PNG has no supported project identity.");
        var target = CreationTarget(slide, layerId);
        var bytes = GetMediaBytes(media.PartName) ?? throw new InvalidDataException("The selected PNG bytes are missing.");
        var dimensions = ReadPngDimensions(bytes);
        var declaration = new XElement(declarations[0]);
        foreach (var attribute in declaration.DescendantsAndSelf().Attributes().Where(attribute => attribute.IsNamespaceDeclaration).ToArray()) attribute.Remove();
        foreach (var whitespace in declaration.DescendantNodes().OfType<XText>().Where(text => text.Parent?.HasElements == true && string.IsNullOrWhiteSpace(text.Value)).ToArray()) whitespace.Remove();
        var expected = new XElement(declaration.Name, new XAttribute("g", assetId), new XAttribute("type", "Png"));
        var checksum = Child(declarations[0], "md5Checksum");
        if (checksum != null)
        {
            var declaredHash = Child(checksum, "stream")?.Value;
            if (!string.Equals(declaredHash, Convert.ToHexString(MD5.HashData(bytes)), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The selected PNG checksum does not match its bytes.");
            expected.Add(new XElement(declaration.Name.Namespace + "md5Checksum",
                new XElement(declaration.Name.Namespace + "stream", declaredHash)));
        }
        if (!XNode.DeepEquals(declaration, expected))
            throw new NotSupportedException("The selected PNG registry declaration contains unsupported ownership metadata.");
        if (CurrentClipboardImage(assetId, target.Part.Name) is not { } binding || binding.PartName != media.PartName)
            throw new NotSupportedException("The target slide does not own a relationship to this PNG. Import it on this slide first.");
        return (assetId, dimensions, target);
    }

    private static (double Width, double Height) ReadPngDimensions(byte[] bytes)
    {
        StoryPortablePng.Validate(bytes);
        if (bytes.Length < 24) throw new InvalidDataException("The selected PNG header is incomplete.");
        return (BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16, 4)), BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20, 4)));
    }

    private static void ValidatePictureOptions(StoryPictureCreationOptions options, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(options.Name); System.Xml.XmlConvert.VerifyXmlChars(options.Name);
        if (options.Name.Length > 255) throw new ArgumentException("Use a picture name up to 255 characters.");
        var geometry = new[] { options.X, options.Y, width, height, options.X + width, options.Y + height };
        if (geometry.Any(value => !double.IsFinite(value) || Math.Abs(value) > 100000) || width < 1 || height < 1)
            throw new ArgumentException("Use finite picture coordinates within 100000 pixels and dimensions of at least one pixel.");
    }
}
