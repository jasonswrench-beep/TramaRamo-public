using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TramaRamo.Core;

public sealed record StoryScorm12ScoVerifiedFile(string RelativePath, long Size, string Sha256);
public sealed record StoryScorm12ScoExportVerification(
    string Directory,
    string CourseIdentifier,
    string Title,
    string LaunchHref,
    string CompletionPolicy,
    StoryScorm12RuntimeBoundary Runtime,
    IReadOnlyList<StoryScorm12ScoVerifiedFile> Files);

public static partial class StoryScorm12Packaging
{
    private static readonly Regex ScoAssetPath = new("\\Aassets/[0-9a-f]{64}\\.(?:jpg|jpeg|png|gif|bmp|tif|tiff|emf|wmf)\\z", RegexOptions.CultureInvariant);
    private static readonly Regex ScoUrlAttribute = new("\\b(?<name>href|src)\\s*=\\s*\"(?<value>[^\"]*)\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ScoForbiddenElement = new("<\\s*(?:iframe|object|embed|frame|frameset|base|form|input|video|audio|canvas|svg)\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ScoEventAttribute = new("[\\s/]on[a-z][a-z0-9_-]*\\s*=", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Independently verifies one completed local StoryCanvas runtime output.
    /// It executes and writes nothing and does not classify or package a SCO.
    /// </summary>
    public static StoryScorm12ScoExportVerification VerifyScoExport(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var requested = Path.GetFullPath(directory);
        var root = Path.GetPathRoot(requested);
        var full = requested.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (requested == root || !Directory.Exists(full) || File.Exists(full))
            throw new DirectoryNotFoundException("The TramaRamo runtime-output folder does not exist.");
        RejectScoReparse(new DirectoryInfo(full));

        var required = new HashSet<string>(StringComparer.Ordinal)
        {
            "index.html", "styles.css", "manifest.json", "integrity.json", "scorm-runtime.json",
            "storycanvas-scorm12-runtime.js", "storycanvas-scorm12-course.js"
        };
        var actual = new Dictionary<string, FileInfo>(StringComparer.Ordinal);
        var casePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        DirectoryInfo? assets = null;
        foreach (var entry in new DirectoryInfo(full).EnumerateFileSystemInfos())
        {
            RejectScoReparse(entry);
            if (!casePaths.Add(entry.Name)) throw new InvalidDataException("The runtime output contains case-colliding root paths.");
            if (entry is DirectoryInfo child)
            {
                if (child.Name != "assets" || assets != null) throw new InvalidDataException("The runtime output contains an unexpected directory.");
                assets = child;
            }
            else if (entry is FileInfo file)
            {
                if (!required.Contains(file.Name)) throw new InvalidDataException("The runtime output contains an unexpected root file.");
                actual.Add(file.Name, file);
            }
        }
        if (!required.SetEquals(actual.Keys))
            throw new InvalidDataException("The runtime output is missing its closed root inventory.");
        foreach (var entry in assets?.EnumerateFileSystemInfos() ?? Enumerable.Empty<FileSystemInfo>())
        {
            RejectScoReparse(entry);
            var relative = "assets/" + entry.Name;
            if (entry is not FileInfo file || !casePaths.Add(relative) || !ScoAssetPath.IsMatch(relative))
                throw new InvalidDataException("The runtime assets contain a directory, unsafe name or case collision.");
            actual.Add(relative, file);
        }
        if (actual.Count > 4103) throw new InvalidDataException("The runtime output exceeds its 4,096-asset boundary.");

        long total = 0;
        var bytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var item in actual)
        {
            var limit = item.Key.StartsWith("assets/", StringComparison.Ordinal) ? 64L * 1024 * 1024
                : item.Key.EndsWith(".json", StringComparison.Ordinal) ? 64L * 1024 * 1024
                : item.Key == "index.html" ? 128L * 1024 * 1024 : 1024L * 1024;
            if (item.Value.Length < 1 || item.Value.Length > limit || total > 512L * 1024 * 1024 - item.Value.Length)
                throw new InvalidDataException("The runtime output exceeds a file or total byte boundary.");
            var content = File.ReadAllBytes(item.Value.FullName);
            if (content.LongLength != item.Value.Length) throw new IOException("A runtime-output file changed while it was read.");
            total += content.LongLength;
            bytes.Add(item.Key, content);
        }
        var evidence = bytes.OrderBy(item => item.Key, StringComparer.Ordinal).Select(item =>
            new StoryScorm12ScoVerifiedFile(item.Key, item.Value.LongLength,
                Convert.ToHexString(SHA256.HashData(item.Value)))).ToList().AsReadOnly();
        var evidenceByPath = evidence.ToDictionary(item => item.RelativePath, StringComparer.Ordinal);

        var expectedRuntime = GetRuntimeScript().GetUtf8Bytes();
        var expectedBootstrap = EmbeddedBootstrapBytes.Value;
        if (!bytes["storycanvas-scorm12-runtime.js"].AsSpan().SequenceEqual(expectedRuntime)
            || !bytes["storycanvas-scorm12-course.js"].AsSpan().SequenceEqual(expectedBootstrap))
            throw new InvalidDataException("The runtime output does not contain the exact embedded local scripts.");
        ReadScoIntegrity(bytes["integrity.json"], evidenceByPath);
        var (courseIdentifier, launch, completionPolicy) = ReadScoRuntimeMetadata(bytes["scorm-runtime.json"], evidenceByPath);
        var (title, assetPaths) = ReadScoStaticManifest(bytes["manifest.json"], evidenceByPath);
        var physicalAssets = evidence.Where(file => file.RelativePath.StartsWith("assets/", StringComparison.Ordinal))
            .Select(file => file.RelativePath).ToArray();
        if (!assetPaths.OrderBy(path => path, StringComparer.Ordinal).SequenceEqual(physicalAssets))
            throw new InvalidDataException("The runtime output's manifest and physical asset inventories disagree.");
        VerifyScoLaunch(bytes["index.html"], launch, assetPaths);
        VerifyScoStyles(bytes["styles.css"]);
        return new StoryScorm12ScoExportVerification(full, courseIdentifier, title, launch,
            completionPolicy, new StoryScorm12RuntimeBoundary(true, true, false, false), evidence);
    }

    private static void ReadScoIntegrity(byte[] value,
        IReadOnlyDictionary<string, StoryScorm12ScoVerifiedFile> evidence)
    {
        using var document = ParseScoJson(value, "integrity.json");
        RequireScoProperties(document.RootElement, "schema", "files");
        if (document.RootElement.GetProperty("schema").GetString() != "storycanvas-integrity-v1")
            throw new InvalidDataException("The runtime integrity schema is unsupported.");
        var files = document.RootElement.GetProperty("files");
        if (files.ValueKind != JsonValueKind.Array || files.GetArrayLength() != evidence.Count - 1)
            throw new InvalidDataException("The runtime integrity file count is invalid.");
        string? previous = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in files.EnumerateArray())
        {
            RequireScoProperties(item, "path", "size", "sha256");
            var path = RequiredScoString(item, "path", 128);
            if (!item.GetProperty("size").TryGetInt64(out var size) || size < 1
                || !Regex.IsMatch(item.GetProperty("sha256").GetString() ?? "", "\\A[0-9A-F]{64}\\z", RegexOptions.CultureInvariant)
                || path == "integrity.json" || !seen.Add(path)
                || previous != null && StringComparer.Ordinal.Compare(previous, path) >= 0
                || !evidence.TryGetValue(path, out var actual) || actual.Size != size
                || actual.Sha256 != item.GetProperty("sha256").GetString())
                throw new InvalidDataException("A runtime integrity record is missing, unordered, duplicate or mismatched.");
            previous = path;
        }
        if (!seen.SetEquals(evidence.Keys.Where(path => path != "integrity.json")))
            throw new InvalidDataException("The runtime integrity inventory is incomplete.");
    }

    private static (string CourseIdentifier, string Launch, string CompletionPolicy) ReadScoRuntimeMetadata(
        byte[] value, IReadOnlyDictionary<string, StoryScorm12ScoVerifiedFile> evidence)
    {
        using var document = ParseScoJson(value, "scorm-runtime.json");
        var root = document.RootElement;
        RequireScoProperties(root, "schema", "courseIdentifier", "launch", "runtime", "bootstrap", "completion", "score", "resume", "pageHide");
        if (root.GetProperty("schema").GetString() != "storycanvas-scorm12-runtime-v1")
            throw new InvalidDataException("The SCORM runtime metadata schema is unsupported.");
        var identifier = RequiredScoString(root, "courseIdentifier", 128);
        if (!CourseIdentifierPattern.IsMatch(identifier)) throw new InvalidDataException("The runtime course identifier is invalid.");
        var launch = root.GetProperty("launch"); RequireScoProperties(launch, "path", "sourceSize", "sourceSha256");
        var launchPath = RequiredScoString(launch, "path", 128);
        if (launchPath != "index.html" || !launch.GetProperty("sourceSize").TryGetInt64(out var sourceSize) || sourceSize < 1
            || !Regex.IsMatch(launch.GetProperty("sourceSha256").GetString() ?? "", "\\A[0-9A-F]{64}\\z", RegexOptions.CultureInvariant))
            throw new InvalidDataException("The runtime launch source evidence is invalid.");
        ReadScoScriptMetadata(root.GetProperty("runtime"), "storycanvas-scorm12-runtime.js", evidence);
        ReadScoScriptMetadata(root.GetProperty("bootstrap"), "storycanvas-scorm12-course.js", evidence);
        var completion = root.GetProperty("completion"); RequireScoProperties(completion, "policy", "controlId", "label", "statusId");
        var policy = RequiredScoString(completion, "policy", 64);
        if (policy != "explicit-finish-control" || completion.GetProperty("controlId").GetString() != "storycanvas-finish-course"
            || completion.GetProperty("label").GetString() != "Finish course" || completion.GetProperty("statusId").GetString() != "storycanvas-lms-status"
            || root.GetProperty("score").GetString() != "none" || root.GetProperty("resume").GetString() != "none"
            || root.GetProperty("pageHide").GetString() != "finish-without-inferring-completion")
            throw new InvalidDataException("The runtime tracking policy is outside the closed first SCO contract.");
        return (identifier, launchPath, policy);
    }

    private static void ReadScoScriptMetadata(JsonElement item, string expectedPath,
        IReadOnlyDictionary<string, StoryScorm12ScoVerifiedFile> evidence)
    {
        RequireScoProperties(item, "path", "size", "sha256");
        var path = RequiredScoString(item, "path", 128);
        if (path != expectedPath || !item.GetProperty("size").TryGetInt64(out var size) || size < 1
            || !evidence.TryGetValue(path, out var actual) || actual.Size != size
            || actual.Sha256 != item.GetProperty("sha256").GetString())
            throw new InvalidDataException("A runtime script metadata record does not match its exact file.");
    }

    private static (string Title, string[] Assets) ReadScoStaticManifest(byte[] value,
        IReadOnlyDictionary<string, StoryScorm12ScoVerifiedFile> evidence)
    {
        using var document = ParseScoJson(value, "manifest.json");
        var root = document.RootElement; RequireScoProperties(root, "schema", "title", "canvas", "slides", "assets");
        if (root.GetProperty("schema").GetString() != "storycanvas-html-plan-v1")
            throw new InvalidDataException("The base HTML manifest schema is unsupported.");
        var title = RequiredScoString(root, "title", 16384);
        var canvas = root.GetProperty("canvas"); RequireScoProperties(canvas, "width", "height");
        if (!canvas.GetProperty("width").TryGetDouble(out var width) || !double.IsFinite(width) || width <= 0
            || !canvas.GetProperty("height").TryGetDouble(out var height) || !double.IsFinite(height) || height <= 0)
            throw new InvalidDataException("The base HTML canvas is invalid.");
        var slides = root.GetProperty("slides");
        if (slides.ValueKind != JsonValueKind.Array || slides.GetArrayLength() is < 1 or > 256)
            throw new InvalidDataException("The base HTML slide list is invalid.");
        var expectedOrder = 0; var objectCount = 0;
        foreach (var slide in slides.EnumerateArray())
        {
            RequireScoProperties(slide, "order", "part", "id", "name", "scene", "objects");
            if (!slide.GetProperty("order").TryGetInt32(out var order) || order != expectedOrder++)
                throw new InvalidDataException("The base HTML slide order is invalid.");
            RequiredScoString(slide, "part", 4096); RequiredScoString(slide, "id", 256);
            RequiredScoString(slide, "name", 16384); RequiredScoString(slide, "scene", 16384);
            var objects = slide.GetProperty("objects");
            if (objects.ValueKind != JsonValueKind.Array || objects.GetArrayLength() > 512)
                throw new InvalidDataException("A base HTML object list is invalid.");
            foreach (var item in objects.EnumerateArray())
            {
                RequireScoProperties(item, "order", "id", "kind", "role", "image");
                objectCount++; if (objectCount > 131072) throw new InvalidDataException("The base HTML object count is too large.");
            }
        }
        var assets = root.GetProperty("assets");
        if (assets.ValueKind != JsonValueKind.Array || assets.GetArrayLength() > 4096)
            throw new InvalidDataException("The base HTML asset list is invalid.");
        var paths = new List<string>();
        foreach (var item in assets.EnumerateArray())
        {
            RequireScoProperties(item, "source", "path", "size", "sha256");
            RequiredScoString(item, "source", 4096); var path = RequiredScoString(item, "path", 128);
            if (!ScoAssetPath.IsMatch(path) || !item.GetProperty("size").TryGetInt64(out var size) || size < 1
                || !evidence.TryGetValue(path, out var actual) || actual.Size != size || actual.Sha256 != item.GetProperty("sha256").GetString()
                || paths.Contains(path, StringComparer.Ordinal))
                throw new InvalidDataException("A base HTML asset record is invalid, duplicate or mismatched.");
            paths.Add(path);
        }
        return (title, paths.ToArray());
    }

    private static void VerifyScoLaunch(byte[] value, string launch, IReadOnlyCollection<string> assets)
    {
        var html = ReadScoText(value, launch);
        const string button = "<button type=\"button\" id=\"storycanvas-finish-course\" disabled>Finish course</button>";
        const string status = "id=\"storycanvas-lms-status\" role=\"status\" aria-live=\"polite\"";
        const string runtimeTag = "<script src=\"storycanvas-scorm12-runtime.js\"></script>";
        const string bootstrapTag = "<script src=\"storycanvas-scorm12-course.js\"></script>";
        if (!html.StartsWith("<!doctype html>\n<html lang=\"en\">", StringComparison.OrdinalIgnoreCase)
            || CountOrdinal(html, button) != 1 || CountOrdinal(html, status) != 1
            || CountOrdinal(html, runtimeTag) != 1 || CountOrdinal(html, bootstrapTag) != 1
            || html.IndexOf(runtimeTag, StringComparison.Ordinal) > html.IndexOf(bootstrapTag, StringComparison.Ordinal)
            || !html.Contains("<main id=\"course\">", StringComparison.Ordinal)
            || !html.Contains("class=\"skip-link\" href=\"#course\"", StringComparison.Ordinal)
            || ScoForbiddenElement.IsMatch(html) || ScoEventAttribute.IsMatch(StoryHtmlExportVerifier.StartTags(html))
            || !StoryHtmlExportVerifier.HasExactlyTheExportPolicy(html))
            throw new InvalidDataException("The runtime launch document is outside its exact semantic/control/script boundary.");
        foreach (Match match in ScoUrlAttribute.Matches(html))
        {
            var name = match.Groups["name"].Value.ToLowerInvariant(); var url = match.Groups["value"].Value;
            var allowed = name == "href" ? url == "styles.css" || url == "#course" || Regex.IsMatch(url, "\\A#slide-[1-9][0-9]*\\z", RegexOptions.CultureInvariant)
                : url is "storycanvas-scorm12-runtime.js" or "storycanvas-scorm12-course.js" || assets.Contains(url);
            if (!allowed) throw new InvalidDataException("The runtime launch document contains an external or unsupported URL.");
        }
    }

    private static void VerifyScoStyles(byte[] value)
    {
        var css = ReadScoText(value, "styles.css"); var lowered = css.ToLowerInvariant();
        if (lowered.Contains("@import") || lowered.Contains("url(") || lowered.Contains("expression(")
            || lowered.Contains("javascript:") || lowered.Contains("http:") || lowered.Contains("https:") || lowered.Contains("//")
            || !css.Contains(":focus-visible", StringComparison.Ordinal) || !css.Contains("prefers-reduced-motion", StringComparison.Ordinal))
            throw new InvalidDataException("The runtime stylesheet is active, external or missing accessibility safeguards.");
    }

    private static JsonDocument ParseScoJson(byte[] value, string name)
    {
        if (value.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })) throw new InvalidDataException(name + " must be no-BOM UTF-8.");
        try { return JsonDocument.Parse(value, new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 32 }); }
        catch (JsonException exception) { throw new InvalidDataException(name + " is not strict bounded JSON.", exception); }
    }

    private static string ReadScoText(byte[] value, string name)
    {
        if (value.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })) throw new InvalidDataException(name + " must be no-BOM UTF-8.");
        try { return ScoUtf8.GetString(value); }
        catch (DecoderFallbackException exception) { throw new InvalidDataException(name + " is not strict UTF-8.", exception); }
    }

    private static void RequireScoProperties(JsonElement value, params string[] expected)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("A runtime JSON record is not an object.");
        var names = value.EnumerateObject().Select(item => item.Name).ToArray();
        if (names.Length != expected.Length || !new HashSet<string>(names, StringComparer.Ordinal).SetEquals(expected))
            throw new InvalidDataException("A runtime JSON record has missing, duplicate or unexpected properties.");
    }

    private static string RequiredScoString(JsonElement parent, string name, int maximum)
    {
        var value = parent.GetProperty(name);
        if (value.ValueKind != JsonValueKind.String) throw new InvalidDataException(name + " must be a string.");
        var result = value.GetString()!;
        if (string.IsNullOrWhiteSpace(result) || result.Length > maximum) throw new InvalidDataException(name + " is blank or too long.");
        return result;
    }

    private static void RejectScoReparse(FileSystemInfo item)
    {
        if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Symbolic links and reparse points are not allowed in a runtime output.");
    }
}
