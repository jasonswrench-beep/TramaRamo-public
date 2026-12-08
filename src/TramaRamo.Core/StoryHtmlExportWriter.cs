using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TramaRamo.Core;

public sealed record StoryHtmlExportFile(string RelativePath, long Size, string Sha256);
public sealed record StoryHtmlExportWriteResult(string Destination, IReadOnlyList<StoryHtmlExportFile> Files);

public sealed partial class StoryProject
{
    private sealed record HtmlExportAttestation(ProjectSnapshot Snapshot);
    private readonly ConditionalWeakTable<StoryHtmlExportPlan, HtmlExportAttestation> _htmlExportPlans = new();
    private static readonly UTF8Encoding StrictUtf8NoBom = new(false, true);

    /// <summary>
    /// Writes one new local folder from a current, fully resolved, attested
    /// plan. No existing destination is overwritten and no network is used.
    /// </summary>
    public StoryHtmlExportWriteResult WriteAccessibleHtmlExport(StoryHtmlExportPlan plan, string destination)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        if (!_htmlExportPlans.TryGetValue(plan, out var attestation)
            || !EqualSnapshots(attestation.Snapshot, CaptureSnapshot()))
            throw new InvalidOperationException("Create a new HTML export plan from the current project state.");
        if (plan.HasUnresolvedInclusion) throw new InvalidOperationException("Resolve every accessibility-inclusion decision before writing HTML output.");
        if (plan.Slides.Count is < 1 or > 256 || plan.CanvasWidth != CanvasWidth || plan.CanvasHeight != CanvasHeight)
            throw new InvalidDataException("The HTML export plan no longer matches this project.");

        var requestedDestination = Path.GetFullPath(destination);
        var requestedRoot = Path.GetPathRoot(requestedDestination);
        if (requestedDestination == requestedRoot) throw new IOException("The filesystem root cannot be an export destination.");
        var fullDestination = requestedDestination.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var root = Path.GetPathRoot(fullDestination);
        var parent = Path.GetDirectoryName(fullDestination);
        var leaf = Path.GetFileName(fullDestination);
        if (string.IsNullOrWhiteSpace(parent) || string.IsNullOrWhiteSpace(leaf) || fullDestination == root
            || !Directory.Exists(parent) || Directory.Exists(fullDestination) || File.Exists(fullDestination))
            throw new IOException("Choose a new folder inside an existing local directory.");
        VerifyOriginalSourceHash();

        var staging = Path.Combine(parent, "." + leaf + ".storycanvas-" + Guid.NewGuid().ToString("N"));
        var assetMap = new Dictionary<string, (string RelativePath, long Size, string Sha256)>(StringComparer.Ordinal);
        try
        {
            Directory.CreateDirectory(staging);
            var assetDirectory = Path.Combine(staging, "assets");
            Directory.CreateDirectory(assetDirectory);
            var references = plan.Slides.SelectMany(slide => slide.Objects)
                .Select(item => item.ImagePartName).Where(item => item != null).Select(item => item!)
                .Distinct(StringComparer.Ordinal).OrderBy(item => item, StringComparer.Ordinal).ToArray();
            foreach (var reference in references)
            {
                var resolved = ResolveMediaPartName(reference);
                var media = resolved == null ? null : Media.SingleOrDefault(item => item.PartName == resolved);
                if (resolved == null || media == null || !IsImage(resolved) || media.Size <= 0 || media.Size > 64 * 1024 * 1024)
                    throw new InvalidDataException("A planned image resource is missing, ambiguous or unsupported.");
                var bytes = GetMediaBytes(resolved);
                if (bytes == null || bytes.LongLength != media.Size) throw new IOException("A planned image resource changed while exporting.");
                var sha = Convert.ToHexString(SHA256.HashData(bytes));
                var extension = Path.GetExtension(resolved).ToLowerInvariant();
                var relative = "assets/" + sha.ToLowerInvariant() + extension;
                var output = Path.Combine(staging, relative.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(output))
                {
                    if (!SHA256.HashData(File.ReadAllBytes(output)).AsSpan().SequenceEqual(SHA256.HashData(bytes)))
                        throw new IOException("An exported asset-name collision was detected.");
                }
                else File.WriteAllBytes(output, bytes);
                assetMap.Add(reference, (relative, bytes.LongLength, sha));
            }

            WriteText(Path.Combine(staging, "styles.css"), BuildHtmlStyles());
            WriteText(Path.Combine(staging, "index.html"), BuildHtmlDocument(plan, assetMap));
            var manifest = new
            {
                schema = "storycanvas-html-plan-v1",
                title = plan.Title,
                canvas = new { width = plan.CanvasWidth, height = plan.CanvasHeight },
                slides = plan.Slides.Select(slide => new
                {
                    order = slide.Order, part = slide.SlidePartName, id = slide.SlideId,
                    name = slide.SlideName, scene = slide.SceneName,
                    objects = slide.Objects.Select(item => new
                    {
                        order = item.SourceOrder, id = item.ObjectId, kind = item.ObjectKind,
                        role = item.Role.ToString(), image = item.ImagePartName == null ? null : assetMap[item.ImagePartName].RelativePath
                    }).ToArray()
                }).ToArray(),
                assets = assetMap.OrderBy(item => item.Value.RelativePath, StringComparer.Ordinal).Select(item => new
                {
                    source = item.Key, path = item.Value.RelativePath, size = item.Value.Size, sha256 = item.Value.Sha256
                }).ToArray()
            };
            WriteText(Path.Combine(staging, "manifest.json"), JsonSerializer.Serialize(manifest));

            var integrityFiles = EnumerateOutputFiles(staging, "integrity.json");
            WriteText(Path.Combine(staging, "integrity.json"), JsonSerializer.Serialize(new
            {
                schema = "storycanvas-integrity-v1",
                files = integrityFiles.Select(item => new { path = item.RelativePath, size = item.Size, sha256 = item.Sha256 }).ToArray()
            }));
            VerifyOriginalSourceHash();
            if (!EqualSnapshots(attestation.Snapshot, CaptureSnapshot()))
                throw new InvalidOperationException("The project changed while writing HTML output.");
            var completedFiles = EnumerateOutputFiles(staging).AsReadOnly();
            Directory.Move(staging, fullDestination);
            return new StoryHtmlExportWriteResult(fullDestination, completedFiles);
        }
        catch
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            throw;
        }
    }

    private void VerifyOriginalSourceHash()
    {
        using var source = File.OpenRead(FilePath);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(source), _sourceHash))
            throw new IOException("The source project changed outside TramaRamo. Open it again before exporting.");
    }

    private static void WriteText(string path, string value) => File.WriteAllText(path, value, StrictUtf8NoBom);

    private static List<StoryHtmlExportFile> EnumerateOutputFiles(string root, string? exclude = null) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => (Path: path, Relative: Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/')))
            .Where(item => item.Relative != exclude).OrderBy(item => item.Relative, StringComparer.Ordinal)
            .Select(item =>
            {
                var bytes = File.ReadAllBytes(item.Path);
                return new StoryHtmlExportFile(item.Relative, bytes.LongLength, Convert.ToHexString(SHA256.HashData(bytes)));
            }).ToList();

    /// <summary>
    /// Security review hardening: the exported page's own Content-Security-Policy. Images, styles and scripts come only from
    /// the export folder (inline style attributes stay allowed: the verifier checks their grammar); nothing else loads,
    /// and no base or form target is possible. The player and SCORM packages carry it from the verified static page.
    /// </summary>
    internal const string ExportContentSecurityPolicyTag = "<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; img-src 'self'; style-src 'self' 'unsafe-inline'; script-src 'self'; base-uri 'none'; form-action 'none'\">";

    private static string BuildHtmlDocument(StoryHtmlExportPlan plan,
        IReadOnlyDictionary<string, (string RelativePath, long Size, string Sha256)> assets)
    {
        static string H(string value) => WebUtility.HtmlEncode(value);
        static string N(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);
        static string ObjectStyle(StoryHtmlExportObject item, StoryHtmlExportPlan plan)
        {
            var left = item.X / plan.CanvasWidth * 100; var top = item.Y / plan.CanvasHeight * 100;
            var width = item.Width / plan.CanvasWidth * 100; var height = item.Height / plan.CanvasHeight * 100;
            var style = $"left:{N(left)}%;top:{N(top)}%;width:{N(width)}%;height:{N(height)}%;opacity:{N(item.Opacity)};transform:rotate({N(item.Rotation)}deg);";
            if (CssColor(item.FillColor) is { } fill) style += "background:" + fill + ";";
            if (CssColor(item.StrokeColor) is { } stroke && item.StrokeWidth > 0) style += "border:" + N(item.StrokeWidth) + "px solid " + stroke + ";";
            return style;
        }

        var html = new StringBuilder();
        html.Append("<!doctype html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n").Append(ExportContentSecurityPolicyTag).Append('\n')
            .Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">\n<title>").Append(H(plan.Title))
            .Append("</title>\n<link rel=\"stylesheet\" href=\"styles.css\">\n</head>\n<body>\n<a class=\"skip-link\" href=\"#course\">Skip to course</a>\n<header><h1>")
            .Append(H(plan.Title)).Append("</h1></header>\n<nav aria-label=\"Slide navigation\"><ol>\n");
        foreach (var slide in plan.Slides)
            html.Append("<li><a href=\"#slide-").Append(slide.Order + 1).Append("\">").Append(H(slide.SlideName)).Append("</a></li>\n");
        html.Append("</ol></nav>\n<main id=\"course\">\n");
        foreach (var slide in plan.Slides)
        {
            html.Append("<section class=\"slide-section\" id=\"slide-").Append(slide.Order + 1).Append("\" aria-labelledby=\"slide-title-")
                .Append(slide.Order + 1).Append("\">\n<h2 id=\"slide-title-").Append(slide.Order + 1).Append("\">")
                .Append(H(slide.SlideName)).Append("</h2>\n<div class=\"slide\" style=\"--slide-ratio:")
                .Append(N(plan.CanvasWidth)).Append("/").Append(N(plan.CanvasHeight)).Append(";--canvas-w:").Append(N(plan.CanvasWidth)).Append("\">\n");
            foreach (var item in slide.Objects)
            {
                var common = " class=\"object " + item.Role.ToString().ToLowerInvariant() + "\" data-object-id=\"" + H(item.ObjectId)
                    + "\" data-object-kind=\"" + H(item.ObjectKind) + "\" style=\"" + ObjectStyle(item, plan) + "\"";
                if (item.Role == StoryHtmlObjectRole.Image)
                    html.Append("<figure").Append(common).Append("><img src=\"").Append(H(assets[item.ImagePartName!].RelativePath))
                        .Append("\" alt=\"").Append(H(item.AccessibleText)).Append("\"></figure>\n");
                else if (item.Role == StoryHtmlObjectRole.Text && item.Paragraphs.Count > 0)
                {
                    html.Append("<div").Append(common).Append('>');
                    var open = StoryHtmlListKind.None; var openMarker = "";
                    foreach (var paragraph in item.Paragraphs)
                    {
                        // Consecutive list paragraphs share one real list, so the browser draws the markers
                        // and screen readers announce the list; the text itself stays exactly the authored text.
                        var marker = paragraph.ListKind == StoryHtmlListKind.Bullet ? ListMarker(paragraph.BulletChar) : "";
                        if (open != StoryHtmlListKind.None && (paragraph.ListKind != open || marker != openMarker))
                        { html.Append(open == StoryHtmlListKind.Number ? "</ol>" : "</ul>"); open = StoryHtmlListKind.None; }
                        if (paragraph.ListKind != StoryHtmlListKind.None && open == StoryHtmlListKind.None)
                        {
                            html.Append(paragraph.ListKind == StoryHtmlListKind.Number
                                ? "<ol class=\"list\">"
                                : "<ul class=\"list\" style=\"list-style-type:" + H(marker) + "\">");
                            open = paragraph.ListKind; openMarker = marker;
                        }
                        if (open != StoryHtmlListKind.None)
                        {
                            var first = paragraph.Runs.FirstOrDefault();
                            html.Append("<li style=\"--fs:").Append(N((first?.FontSize ?? 18) * 4 / 3)).Append("\">");
                        }
                        html.Append("<p style=\"").Append(ParagraphStyle(paragraph)).Append("\">");
                        if (paragraph.Runs.Count == 0) html.Append("<br>");
                        foreach (var run in paragraph.Runs)
                        {
                            var tag = run.Elevation.Equals("Superscript", StringComparison.OrdinalIgnoreCase) ? "sup"
                                : run.Elevation.Equals("Subscript", StringComparison.OrdinalIgnoreCase) ? "sub" : null;
                            html.Append("<span class=\"run\" style=\"").Append(H(RunStyle(run, item.FillColor))).Append("\">")
                                .Append(tag == null ? "" : "<" + tag + ">").Append(H(run.Text)).Append(tag == null ? "" : "</" + tag + ">").Append("</span>");
                        }
                        html.Append("</p>");
                        if (open != StoryHtmlListKind.None) html.Append("</li>");
                    }
                    if (open != StoryHtmlListKind.None) html.Append(open == StoryHtmlListKind.Number ? "</ol>" : "</ul>");
                    html.Append("</div>\n");
                }
                else if (item.Role == StoryHtmlObjectRole.Text)
                    html.Append("<div").Append(common).Append("><p>").Append(H(item.AccessibleText)).Append("</p></div>\n");
                else html.Append("<div").Append(common).Append(" role=\"img\" aria-label=\"").Append(H(item.AccessibleText)).Append("\"></div>\n");
            }
            html.Append("</div>\n</section>\n");
        }
        return html.Append("</main>\n</body>\n</html>\n").ToString();
    }

    /// <summary>
    /// A closed CSS list-style for an authored bullet character. Symbol-font bullets
    /// (Wingdings and similar) map to their usual shapes; anything else is a disc.
    /// </summary>
    internal static string ListMarker(string bullet) => bullet switch
    {
        "\u25E6" or "o" or "\u25CB" => "circle",
        "\u25AA" or "\u25A0" or "\u00A7" or "n" or "q" => "square",
        "\u2013" or "-" or "\u2014" => "'\u2013 '",
        "\u2713" or "\u2714" or "\u00FC" => "'\u2713 '",
        "\u27A2" or "\u00D8" or ">" or "\u25BA" => "'\u27A2 '",
        _ => "disc"
    };

    /// <summary>
    /// A closed CSS colour for an object fill or stroke (security review M1): #RRGGBB as is, the renderer's #AARRGGBB as
    /// #RRGGBB when opaque or #RRGGBBAA (CSS's order) when not, and nothing for any other value.
    /// </summary>
    internal static string? CssColor(string? value)
    {
        if (value == null || value.Length is not (7 or 9) || value[0] != '#' || !value.AsSpan(1).ToString().All(Uri.IsHexDigit)) return null;
        var hex = value[1..].ToUpperInvariant();
        if (hex.Length == 6) return "#" + hex;
        return hex[..2] == "FF" ? "#" + hex[2..] : "#" + hex[2..] + hex[..2];
    }

    /// <summary>Alignment and spacing (points as canvas px, scaled like run sizes by the stylesheet) for one paragraph.</summary>
    internal static string ParagraphStyle(StoryHtmlExportParagraph paragraph)
    {
        var style = new StringBuilder("--sb:").Append((paragraph.SpaceBefore * 4 / 3).ToString("0.####", CultureInfo.InvariantCulture))
            .Append(";--sa:").Append((paragraph.SpaceAfter * 4 / 3).ToString("0.####", CultureInfo.InvariantCulture)).Append(';');
        var align = paragraph.Alignment.ToLowerInvariant() switch { "center" => "center", "right" => "right", "justify" => "justify", _ => null };
        if (align != null) style.Append("text-align:").Append(align).Append(';');
        return style.ToString();
    }

    private static readonly System.Text.RegularExpressions.Regex SafeFontFamily = new("\\A[A-Za-z0-9][A-Za-z0-9 \\-]{0,63}\\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly System.Text.RegularExpressions.Regex HexColor = new("\\A#[0-9A-Fa-f]{6}\\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Inline style for one authored run. Only closed values are emitted: a number, a
    /// whitelisted family name, fixed keywords and a #RRGGBB color, so authored data can
    /// never inject CSS. --fs is the size in slide-canvas pixels (points × 4/3, as the
    /// editor draws it); the stylesheet scales it with the slide and clamps it on reflow.
    /// </summary>
    internal static string RunStyle(StoryHtmlExportTextRun run, string? objectFill)
    {
        var style = new StringBuilder("--fs:").Append((Math.Clamp(run.FontSize, 1, 500) * 4 / 3).ToString("0.####", CultureInfo.InvariantCulture)).Append(';');
        if (SafeFontFamily.IsMatch(run.FontFamily)) style.Append("font-family:'").Append(run.FontFamily).Append("',system-ui,sans-serif;");
        if (run.Bold) style.Append("font-weight:700;");
        if (run.Italic) style.Append("font-style:italic;");
        if (run.Underline || run.Strikeout) style.Append("text-decoration:").Append(run.Underline ? "underline" : "").Append(run.Underline && run.Strikeout ? " " : "").Append(run.Strikeout ? "line-through" : "").Append(';');
        var color = ReadableTextColor(run.Color, objectFill);
        if (color != null) style.Append("color:").Append(color).Append(';');
        return style.ToString();
    }

    /// <summary>
    /// The authored color when it reaches 4.5:1 (WCAG 1.4.3) against the object's own fill,
    /// or white when it has none (the export does not draw slide backgrounds). On a solid
    /// fill where the authored color fails, the more readable of near-black and white is
    /// used; on white the stylesheet's default text color applies.
    /// </summary>
    internal static string? ReadableTextColor(string authored, string? objectFill)
    {
        var background = objectFill != null && HexColor.IsMatch(objectFill) ? objectFill : null;
        var against = Luminance(background ?? "#FFFFFF");
        if (HexColor.IsMatch(authored) && Contrast(Luminance(authored), against) >= 4.5) return authored.ToUpperInvariant();
        if (background == null) return null;
        return Contrast(Luminance("#111111"), against) >= Contrast(1, against) ? "#111111" : "#FFFFFF";
    }

    private static double Contrast(double a, double b) => (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);

    private static double Luminance(string hex)
    {
        double Channel(int offset)
        {
            var value = int.Parse(hex.AsSpan(offset, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
        }
        return .2126 * Channel(1) + .7152 * Channel(3) + .0722 * Channel(5);
    }

    private static string BuildHtmlStyles() =>
        ":root{font-family:system-ui,sans-serif;color:#111;background:#fff}*{box-sizing:border-box}body{margin:0;line-height:1.5}" +
        // Slide numbers sit inside each flex item; outside markers overlapped the previous link.
        "header,nav,main{width:min(96vw,1200px);margin-inline:auto}nav ol{display:flex;flex-wrap:wrap;gap:.75rem 1.25rem;padding-left:0}nav li{list-style-position:inside}" +
        "a{color:#0645ad}a:focus-visible{outline:3px solid #f59e0b;outline-offset:3px}.skip-link{position:absolute;left:-9999px}" +
        ".skip-link:focus{left:1rem;top:1rem;background:#fff;padding:.5rem;z-index:1000}.slide-section{margin-block:2rem}" +
        ".slide{position:relative;width:100%;aspect-ratio:var(--slide-ratio);overflow:hidden;border:1px solid #777;background:#fff;container-type:inline-size}" +
        // Authored run sizes scale with the slide (canvas px to container width), never below .75rem.
        ".object .run,.object li{font-size:max(.75rem,calc(var(--fs) * 100cqw / var(--canvas-w)))}" +
        // Paragraph spacing scales the same way; lists keep their markers inside the box; sup/sub match the editor's 65%.
        ".object .list{margin:0;padding-left:0}.object li{margin-left:1.5em}.object p{margin-top:calc(var(--sb,0) * 100cqw / var(--canvas-w));margin-bottom:calc(var(--sa,0) * 100cqw / var(--canvas-w))}" +
        ".object sup,.object sub{font-size:.65em;line-height:0}" +
        // Text boxes never hide text (WCAG 1.4.12 text spacing); images still clip to their box.
        ".object{position:absolute;overflow:hidden}.object.text{overflow:visible}.object p{margin-inline:0;white-space:pre-wrap}.object img{display:block;width:100%;height:100%;object-fit:contain}" +
        "@media(max-width:600px){header,nav,main{width:100%;padding-inline:.75rem}}" +
        // At narrow widths and high zoom (WCAG 1.4.10 reflow), slides become one reading-order column so text reflows instead of being cut off.
        "@media(max-width:900px){.slide{aspect-ratio:auto;overflow:visible;padding:.75rem}.object{position:static;width:auto!important;height:auto!important;transform:none!important;overflow:visible;margin-block:.5rem}.object img{height:auto;max-height:70vh}" +
        // In the reading column, sizes keep their proportions around 1rem (24 canvas px = 18 pt) within readable bounds.
        ".object .run,.object li{font-size:clamp(.875rem,calc(var(--fs) * 1rem / 24),2.5rem)}" +
        ".object p{margin-top:calc(var(--sb,0) * 1rem / 24);margin-bottom:calc(var(--sa,0) * 1rem / 24)}}" +
        "@media(prefers-reduced-motion:reduce){*{scroll-behavior:auto!important}}\n";
}
