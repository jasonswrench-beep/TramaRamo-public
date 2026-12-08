using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed record StoryTextStyle(string? FontFamily = null, double? FontSize = null, bool? Bold = null, bool? Italic = null,
    bool? Underline = null, bool? Strikeout = null, string? Color = null);

public sealed partial class StoryProject
{
    private static void ValidateTextStyle(StoryTextStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        if (style.FontFamily != null && (string.IsNullOrWhiteSpace(style.FontFamily) || style.FontFamily.Length > 250))
            throw new ArgumentException("Enter a font family from 1 to 250 characters.");
        if (style.FontFamily != null) XmlConvert.VerifyXmlChars(style.FontFamily);
        if (style.FontSize is double size && (!double.IsFinite(size) || size < 1 || size > 1000))
            throw new ArgumentException("Font size must be from 1 to 1000 points.");
        if (style.Color != null && (!style.Color.StartsWith('#') || style.Color.Length is not (7 or 9) || !style.Color.AsSpan(1).ToArray().All(Uri.IsHexDigit)))
            throw new ArgumentException("Use a text color in #RRGGBB or #AARRGGBB form.");
    }

    private List<(PartDocument Part, TextPatch Patch)> BuildTextStylePatches(PartDocument part, XElement source,
        IReadOnlyList<StoryTextRun> sourceRuns, int runIndex, StoryTextStyle style)
    {
        ValidateTextStyle(style);
        var text = Child(source, "text")!;
        var rich = RichDocument(text.Value) ?? throw new NotSupportedException("Font formatting requires a rich-text object. Plain labels can still be edited.");
        var spans = rich.Descendants().Where(e => e.Name.LocalName == "Span").ToArray();
        if (runIndex < -1 || runIndex >= spans.Length) throw new ArgumentOutOfRangeException(nameof(runIndex));
        if (sourceRuns.Count != spans.Length || sourceRuns.Select(run => run.Index).Order().Where((index, position) => index != position).Any())
            throw new NotSupportedException("The text runs do not map uniquely to this rich-text source.");
        var changes = new Dictionary<int, Dictionary<string, string>>();
        foreach (var run in sourceRuns.Where(r => runIndex < 0 || r.Index == runIndex))
        {
            var values = new Dictionary<string, string>();
            void Set(string key, bool change, string value) { if (change) values[key] = value; }
            Set("FontFamily", style.FontFamily != null && style.FontFamily != run.FontFamily, style.FontFamily ?? "");
            // Sizes are entered as Storyline's Font Size box shows them; store them in this project's units.
            Set("FontSize", style.FontSize != null && style.FontSize != run.FontSize,
                style.FontSize is double shown ? ToStoredFontSize(shown).ToString("0.########", CultureInfo.InvariantCulture) : "");
            Set("FontIsBold", style.Bold != null && style.Bold != run.Bold, style.Bold == true ? "True" : "False");
            Set("FontIsItalic", style.Italic != null && style.Italic != run.Italic, style.Italic == true ? "True" : "False");
            Set("FontIsUnderline", style.Underline != null && style.Underline != run.Underline, style.Underline == true ? "True" : "False");
            Set("FontIsStrikeout", style.Strikeout != null && style.Strikeout != run.Strikeout, style.Strikeout == true ? "True" : "False");
            Set("ForegroundColor", style.Color != null && !style.Color.Equals(run.Color, StringComparison.OrdinalIgnoreCase), style.Color ?? "");
            if (values.Count > 0) changes[run.Index] = values;
        }
        if (changes.Count == 0) return [];
        string Format(string raw)
        {
            var document = LexicalXml.Parse(raw);
            var targets = document.Descendants().Where(e => e.Name.LocalName == "Span").ToArray();
            foreach (var (index, values) in changes)
            {
                var target = targets[index]; var runStyle = Child(target, "Style");
                if (runStyle == null) { runStyle = new XElement(target.Name.Namespace + "Style"); target.Add(runStyle); }
                foreach (var (key, value) in values) runStyle.SetAttributeValue(key, value);
            }
            return document.ToString(SaveOptions.DisableFormatting);
        }
        var patches = new List<(PartDocument Part, TextPatch Patch)> { (part, part.Original.Content(part.Original.Elements[part.CurrentIndex(text)], Format(text.Value))) };
        if (Child(source, "fmtText") is XElement formatted && RichDocumentsMatch(rich, RichDocument(formatted.Value)))
            patches.Add((part, part.Original.Content(part.Original.Elements[part.CurrentIndex(formatted)], Format(formatted.Value))));
        return patches;
    }

    public void UpdateTextStyle(StoryObject item, int runIndex, StoryTextStyle style)
    {
        ValidateTextStyle(style);
        var (part, _, source) = EditableTextSource(item);
        var current = Slides.SelectMany(s => s.Objects.Concat(s.Layers.SelectMany(l => l.Objects))).Single(o => o.PartName == item.PartName && o.Id == item.Id && o.LayerId == item.LayerId);
        ApplyEdit(BuildTextStylePatches(part, source, current.TextRuns, runIndex, style));
    }
}
