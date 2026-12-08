using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed record StoryApplicableSlideLayout(
    string LayoutId,
    string LayoutName,
    string MasterName,
    string ThemeName)
{
    public override string ToString() => LayoutName;
}

public sealed partial class StoryProject
{
    private sealed record EmptySlideLayoutContext(
        StorySlide Slide,
        PartDocument Part,
        LexicalXml Xml,
        XElement Root,
        XAttribute LayoutAttribute,
        StoryMasterLayoutInventory Current,
        IReadOnlyList<StoryMasterLayoutInventory> Siblings);

    private EmptySlideLayoutContext ResolveEmptySlideLayoutContext(StorySlide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        if (slide.ProjectIdentity != _identity) throw new InvalidOperationException("Choose a slide in this project.");
        var current = Slides.SingleOrDefault(item => item.PartName == slide.PartName && item.Id == slide.Id)
            ?? throw new InvalidOperationException("The selected slide is no longer available.");
        var part = GetPart(current.PartName); var xml = StructuralXmlFor(part); var root = xml.Document.Root!;
        if (root.Name.LocalName != "sld" || A(root, "g") != current.Id)
            throw new NotSupportedException("This slide source does not have one mapped owner.");
        var attributes = root.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration
            && attribute.Name.Namespace == XNamespace.None && attribute.Name.LocalName == "layoutG").ToArray();
        var shapeLists = root.Elements().Where(element => element.Name.LocalName == "shapeLst").ToArray();
        var layerLists = root.Elements().Where(element => element.Name.LocalName == "sldLayerLst").ToArray();
        var triggerLists = root.Elements().Where(element => element.Name.LocalName == "trigLst").ToArray();
        if (attributes.Length != 1 || shapeLists.Length != 1 || shapeLists[0].Elements().Any()
            || layerLists.Length > 1 || layerLists.Any(list => list.Elements().Any())
            || triggerLists.Length > 1 || triggerLists.Any(list => list.Elements().Any()))
            throw new NotSupportedException("Apply Layout is limited to a structurally empty slide with no layers or triggers.");
        var layoutId = attributes[0].Value;
        if (!Guid.TryParseExact(layoutId, "D", out var parsed) || parsed == Guid.Empty)
            throw new NotSupportedException("This slide does not have one mapped layout identity.");
        var inventory = GetMasterLayoutInventory();
        var owners = inventory.Where(item => item.LayoutId.Equals(layoutId, StringComparison.OrdinalIgnoreCase)
            && item.DirectSlideUses.Count(use => use.SlidePartName == current.PartName && use.SlideId == current.Id) == 1).ToArray();
        if (owners.Length != 1) throw new NotSupportedException("This slide's layout ownership is missing or ambiguous.");
        var owner = owners[0];
        var siblings = inventory.Where(item => item.ThemePartName == owner.ThemePartName
                && item.MasterPartName == owner.MasterPartName)
            .GroupBy(item => item.LayoutId, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() == 1).Select(group => group.Single())
            .OrderBy(item => item.LayoutName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.LayoutPartName, StringComparer.Ordinal).ToArray();
        if (siblings.Count(item => item.LayoutId.Equals(layoutId, StringComparison.OrdinalIgnoreCase)) != 1)
            throw new NotSupportedException("This slide's master does not have one closed layout family.");
        return new(current, part, xml, root, attributes[0], owner, siblings);
    }

    public IReadOnlyList<StoryApplicableSlideLayout> GetApplicableLayoutsForEmptySlide(StorySlide slide)
    {
        var context = ResolveEmptySlideLayoutContext(slide);
        return context.Siblings.Where(item => !item.LayoutId.Equals(context.Current.LayoutId, StringComparison.OrdinalIgnoreCase))
            .Select(item => new StoryApplicableSlideLayout(item.LayoutId, item.LayoutName,
                item.MasterName, item.ThemeName)).ToList().AsReadOnly();
    }

    public bool CanApplyLayoutToEmptySlide(StorySlide? slide, string? layoutId)
    {
        if (slide == null || layoutId == null) return false;
        try
        {
            var context = ResolveEmptySlideLayoutContext(slide);
            return context.Siblings.Count(item => item.LayoutId.Equals(layoutId, StringComparison.OrdinalIgnoreCase)) == 1
                && !context.Current.LayoutId.Equals(layoutId, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException)
        {
            return false;
        }
    }

    /// <summary>
    /// Changes only the explicit layoutG attribute of one current empty slide
    /// to another layout with the same exact theme/master owner.
    /// </summary>
    public void ApplyLayoutToEmptySlide(StorySlide slide, string layoutId)
    {
        ArgumentNullException.ThrowIfNull(layoutId);
        var context = ResolveEmptySlideLayoutContext(slide);
        var targets = context.Siblings.Where(item => item.LayoutId.Equals(layoutId, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (targets.Length != 1) throw new NotSupportedException("Choose one proven layout from this slide's current master.");
        if (context.Current.LayoutId.Equals(targets[0].LayoutId, StringComparison.OrdinalIgnoreCase)) return;
        var text = LexicalXml.Apply(context.Xml.Text,
            [context.Xml.Attribute(context.Root, context.LayoutAttribute.Name.LocalName, targets[0].LayoutId)]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [context.Part.Name] = context.Part.Encode(text) },
            new Dictionary<string, byte[]>(), []);
    }
}
