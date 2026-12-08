using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed record StorySlideRevisitModeEvidence(
    string SlidePartName,
    string SlideId,
    string SlideName,
    string SceneName,
    string SourceToken);

public sealed partial class StoryProject
{
    /// <summary>
    /// Returns one detached exact direct resetMode token without assigning a
    /// user-facing revisit semantic. Unsupported source remains absent.
    /// </summary>
    public StorySlideRevisitModeEvidence? GetSlideRevisitModeEvidence(StorySlide? slide)
    {
        if (slide == null || slide.ProjectIdentity != _identity) return null;
        try
        {
            var current = Slides.SingleOrDefault(item => item.PartName == slide.PartName && item.Id == slide.Id);
            if (current == null) return null;
            var root = GetPart(current.PartName).Current(_edits).Root;
            if (root == null || root.Name.LocalName != "sld" || A(root, "g") != current.Id) return null;
            var matches = root.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration
                && attribute.Name.LocalName == "resetMode").ToArray();
            if (matches.Length != 1 || matches[0].Name.Namespace != XNamespace.None
                || !IsClosedRevisitToken(matches[0].Value)) return null;
            return new StorySlideRevisitModeEvidence(current.PartName, current.Id, current.Name,
                current.SceneName, matches[0].Value);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or System.Xml.XmlException) { return null; }
    }

    private static bool IsClosedRevisitToken(string token)
    {
        if (token.Length is < 1 or > 32 || !AsciiLetter(token[0])) return false;
        return token.Skip(1).All(character => AsciiLetter(character) || character is >= '0' and <= '9' or '_' or '-');
        static bool AsciiLetter(char character) => character is >= 'A' and <= 'Z' or >= 'a' and <= 'z';
    }
}
