using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TramaRamo.Core;

public sealed record StoryHtmlVerifiedFile(string RelativePath, long Size, string Sha256);
public sealed record StoryHtmlExportVerification(
    string Directory,
    string Title,
    double CanvasWidth,
    double CanvasHeight,
    int SlideCount,
    int ObjectCount,
    IReadOnlyList<StoryHtmlVerifiedFile> Files);

public static class StoryHtmlExportVerifier
{
    private const long MaximumTextBytes = 128L * 1024 * 1024;
    private const long MaximumJsonBytes = 64L * 1024 * 1024;
    private const long MaximumAssetBytes = 64L * 1024 * 1024;
    private const long MaximumTotalBytes = 512L * 1024 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly Regex AssetPath = new("\\Aassets/[0-9a-f]{64}\\.(?:jpg|jpeg|png|gif|bmp|tif|tiff|emf|wmf)\\z", RegexOptions.CultureInvariant);
    private static readonly Regex ActiveElement = new("<\\s*(?:script|iframe|object|embed|frame|frameset|base|form|input|button|video|audio|canvas|svg|style)\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    // Security recheck N1: the writer quotes every style attribute, so an unquoted one is never its output.
    private static readonly Regex UnquotedStyle = new("[\\s/]style\\s*=\\s*(?![\"'])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex EventAttribute = new("[\\s/]on[a-z][a-z0-9_-]*\\s*=", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    // Security review hardening: URL-bearing attributes in any quoting (or none), checked only inside real tags.
    private static readonly Regex UrlAttribute = new("[\\s/](?<name>href|src|action|formaction|srcset|poster|data|background|ping|xlink:href)\\s*=\\s*(?:\"(?<value>[^\"]*)\"|'(?<value>[^']*)'|(?<value>[^\\s>]+))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    // A start tag, quotes respected, so a quoted '>' cannot end it early. Slide text is HTML-encoded and holds no raw '<'.
    private static readonly Regex Tag = new("<[A-Za-z](?:\"[^\"]*\"|'[^']*'|[^'\">])*>", RegexOptions.CultureInvariant);
    private static readonly Regex HeadTag = new("<\\s*(?:meta|link|base)\\b(?:\"[^\"]*\"|'[^']*'|[^'\">])*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly HashSet<string> AllowedHeadTags = new(StringComparer.Ordinal)
    {
        "<meta charset=\"utf-8\">", "<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">",
        StoryProject.ExportContentSecurityPolicyTag, "<link rel=\"stylesheet\" href=\"styles.css\">"
    };
    // Security recheck N3: HTML also separates attributes with '/', so <p/style="..."> is a style attribute too.
    private static readonly Regex StyleAttribute = new("[\\s/]style\\s*=\\s*(?:\"(?<value>[^\"]*)\"|'(?<value>[^']*)')", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private const string Number = "-?[0-9]+(?:\\.[0-9]+)?";
    private const string Hex = "#(?:[0-9A-F]{6}|[0-9A-F]{8})";
    // Security review M1: every inline declaration the writer can produce, and nothing else.
    private static readonly IReadOnlyDictionary<string, Regex> StyleDeclarations = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["left"] = Number + "%", ["top"] = Number + "%", ["width"] = Number + "%", ["height"] = Number + "%",
        ["opacity"] = Number, ["transform"] = "rotate\\(" + Number + "deg\\)",
        ["background"] = Hex, ["border"] = Number + "px solid " + Hex, ["color"] = "#[0-9A-F]{6}",
        ["--slide-ratio"] = Number + "/" + Number, ["--canvas-w"] = Number, ["--fs"] = Number, ["--sb"] = Number, ["--sa"] = Number,
        ["text-align"] = "center|right|justify", ["font-weight"] = "700", ["font-style"] = "italic",
        ["text-decoration"] = "underline|line-through|underline line-through",
        ["font-family"] = "'[A-Za-z0-9][A-Za-z0-9 \\-]{0,63}',system-ui,sans-serif",
        ["list-style-type"] = "disc|circle|square|'\u2013 '|'\u2713 '|'\u27A2 '"
    }.ToDictionary(pair => pair.Key, pair => new Regex("\\A(?:" + pair.Value + ")\\z", RegexOptions.CultureInvariant), StringComparer.Ordinal);

    // The page's start tags only, joined by newlines; shared with the player, SCO and resume verifiers so words in slide
    // text never count as attributes.
    // Security recheck N2: the start tags are trusted only if, once every start tag, end tag and the doctype are removed, the
    // rest (encoded slide text) holds no raw <, >, " or ', so a tampered tag cannot end early and hide its tail; and no
    // attribute value may be unquoted. The writer always quotes and HtmlEncode encodes all four characters.
    internal static string StartTags(string html)
    {
        var tags = Tag.Matches(html).Cast<Match>().Select(match => match.Value).ToArray();
        var residue = EndTag.Replace(Tag.Replace(html, ""), "");
        if (residue.StartsWith("<!doctype html>", StringComparison.OrdinalIgnoreCase)) residue = residue["<!doctype html>".Length..];
        if (residue.IndexOfAny(['<', '>', '"', '\'']) >= 0 || tags.Any(tag => UnquotedValue.IsMatch(QuotedRun.Replace(tag, "\"\""))))
            throw new InvalidDataException("The HTML has markup outside well-formed, fully quoted start and end tags.");
        return string.Join("\n", tags);
    }

    private static readonly Regex EndTag = new("</[A-Za-z][A-Za-z0-9]*\\s*>", RegexOptions.CultureInvariant);
    // Quoted runs are blanked first (the viewport's content holds '='); then no attribute may be left unquoted.
    private static readonly Regex QuotedRun = new("\"[^\"]*\"|'[^']*'", RegexOptions.CultureInvariant);
    private static readonly Regex UnquotedValue = new("[\\s/][^\\s/>=\"']+\\s*=\\s*(?![\"'])", RegexOptions.CultureInvariant);

    // The CSP note: each package verifier stands alone, so it requires the export's exact CSP once and no other http-equiv.
    internal static bool HasExactlyTheExportPolicy(string html) =>
        html.Split(StoryProject.ExportContentSecurityPolicyTag).Length == 2
        && !html.Replace(StoryProject.ExportContentSecurityPolicyTag, "", StringComparison.Ordinal).Contains("<meta http-equiv", StringComparison.OrdinalIgnoreCase);

    private static void VerifyInlineStyles(string html)
    {
        if (UnquotedStyle.IsMatch(html)) throw new InvalidDataException("An inline style is not quoted.");
        foreach (Match match in StyleAttribute.Matches(html))
        {
            var value = System.Net.WebUtility.HtmlDecode(match.Groups["value"].Value);
            if (value.Length == 0 || value.Length > 2048) throw new InvalidDataException("An inline style is empty or too long.");
            foreach (var declaration in value.Split(';'))
            {
                if (declaration.Length == 0) continue;
                var colon = declaration.IndexOf(':');
                if (colon <= 0 || !StyleDeclarations.TryGetValue(declaration[..colon], out var pattern) || !pattern.IsMatch(declaration[(colon + 1)..]))
                    throw new InvalidDataException("An inline style is outside the export's closed style grammar.");
            }
        }
    }

    private static readonly Regex ImageElement = new("<img\\s+[^>]*?src=\"(?<src>[^\"]+)\"[^>]*?alt=\"(?<alt>[^\"]*)\"[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static StoryHtmlExportVerification Verify(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var requested = Path.GetFullPath(directory);
        var root = Path.GetPathRoot(requested);
        if (requested == root) throw new IOException("The filesystem root is not a TramaRamo HTML export folder.");
        var full = requested.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!System.IO.Directory.Exists(full) || File.Exists(full)) throw new DirectoryNotFoundException("The TramaRamo HTML export folder does not exist.");
        RejectReparse(new DirectoryInfo(full));

        var required = new HashSet<string>(StringComparer.Ordinal) { "index.html", "styles.css", "manifest.json", "integrity.json" };
        var actual = new Dictionary<string, FileInfo>(StringComparer.Ordinal);
        var caseNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        DirectoryInfo? assetsDirectory = null;
        foreach (var entry in new DirectoryInfo(full).EnumerateFileSystemInfos())
        {
            RejectReparse(entry);
            if (!caseNames.Add(entry.Name)) throw new InvalidDataException("The export contains case-colliding paths.");
            if (entry is DirectoryInfo childDirectory)
            {
                if (entry.Name != "assets" || assetsDirectory != null) throw new InvalidDataException("The export contains an unexpected directory.");
                assetsDirectory = childDirectory;
            }
            else if (entry is FileInfo file)
            {
                if (!required.Contains(file.Name)) throw new InvalidDataException("The export contains an unexpected top-level file.");
                actual.Add(file.Name, file);
            }
        }
        if (!required.SetEquals(actual.Keys) || assetsDirectory == null) throw new InvalidDataException("The export is missing its closed static file inventory.");

        var assetCaseNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in assetsDirectory.EnumerateFileSystemInfos())
        {
            RejectReparse(entry);
            if (entry is not FileInfo file || !assetCaseNames.Add(entry.Name)) throw new InvalidDataException("The assets folder contains a directory or case-colliding path.");
            var relative = "assets/" + file.Name;
            if (!AssetPath.IsMatch(relative)) throw new InvalidDataException("An asset path is outside the closed hash-name contract.");
            actual.Add(relative, file);
        }
        if (actual.Count > 4100) throw new InvalidDataException("The export exceeds the 4,096-asset limit.");

        long total = 0;
        foreach (var item in actual)
        {
            var limit = item.Key switch
            {
                "manifest.json" or "integrity.json" => MaximumJsonBytes,
                "styles.css" => 1024L * 1024,
                "index.html" => MaximumTextBytes,
                _ => MaximumAssetBytes
            };
            if (item.Value.Length < 0 || item.Value.Length > limit || total > MaximumTotalBytes - item.Value.Length)
                throw new InvalidDataException("The export exceeds its file or total byte limit.");
            total += item.Value.Length;
        }

        var bytes = actual.ToDictionary(item => item.Key, item => File.ReadAllBytes(item.Value.FullName), StringComparer.Ordinal);
        foreach (var item in bytes)
            if (item.Value.LongLength != actual[item.Key].Length) throw new IOException("An export file changed while it was being verified.");
        var evidence = bytes.ToDictionary(item => item.Key,
            item => new StoryHtmlVerifiedFile(item.Key, item.Value.LongLength, Convert.ToHexString(SHA256.HashData(item.Value))), StringComparer.Ordinal);

        using var manifest = ParseJson(bytes["manifest.json"], "manifest.json");
        using var integrity = ParseJson(bytes["integrity.json"], "integrity.json");
        RequireProperties(manifest.RootElement, "schema", "title", "canvas", "slides", "assets");
        if (manifest.RootElement.GetProperty("schema").GetString() != "storycanvas-html-plan-v1") throw new InvalidDataException("The manifest schema is unsupported.");
        var title = RequiredString(manifest.RootElement, "title", 16384);
        var canvas = manifest.RootElement.GetProperty("canvas"); RequireProperties(canvas, "width", "height");
        var width = RequiredFinitePositive(canvas, "width"); var height = RequiredFinitePositive(canvas, "height");

        var declaredAssets = ReadManifestAssets(manifest.RootElement, evidence);
        var expectedFiles = new HashSet<string>(required, StringComparer.Ordinal); expectedFiles.UnionWith(declaredAssets.Keys);
        if (!expectedFiles.SetEquals(actual.Keys)) throw new InvalidDataException("The manifest and physical file inventory disagree.");
        var (slideCount, objectCount, imageReferences) = ReadManifestSlides(manifest.RootElement, declaredAssets);
        if (!new HashSet<string>(imageReferences, StringComparer.Ordinal).SetEquals(declaredAssets.Keys))
            throw new InvalidDataException("The manifest contains a declared asset that no image object uses.");
        ReadIntegrity(integrity.RootElement, evidence);

        var html = ReadStrictText(bytes["index.html"], "index.html");
        var css = ReadStrictText(bytes["styles.css"], "styles.css");
        VerifyInertHtml(html, imageReferences);
        VerifyInertCss(css);
        return new StoryHtmlExportVerification(full, title, width, height, slideCount, objectCount,
            evidence.Values.OrderBy(item => item.RelativePath, StringComparer.Ordinal).ToList().AsReadOnly());
    }

    private static Dictionary<string, StoryHtmlVerifiedFile> ReadManifestAssets(JsonElement root,
        IReadOnlyDictionary<string, StoryHtmlVerifiedFile> evidence)
    {
        var assets = root.GetProperty("assets");
        if (assets.ValueKind != JsonValueKind.Array || assets.GetArrayLength() > 4096) throw new InvalidDataException("The manifest asset list is invalid or too large.");
        var result = new Dictionary<string, StoryHtmlVerifiedFile>(StringComparer.Ordinal);
        var sources = new HashSet<string>(StringComparer.Ordinal);
        foreach (var asset in assets.EnumerateArray())
        {
            RequireProperties(asset, "source", "path", "size", "sha256");
            var source = RequiredString(asset, "source", 4096); var path = RequiredString(asset, "path", 128);
            var sha = RequiredSha(asset, "sha256"); var size = RequiredSize(asset, "size", MaximumAssetBytes);
            if (!sources.Add(source) || !AssetPath.IsMatch(path) || Path.GetFileNameWithoutExtension(path) != sha.ToLowerInvariant()
                || !evidence.TryGetValue(path, out var file) || file.Size != size || file.Sha256 != sha || !result.TryAdd(path, file))
                throw new InvalidDataException("A manifest asset is duplicate, unsafe, missing or does not match its bytes.");
        }
        return result;
    }

    private static (int Slides, int Objects, List<string> Images) ReadManifestSlides(JsonElement root,
        IReadOnlyDictionary<string, StoryHtmlVerifiedFile> assets)
    {
        var slides = root.GetProperty("slides");
        if (slides.ValueKind != JsonValueKind.Array || slides.GetArrayLength() is < 1 or > 256) throw new InvalidDataException("The manifest slide list is invalid or too large.");
        var slideParts = new HashSet<string>(StringComparer.Ordinal); var objectIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var images = new List<string>(); var objects = 0; var expectedSlideOrder = 0;
        foreach (var slide in slides.EnumerateArray())
        {
            RequireProperties(slide, "order", "part", "id", "name", "scene", "objects");
            if (RequiredInt(slide, "order") != expectedSlideOrder++) throw new InvalidDataException("Manifest slide order is not contiguous.");
            var part = RequiredString(slide, "part", 4096); RequiredString(slide, "id", 256); RequiredString(slide, "name", 16384); RequiredString(slide, "scene", 16384);
            if (!slideParts.Add(part) || part.Contains('\\') || part.StartsWith('/') || part.Split('/').Any(segment => segment is "" or "." or ".."))
                throw new InvalidDataException("A manifest slide identity is duplicate or unsafe.");
            var children = slide.GetProperty("objects");
            if (children.ValueKind != JsonValueKind.Array || children.GetArrayLength() > 512) throw new InvalidDataException("A manifest object list is invalid or too large.");
            var expectedObjectOrder = -1;
            foreach (var item in children.EnumerateArray())
            {
                RequireProperties(item, "order", "id", "kind", "role", "image");
                var order = RequiredInt(item, "order"); if (order <= expectedObjectOrder) throw new InvalidDataException("Manifest object source order is not strictly increasing."); expectedObjectOrder = order;
                var id = RequiredString(item, "id", 256); RequiredString(item, "kind", 256); var role = RequiredString(item, "role", 32);
                if (!Guid.TryParseExact(id, "D", out var parsed) || parsed == Guid.Empty || !objectIds.Add(id)) throw new InvalidDataException("A manifest object identity is malformed or duplicate.");
                if (role is not ("Text" or "Image" or "DescribedObject")) throw new InvalidDataException("A manifest object role is unsupported.");
                var image = item.GetProperty("image");
                if (role == "Image")
                {
                    if (image.ValueKind != JsonValueKind.String) throw new InvalidDataException("An image object has no local asset.");
                    var path = image.GetString()!; if (!assets.ContainsKey(path)) throw new InvalidDataException("An image object references an undeclared asset."); images.Add(path);
                }
                else if (image.ValueKind != JsonValueKind.Null) throw new InvalidDataException("A nonimage object unexpectedly references an asset.");
                objects++; if (objects > 131072) throw new InvalidDataException("The manifest exceeds the object limit.");
            }
        }
        return (slides.GetArrayLength(), objects, images);
    }

    private static void ReadIntegrity(JsonElement root, IReadOnlyDictionary<string, StoryHtmlVerifiedFile> evidence)
    {
        RequireProperties(root, "schema", "files");
        if (root.GetProperty("schema").GetString() != "storycanvas-integrity-v1") throw new InvalidDataException("The integrity schema is unsupported.");
        var files = root.GetProperty("files");
        if (files.ValueKind != JsonValueKind.Array || files.GetArrayLength() != evidence.Count - 1) throw new InvalidDataException("The integrity file count is invalid.");
        var seen = new HashSet<string>(StringComparer.Ordinal); string? previous = null;
        foreach (var item in files.EnumerateArray())
        {
            RequireProperties(item, "path", "size", "sha256");
            var path = RequiredString(item, "path", 128); var size = RequiredSize(item, "size", MaximumTotalBytes); var sha = RequiredSha(item, "sha256");
            if (path == "integrity.json" || !seen.Add(path) || (previous != null && StringComparer.Ordinal.Compare(previous, path) >= 0)
                || !evidence.TryGetValue(path, out var actual) || actual.Size != size || actual.Sha256 != sha)
                throw new InvalidDataException("An integrity record is missing, unordered, duplicate or does not match its file.");
            previous = path;
        }
        if (!seen.SetEquals(evidence.Keys.Where(path => path != "integrity.json"))) throw new InvalidDataException("The integrity inventory is incomplete.");
    }

    private static void VerifyInertHtml(string html, IReadOnlyList<string> imageReferences)
    {
        if (!html.StartsWith("<!doctype html>\n<html lang=\"en\">", StringComparison.OrdinalIgnoreCase)
            || !html.Contains("<main id=\"course\">", StringComparison.Ordinal)
            || !html.Contains("class=\"skip-link\" href=\"#course\"", StringComparison.Ordinal)
            || !html.Contains("<nav aria-label=\"Slide navigation\">", StringComparison.Ordinal)
            || !html.Contains("<link rel=\"stylesheet\" href=\"styles.css\">", StringComparison.Ordinal)
            || ActiveElement.IsMatch(html))
            throw new InvalidDataException("The HTML is not within the inert semantic static contract.");
        // Security review hardening: only the writer's exact head tags, the CSP exactly once; attribute checks run on tags only,
        // so words in slide text never trip them and a quoted '>' cannot hide an attribute.
        var heads = HeadTag.Matches(html).Cast<Match>().Select(match => match.Value).ToArray();
        if (heads.Any(tag => !AllowedHeadTags.Contains(tag)) || heads.Count(tag => tag == StoryProject.ExportContentSecurityPolicyTag) != 1)
            throw new InvalidDataException("The HTML head is outside the exact static contract or lacks its Content-Security-Policy.");
        var tags = StartTags(html);
        if (EventAttribute.IsMatch(tags)) throw new InvalidDataException("The HTML is not within the inert semantic static contract.");
        VerifyInlineStyles(tags);
        foreach (Match match in UrlAttribute.Matches(tags))
        {
            var name = match.Groups["name"].Value.ToLowerInvariant(); var value = match.Groups["value"].Value;
            var allowed = name == "href" ? value == "styles.css" || value == "#course" || Regex.IsMatch(value, "\\A#slide-[1-9][0-9]*\\z", RegexOptions.CultureInvariant)
                : name == "src" && AssetPath.IsMatch(value);
            if (!allowed) throw new InvalidDataException("The HTML contains an active, external or unsupported URL.");
        }
        var images = ImageElement.Matches(html).Cast<Match>().Select(match => (Source: match.Groups["src"].Value, Alt: match.Groups["alt"].Value)).ToArray();
        if (images.Any(item => item.Alt.Length == 0) || !images.Select(item => item.Source).SequenceEqual(imageReferences))
            throw new InvalidDataException("The HTML image order, references or alternative text disagree with the manifest.");
    }

    private static void VerifyInertCss(string css)
    {
        var lowered = css.ToLowerInvariant();
        if (lowered.Contains("@import") || lowered.Contains("url(") || lowered.Contains("expression(") || lowered.Contains("javascript:")
            || lowered.Contains("http:") || lowered.Contains("https:") || lowered.Contains("//")
            || !css.Contains(":focus-visible", StringComparison.Ordinal) || !css.Contains("prefers-reduced-motion", StringComparison.Ordinal))
            throw new InvalidDataException("The CSS is active, external or missing accessibility safeguards.");
    }

    private static JsonDocument ParseJson(byte[] value, string name)
    {
        if (HasBom(value)) throw new InvalidDataException(name + " must be UTF-8 without a byte-order mark.");
        try { return JsonDocument.Parse(value, new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 32 }); }
        catch (JsonException exception) { throw new InvalidDataException(name + " is not strict bounded JSON.", exception); }
    }

    private static string ReadStrictText(byte[] value, string name)
    {
        if (HasBom(value)) throw new InvalidDataException(name + " must be UTF-8 without a byte-order mark.");
        try { return StrictUtf8.GetString(value); }
        catch (DecoderFallbackException exception) { throw new InvalidDataException(name + " is not strict UTF-8.", exception); }
    }

    private static bool HasBom(byte[] value) => value.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF });
    private static void RejectReparse(FileSystemInfo item)
    {
        if ((item.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Symbolic links and reparse points are not allowed in an export.");
    }

    private static void RequireProperties(JsonElement value, params string[] expected)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("A JSON record is not an object.");
        var names = value.EnumerateObject().Select(item => item.Name).ToArray();
        if (names.Length != expected.Length || !new HashSet<string>(names, StringComparer.Ordinal).SetEquals(expected))
            throw new InvalidDataException("A JSON record is missing, duplicates or adds properties outside the closed contract.");
    }

    private static string RequiredString(JsonElement parent, string name, int maximum)
    {
        var value = parent.GetProperty(name);
        if (value.ValueKind != JsonValueKind.String) throw new InvalidDataException(name + " must be a string.");
        var result = value.GetString()!;
        if (string.IsNullOrWhiteSpace(result) || result.Length > maximum) throw new InvalidDataException(name + " is blank or too long.");
        return result;
    }

    private static int RequiredInt(JsonElement parent, string name)
    {
        var value = parent.GetProperty(name);
        if (!value.TryGetInt32(out var result) || result < 0) throw new InvalidDataException(name + " must be a nonnegative integer.");
        return result;
    }

    private static long RequiredSize(JsonElement parent, string name, long maximum)
    {
        var value = parent.GetProperty(name);
        if (!value.TryGetInt64(out var result) || result < 0 || result > maximum) throw new InvalidDataException(name + " is outside its byte limit.");
        return result;
    }

    private static double RequiredFinitePositive(JsonElement parent, string name)
    {
        var value = parent.GetProperty(name);
        if (!value.TryGetDouble(out var result) || !double.IsFinite(result) || result <= 0) throw new InvalidDataException(name + " must be finite and positive.");
        return result;
    }

    private static string RequiredSha(JsonElement parent, string name)
    {
        var value = RequiredString(parent, name, 64);
        if (value.Length != 64 || value.Any(character => !Uri.IsHexDigit(character)) || value != value.ToUpperInvariant())
            throw new InvalidDataException(name + " must be one uppercase SHA-256 value.");
        return value;
    }
}
