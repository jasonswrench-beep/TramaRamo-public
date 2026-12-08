using System.Xml.Linq;

namespace TramaRamo.Core;

// Only the embedded rich-text document is reconstructed when paragraph topology
// changes. The containing project XML and all other package records stay lexical.
internal static class RichTextEditing
{
    internal static string Normalize(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');
    private static XElement[] Blocks(XDocument document) => document.Descendants()
        .Where(e => e.Name.LocalName is "Block" or "Paragraph")
        .Where(e => !e.Ancestors().Any(a => a.Name.LocalName is "Block" or "Paragraph")).ToArray();

    internal static string Text(XDocument document) => string.Join("\n", Blocks(document)
        .Select(block => string.Concat(block.Descendants().Where(e => e.Name.LocalName == "Span").Select(e => e.Attribute("Text")?.Value ?? ""))));

    internal static bool Supports(XDocument document)
    {
        var blocks = Blocks(document);
        return blocks.Length > 0 && blocks.Select(b => b.Parent).Distinct().Count() == 1
            && blocks.All(b => b.Elements().All(e => e.Name.LocalName is "Span" or "Style")
                && b.Elements().Any(e => e.Name.LocalName == "Span")
                && b.Elements().Where(e => e.Name.LocalName == "Span").All(e => e.Attribute("Text") != null));
    }

    private sealed record Segment(string Text, XElement Span, XElement Block);

    internal static string Replace(string raw, string replacement)
    {
        var lexical = new LexicalXml(raw);
        var doc = lexical.Document;
        if (!Supports(doc)) throw new NotSupportedException("Whole-object editing is unavailable for this rich-text structure. Edit a supported individual run instead.");
        var blocks = Blocks(doc);
        var segments = new List<Segment>();
        for (var i = 0; i < blocks.Length; i++)
        {
            if (i > 0) segments.Add(new("\n", blocks[i].Elements().First(e => e.Name.LocalName == "Span"), blocks[i]));
            segments.AddRange(blocks[i].Elements().Where(e => e.Name.LocalName == "Span").Select(e => new Segment(Normalize(e.Attribute("Text")!.Value), e, blocks[i])));
        }
        var before = string.Concat(segments.Select(s => s.Text));
        var after = Normalize(replacement);
        if (before == after) return raw;
        var prefix = 0;
        while (prefix < before.Length && prefix < after.Length && before[prefix] == after[prefix]) prefix++;
        // Keep UTF-16 surrogate pairs together at edit boundaries.
        if (prefix > 0 && prefix < before.Length && char.IsLowSurrogate(before[prefix])) prefix--;
        var suffix = 0;
        while (suffix < before.Length - prefix && suffix < after.Length - prefix && before[^(suffix + 1)] == after[^(suffix + 1)]) suffix++;
        if (suffix > 0 && suffix < before.Length && char.IsLowSurrogate(before[before.Length - suffix])) suffix--;

        var result = new List<Segment>();
        void Slice(int from, int to)
        {
            var offset = 0;
            foreach (var segment in segments)
            {
                var start = Math.Max(from - offset, 0);
                var end = Math.Min(to - offset, segment.Text.Length);
                if (end > start) result.Add(segment with { Text = segment.Text[start..end] });
                offset += segment.Text.Length;
            }
        }
        Slice(0, prefix);
        var anchorOffset = 0;
        var anchor = segments.Last();
        foreach (var segment in segments)
        {
            if (anchorOffset + segment.Text.Length > prefix || anchorOffset == prefix && segment.Text.Length == 0) { anchor = segment; break; }
            anchorOffset += segment.Text.Length;
        }
        result.Add(anchor with { Text = after[prefix..(after.Length - suffix)] });
        Slice(before.Length - suffix, before.Length);

        var paragraphs = new List<(XElement Template, List<Segment> Runs)>();
        var current = new List<Segment>();
        var blockTemplate = result.FirstOrDefault()?.Block ?? blocks[0];
        foreach (var segment in result)
        {
            var lines = segment.Text.Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                {
                    paragraphs.Add((blockTemplate, current));
                    current = []; blockTemplate = segment.Block;
                }
                if (lines[i].Length > 0) current.Add(segment with { Text = lines[i] });
            }
        }
        paragraphs.Add((blockTemplate, current));
        // Preserve the original spelling/whitespace of every style when the
        // original span/paragraph topology can express the new content.
        if (paragraphs.Count == blocks.Length && paragraphs.Select((p, i) => p.Runs.Count == blocks[i].Elements().Count(e => e.Name.LocalName == "Span")
            && p.Runs.Select(s => s.Span).SequenceEqual(blocks[i].Elements().Where(e => e.Name.LocalName == "Span"))).All(x => x))
        {
            return LexicalXml.Apply(raw, paragraphs.SelectMany(p => p.Runs).Select(s => lexical.Attribute(s.Span, "Text", s.Text)));
        }
        var newBlocks = new List<XElement>();
        foreach (var paragraph in paragraphs)
        {
            var block = new XElement(paragraph.Template);
            foreach (var span in block.Elements().Where(e => e.Name.LocalName == "Span").ToArray()) span.Remove();
            foreach (var segment in paragraph.Runs.Count > 0 ? paragraph.Runs : [new Segment("", anchor.Span, paragraph.Template)])
            {
                var span = new XElement(segment.Span);
                span.SetAttributeValue("Text", segment.Text);
                block.Add(span);
            }
            newBlocks.Add(block);
        }
        blocks[0].AddBeforeSelf(newBlocks);
        foreach (var block in blocks) block.Remove();
        var serialized = doc.ToString(SaveOptions.DisableFormatting);
        if (Text(LexicalXml.Parse(serialized)) != after) throw new InvalidDataException("The text edit could not be mapped without loss.");
        return serialized;
    }
}
