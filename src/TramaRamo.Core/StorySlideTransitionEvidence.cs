using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed record StorySlideTransitionEvidence(
    string SlidePartName,
    string SlideId,
    string SlideName,
    string SceneName,
    string TransitionElementXml,
    int TransitionAttributeCount,
    int TransitionChildCount,
    string? ZoomDurationSourceToken);

public sealed partial class StoryProject
{
    /// <summary>
    /// Returns bounded exact source evidence for one direct transition element
    /// without interpreting its type, duration or playback behavior.
    /// </summary>
    public StorySlideTransitionEvidence? GetSlideTransitionEvidence(StorySlide? slide)
    {
        if (slide == null || slide.ProjectIdentity != _identity) return null;
        try
        {
            var current = Slides.SingleOrDefault(item => item.PartName == slide.PartName && item.Id == slide.Id);
            if (current == null) return null;
            var part = GetPart(current.PartName); var xml = StructuralXmlFor(part); var root = xml.Document.Root;
            if (root == null || root.Name.LocalName != "sld" || A(root, "g") != current.Id) return null;
            var transitions = root.Elements().Where(element => element.Name.LocalName == "trans").ToArray();
            if (transitions.Length != 1 || transitions[0].Name.Namespace != root.Name.Namespace) return null;
            var transition = transitions[0];
            if (transition.DescendantsAndSelf().Count() > 1024 || transition.Attributes().Count() > 256
                || transition.DescendantsAndSelf().Any(element => element.Attributes().Count() > 256)) return null;
            var raw = xml.RawElement(transition);
            if (raw.Length > 65536 || raw.IndexOf('\0') >= 0) return null;
            var durationAttributes = root.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration
                && attribute.Name.LocalName == "zoomTransDur").ToArray();
            string? duration = null;
            if (durationAttributes.Length > 0)
            {
                if (durationAttributes.Length != 1 || durationAttributes[0].Name.Namespace != XNamespace.None
                    || !IsClosedTransitionToken(durationAttributes[0].Value)) return null;
                duration = durationAttributes[0].Value;
            }
            return new StorySlideTransitionEvidence(current.PartName, current.Id, current.Name, current.SceneName,
                raw, transition.Attributes().Count(), transition.Elements().Count(), duration);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return null; }
    }

    private static bool IsClosedTransitionToken(string token) => token.Length is >= 1 and <= 32
        && token.All(character => character is >= '0' and <= '9' or '.' or '-' or '+');
}
