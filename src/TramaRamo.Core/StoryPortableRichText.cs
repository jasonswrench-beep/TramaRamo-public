using System.Globalization;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private sealed record PortableRichText(string SourceText, string SourceFormattedText, string PlainText,
        string TransferText, string TransferFormattedText, string ResizeFontFamily, string ResizeFontSize);

    private static PortableRichText ReadPortableRichText(XElement node, ref int remainingRecords)
    {
        var source = Child(node, "text")?.Value ?? "";
        var formatted = Child(node, "fmtText")?.Value ?? "";
        var plain = Child(node, "plain")?.Value ?? "";
        var rich = ValidatePortableRichDocument(source, ref remainingRecords);
        var mirror = ValidatePortableRichDocument(formatted, ref remainingRecords);
        if (!XNode.DeepEquals(WithoutFormattingWhitespace(rich), WithoutFormattingWhitespace(mirror))
            || RichTextEditing.Normalize(RichTextEditing.Text(rich)) != RichTextEditing.Normalize(plain))
            throw new NotSupportedException("Cross-project rich text requires matching authored, formatted and plain-text mirrors.");
        var resize = Child(node, "resize");
        var family = A(resize, "fontNm"); var size = A(resize, "fontSz");
        if (!PortableFontFamilies.Contains(family) || !PortableFontSize(size))
            throw new NotSupportedException("The object's fallback font needs explicit mapped ownership.");
        // A missing optional flag in the independent factory schema means its
        // known default. Materialize that default in the destination so another
        // project's styles cannot supply underline/strikeout/elevation.
        string ExplicitDefaults(XDocument document)
        {
            var copy = new XDocument(document);
            foreach (var style in copy.Descendants("Span").Elements("Style"))
            {
                if (style.Attribute("FontIsUnderline") == null) style.SetAttributeValue("FontIsUnderline", "False");
                if (style.Attribute("FontIsStrikeout") == null) style.SetAttributeValue("FontIsStrikeout", "False");
                if (style.Attribute("Elevation") == null) style.SetAttributeValue("Elevation", "Normal");
            }
            return copy.ToString(SaveOptions.DisableFormatting);
        }
        return new(source, formatted, plain, ExplicitDefaults(rich), ExplicitDefaults(mirror), family, size);
    }

    private static bool PortableFontSize(string size) => double.TryParse(size, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
        && double.IsFinite(value) && value is >=1 and <=500;

    private static XDocument ValidatePortableRichDocument(string raw, ref int remainingRecords)
    {
        var document = LexicalXml.Parse(raw); // DTD prohibited; no resolver.
        var records = document.Descendants().Sum(e => 1 + e.Attributes().Count());
        if (records > remainingRecords) throw new NotSupportedException("Portable rich text exceeds the 100000 embedded XML record limit.");
        remainingRecords -= records;
        static bool Whitespace(XNode n) => n is XText t && n is not XCData && string.IsNullOrWhiteSpace(t.Value);
        static void Children(XContainer owner, params string[] names)
        {
            if (owner.Nodes().Any(n => n is XElement e ? e.Name.Namespace != XNamespace.None || !names.Contains(e.Name.LocalName, StringComparer.Ordinal) : !Whitespace(n)))
                throw new NotSupportedException("This rich-text document contains unmapped structure, metadata or embedded content.");
        }
        static void Attributes(XElement element, string[] required, params string[] optional)
        {
            if (element.Attributes().Any(a => a.Name.Namespace != XNamespace.None || !required.Concat(optional).Contains(a.Name.LocalName, StringComparer.Ordinal))
                || required.Any(name => element.Attribute(name) == null))
                throw new NotSupportedException("Portable rich text requires explicit mapped formatting attributes.");
        }
        Children(document, "Document");
        var root = document.Root ?? throw new NotSupportedException("The rich-text document has no root.");
        if (root.Name != XName.Get("Document")) throw new NotSupportedException("The rich-text namespace is not mapped for transfer.");
        Attributes(root, []); Children(root, "Content");
        if (root.Elements().Count() != 1) throw new NotSupportedException("The rich-text content owner is ambiguous.");
        var content = root.Element("Content")!; Attributes(content, []); Children(content, "Block");
        if (!content.HasElements) throw new NotSupportedException("Portable text needs an explicit paragraph.");
        foreach (var block in content.Elements("Block"))
        {
            Attributes(block, []); Children(block, "Style", "Span");
            if (block.Elements("Style").Count() != 1 || !block.Elements("Span").Any() || block.Elements().First().Name != XName.Get("Style"))
                throw new NotSupportedException("Portable paragraphs need one leading style and explicit spans.");
            var paragraphStyle = block.Element("Style")!;
            Attributes(paragraphStyle, ["Justification"]); Children(paragraphStyle);
            if (A(paragraphStyle, "Justification") is not ("Left" or "Center" or "Right" or "Justify"))
                throw new NotSupportedException("This paragraph alignment is not mapped for transfer.");
            foreach (var span in block.Elements("Span"))
            {
                Attributes(span, ["Text"]); Children(span, "Style");
                if (span.Elements().Count() != 1) throw new NotSupportedException("Portable spans need one explicit style.");
                var style = span.Element("Style")!;
                Attributes(style, ["FontFamily", "FontSize", "FontIsBold", "FontIsItalic", "ForegroundColor"], "FontIsUnderline", "FontIsStrikeout", "Elevation");
                Children(style);
                var color = A(style, "ForegroundColor");
                if (!PortableFontFamilies.Contains(A(style, "FontFamily")) || !PortableFontSize(A(style, "FontSize"))
                    || color.Length is not (7 or 9) || color[0] != '#' || color.Skip(1).Any(c => !Uri.IsHexDigit(c))
                    || style.Attributes().Where(a => a.Name.LocalName.StartsWith("FontIs", StringComparison.Ordinal)).Any(a => a.Value is not ("True" or "False"))
                    || style.Attribute("Elevation") is XAttribute elevation && elevation.Value != "Normal")
                    throw new NotSupportedException("A rich-text run uses inherited, theme, font or appearance data outside the portable contract.");
            }
        }
        return document;
    }

    private static XDocument WithoutFormattingWhitespace(XDocument source)
    {
        var copy = new XDocument(source);
        foreach (var text in copy.DescendantNodes().OfType<XText>().Where(t => t is not XCData && string.IsNullOrWhiteSpace(t.Value)).ToArray()) text.Remove();
        return copy;
    }

    // Rich-text FontSize is stored in the source project's units. When the source and target show sizes with different
    // scales (legacy/modern font scaling or slide width), convert so the pasted text keeps its shown size.
    // resize/@fontSz already holds the shown size and is left unchanged. Clipboards without a recorded scale paste unchanged.
    private PortableRichText ScaleForPaste(PortableRichText text, StoryObjectClipboard data)
    {
        if (data.SourceFontScale is not double source || Math.Abs(source - FontScale) < 1e-9) return text;
        var factor = source / FontScale;
        string Scale(string xml) => System.Text.RegularExpressions.Regex.Replace(xml, "(\\bFontSize=)(\"|')([^\"']*)\\2", match =>
            double.TryParse(match.Groups[3].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value)
                ? match.Groups[1].Value + match.Groups[2].Value + Math.Round(value * factor, 6).ToString("0.########", CultureInfo.InvariantCulture) + match.Groups[2].Value
                : match.Value);
        return text with { TransferText = Scale(text.TransferText), TransferFormattedText = Scale(text.TransferFormattedText) };
    }

    private static void ApplyPortableRichText(XElement node, PortableRichText text, bool transfer)
    {
        Child(node, "text")!.Value = transfer ? text.TransferText : text.SourceText;
        Child(node, "fmtText")!.Value = transfer ? text.TransferFormattedText : text.SourceFormattedText;
        Child(node, "plain")!.Value = text.PlainText;
        Child(node, "resize")!.SetAttributeValue("fontNm", text.ResizeFontFamily);
        Child(node, "resize")!.SetAttributeValue("fontSz", text.ResizeFontSize);
    }
}
