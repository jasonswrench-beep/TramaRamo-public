using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private sealed record SlideNextTransitionTarget(StorySlide Slide, PartDocument Part, LexicalXml Xml,
        XElement Root, XAttribute Attribute, bool UsesNext);

    private SlideNextTransitionTarget ResolveSlideNextTransitionTarget(StorySlide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        if (slide.ProjectIdentity != _identity) throw new InvalidOperationException("Choose a slide in this project.");
        var current = Slides.SingleOrDefault(item => item.PartName == slide.PartName && item.Id == slide.Id)
            ?? throw new InvalidOperationException("The selected slide is no longer available.");
        var part = GetPart(current.PartName); var xml = StructuralXmlFor(part); var root = xml.Document.Root!;
        if (root.Name.LocalName != "sld" || A(root, "g") != current.Id)
            throw new NotSupportedException("This slide source does not have one mapped owner.");
        var matches = root.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration
            && attribute.Name.LocalName == "useNextTrans").ToArray();
        if (matches.Length != 1 || matches[0].Name.Namespace != XNamespace.None || matches[0].Value is not ("true" or "false"))
            throw new NotSupportedException("This slide does not have one direct true/false next-transition attribute.");
        return new(current, part, xml, root, matches[0], matches[0].Value == "true");
    }

    public bool CanEditSlideNextTransitionUse(StorySlide? slide)
    {
        if (slide == null) return false;
        try { _ = ResolveSlideNextTransitionTarget(slide); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return false; }
    }

    public void SetSlideUsesNextTransition(StorySlide slide, bool useNext)
    {
        var target = ResolveSlideNextTransitionTarget(slide);
        if (target.UsesNext == useNext) return;
        var text = LexicalXml.Apply(target.Xml.Text,
            [target.Xml.Attribute(target.Root, target.Attribute.Name.LocalName, useNext ? "true" : "false")]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) },
            new Dictionary<string, byte[]>(), []);
    }
}
