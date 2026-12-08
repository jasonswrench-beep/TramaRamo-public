using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private sealed record SlideNotesTarget(StorySlide Slide, PartDocument Part, LexicalXml Xml, XElement Note);

    private SlideNotesTarget ResolveSlideNotesTarget(StorySlide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        if (slide.ProjectIdentity != _identity) throw new InvalidOperationException("Choose a slide in this project.");
        var current = Slides.SingleOrDefault(item => item.PartName == slide.PartName && item.Id == slide.Id)
            ?? throw new InvalidOperationException("The selected slide is no longer available.");
        var part = GetPart(current.PartName); var xml = StructuralXmlFor(part); var root = xml.Document.Root!;
        if (root.Name.LocalName != "sld" || A(root, "g") != current.Id)
            throw new NotSupportedException("This slide source does not have one mapped owner.");
        var notes = root.Elements().Where(element => element.Name.LocalName is "note" or "notes").ToArray();
        if (notes.Length != 1 || notes[0].Name.Namespace != root.Name.Namespace || notes[0].HasAttributes
            || notes[0].Nodes().Any(node => node.GetType() != typeof(XText)))
            throw new NotSupportedException("This slide does not have one direct plain notes element.");
        _ = notes[0].IsEmpty ? xml.AppendChild(notes[0], "") : xml.Content(notes[0], notes[0].Value);
        if (xml.RawElement(notes[0]).Contains("<![CDATA[", StringComparison.Ordinal))
            throw new NotSupportedException("CDATA notes remain read-only in this version.");
        return new(current, part, xml, notes[0]);
    }

    private static string ValidateSlideNotes(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length > 32768 || Encoding.UTF8.GetByteCount(value) > 131072)
            throw new ArgumentException("Slide notes can contain up to 32,768 characters and 128 KiB of UTF-8 text.");
        XmlConvert.VerifyXmlChars(value);
        return value;
    }

    public bool CanEditSlideNotes(StorySlide? slide)
    {
        if (slide == null) return false;
        try { _ = ResolveSlideNotesTarget(slide); return true; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException
                   or InvalidDataException or IOException or XmlException) { return false; }
    }

    /// <summary>Changes only one existing direct plain note/notes element's text content.</summary>
    public void UpdateSlideNotes(StorySlide slide, string value)
    {
        var target = ResolveSlideNotesTarget(slide); var validated = ValidateSlideNotes(value);
        if (target.Note.Value == validated) return;
        var patch = target.Note.IsEmpty
            ? target.Xml.AppendChild(target.Note, LexicalXml.EscapeText(validated))
            : target.Xml.Content(target.Note, validated);
        var text = LexicalXml.Apply(target.Xml.Text, [patch]);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [target.Part.Name] = target.Part.Encode(text) },
            new Dictionary<string, byte[]>(), []);
    }
}
