using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace TramaRamo.Core;

internal readonly record struct TextPatch(int Start, int Length, string Replacement);
internal readonly record struct Slot(string Part, int Start, int Length);
internal sealed class ElementSpan
{
    public int Start;
    public int StartEnd;
    public int ContentEnd;
    public int End;
    public bool IsEmpty;
}

// Tracks lexical spans so an edit never serializes the surrounding authoring XML.
internal sealed class LexicalXml
{
    private static readonly Regex Tokens = new("<!--.*?-->|<!\\[CDATA\\[.*?\\]\\]>|<\\?.*?\\?>|<(?:\"[^\"]*\"|'[^']*'|[^'\">])*>", RegexOptions.Singleline, TimeSpan.FromSeconds(5));
    private static readonly Regex Name = new("^<(/?)([A-Za-z_][\\w.:-]*)", RegexOptions.None, TimeSpan.FromSeconds(1));
    private static readonly Regex Attrs = new("(?<n>[A-Za-z_][\\w.:-]*)\\s*=\\s*(?<q>[\"'])(?<v>.*?)\\k<q>", RegexOptions.Singleline, TimeSpan.FromSeconds(2));
    public string Text { get; }
    public XDocument Document { get; }
    public XElement[] Elements { get; }
    public ElementSpan[] Spans { get; }
    private readonly Dictionary<XElement, int> _indices;

    public LexicalXml(string text)
    {
        Text = text;
        Document = Parse(text);
        Elements = Document.Root!.DescendantsAndSelf().ToArray();
        var spans = new List<ElementSpan>();
        var names = new List<string>();
        var stack = new Stack<ElementSpan>();
        foreach (Match match in Tokens.Matches(text))
        {
            if (match.Value.StartsWith("<!") || match.Value.StartsWith("<?")) continue;
            var name = Name.Match(match.Value);
            if (!name.Success) throw new InvalidDataException("Unsupported XML tag syntax.");
            if (name.Groups[1].Value == "/")
            {
                if (stack.Count == 0) throw new InvalidDataException("Unbalanced XML tags.");
                var node = stack.Pop();
                node.ContentEnd = match.Index;
                node.End = match.Index + match.Length;
                continue;
            }
            var span = new ElementSpan { Start = match.Index, StartEnd = match.Index + match.Length, IsEmpty = match.Value.EndsWith("/>", StringComparison.Ordinal) };
            if (span.IsEmpty) span.ContentEnd = span.End = span.StartEnd;
            else stack.Push(span);
            spans.Add(span);
            names.Add(name.Groups[2].Value.Split(':')[^1]);
        }
        if (stack.Count != 0 || spans.Count != Elements.Length) throw new InvalidDataException("XML structure cannot be safely mapped for editing.");
        for (var i = 0; i < names.Count; i++)
            if (names[i] != Elements[i].Name.LocalName) throw new InvalidDataException("XML element mapping is ambiguous.");
        Spans = spans.ToArray();
        _indices = Elements.Select((e, i) => (e, i)).ToDictionary(x => x.e, x => x.i);
    }

    public int Index(XElement element) => _indices[element];
    public TextPatch Attribute(XElement element, string attribute, string value)
    {
        var span = Spans[Index(element)];
        var raw = Text[span.Start..span.StartEnd];
        foreach (Match match in Attrs.Matches(raw))
        {
            if (match.Groups["n"].Value != attribute) continue;
            var field = match.Groups["v"];
            var quote = match.Groups["q"].Value;
            return new TextPatch(span.Start + field.Index, field.Length, EscapeAttribute(value, quote));
        }
        throw new NotSupportedException($"This object's {attribute} attribute is not present; adding it is not supported yet.");
    }

    public TextPatch Content(XElement element, string value)
    {
        var span = Spans[Index(element)];
        if (span.IsEmpty) throw new NotSupportedException("This empty XML element cannot be safely expanded in this version.");
        return new TextPatch(span.StartEnd, span.ContentEnd - span.StartEnd, EscapeText(value));
    }

    public string RawElement(XElement element)
    {
        var span = Spans[Index(element)];
        return Text[span.Start..span.End];
    }

    public TextPatch RemoveElement(XElement element)
    {
        if (element.Parent == null) throw new NotSupportedException("The XML root cannot be removed by an object action.");
        var span = Spans[Index(element)];
        return new TextPatch(span.Start, span.End - span.Start, "");
    }

    public TextPatch AppendChild(XElement parent, string xml)
    {
        var span = Spans[Index(parent)];
        if (!span.IsEmpty) return new TextPatch(span.ContentEnd, 0, xml);
        var tag = Text[span.Start..span.StartEnd];
        var name = Name.Match(tag).Groups[2].Value;
        return new TextPatch(span.StartEnd - 2, 2, ">" + xml + "</" + name + ">");
    }

    public TextPatch Attribute(XAttribute attribute, string value)
    {
        var element = attribute.Parent ?? throw new InvalidDataException("The attribute has no source owner.");
        var span = Spans[Index(element)];
        foreach (Match match in Attrs.Matches(Text[span.Start..span.StartEnd]))
        {
            var rawName = match.Groups["n"].Value;
            var colon = rawName.IndexOf(':');
            var name = colon < 0 ? XName.Get(rawName) : (element.GetNamespaceOfPrefix(rawName[..colon]) ?? XNamespace.None) + rawName[(colon + 1)..];
            if (name != attribute.Name) continue;
            var field = match.Groups["v"];
            return new TextPatch(span.Start + field.Index, field.Length, EscapeAttribute(value, match.Groups["q"].Value));
        }
        throw new InvalidDataException("The source attribute cannot be mapped safely.");
    }

    public TextPatch AddUnqualifiedAttribute(XElement element, string attribute, string value)
    {
        if (string.IsNullOrWhiteSpace(attribute)) throw new ArgumentException("An attribute name is required.", nameof(attribute));
        XmlConvert.VerifyNCName(attribute);
        if (element.Attributes().Any(item => !item.IsNamespaceDeclaration && item.Name.LocalName == attribute))
            throw new InvalidDataException($"The source element already has an {attribute} attribute.");
        var span = Spans[Index(element)];
        var insertion = span.StartEnd - (span.IsEmpty ? 2 : 1);
        if (insertion <= span.Start || insertion >= Text.Length || Text[insertion] is not ('/' or '>'))
            throw new InvalidDataException("The source start tag cannot accept a safe attribute insertion.");
        return new TextPatch(insertion, 0, " " + attribute + "=\"" + EscapeAttribute(value) + "\"");
    }

    public string RawContent(XElement element)
    {
        var s = Spans[Index(element)];
        if (s.IsEmpty) return "";
        var content = Text[s.StartEnd..s.ContentEnd];
        if (content.Contains("<![CDATA[", StringComparison.Ordinal)) return element.Value;
        return System.Net.WebUtility.HtmlDecode(content);
    }

    public static XDocument Parse(string value)
    {
        using var reader = XmlReader.Create(new StringReader(value), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 64 * 1024 * 1024 });
        return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
    }
    public static string EscapeText(string value) => value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\r", "&#xD;");
    public static string EscapeAttribute(string value, string quote = "\"") => EscapeText(value).Replace(quote, quote == "\"" ? "&quot;" : "&apos;").Replace("\n", "&#xA;").Replace("\t", "&#x9;");
    public static string Apply(string source, IEnumerable<TextPatch> patches)
    {
        var ordered = patches.OrderByDescending(x => x.Start).ToList();
        var previous = source.Length + 1;
        foreach (var patch in ordered)
        {
            if (patch.Start < 0 || patch.Start + patch.Length > source.Length || patch.Start + patch.Length > previous) throw new InvalidDataException("Overlapping XML edits were rejected.");
            source = source.Remove(patch.Start, patch.Length).Insert(patch.Start, patch.Replacement);
            previous = patch.Start;
        }
        return source;
    }
}
