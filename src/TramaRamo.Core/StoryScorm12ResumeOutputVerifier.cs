using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TramaRamo.Core;

public sealed record StoryScorm12ResumeOutputVerification(
    string Directory,
    string CourseIdentifier,
    string Title,
    string LaunchHref,
    string CompletionPolicy,
    string ResumePolicy,
    StoryScorm12RuntimeBoundary Runtime,
    IReadOnlyList<StoryScorm12ScoVerifiedFile> Files);

public static partial class StoryScorm12Packaging
{
    /// <summary>
    /// Independently verifies one completed local resume-enabled runtime
    /// output. It executes and writes nothing and does not classify or package
    /// the folder as a SCO.
    /// </summary>
    public static StoryScorm12ResumeOutputVerification VerifyResumeOutput(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var requested = Path.GetFullPath(directory);
        var root = Path.GetPathRoot(requested);
        var full = requested.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (requested == root || !Directory.Exists(full) || File.Exists(full))
            throw new DirectoryNotFoundException("The TramaRamo resume-output folder does not exist.");
        RejectScoReparse(new DirectoryInfo(full));

        var required = new HashSet<string>(StringComparer.Ordinal)
        {
            "index.html", "styles.css", "manifest.json", "integrity.json", "scorm-runtime.json",
            "storycanvas-scorm12-runtime.js", "storycanvas-scorm12-location.js", "storycanvas-scorm12-course.js"
        };
        var actual = new Dictionary<string, FileInfo>(StringComparer.Ordinal);
        var casePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        DirectoryInfo? assets = null;
        foreach (var entry in new DirectoryInfo(full).EnumerateFileSystemInfos())
        {
            RejectScoReparse(entry);
            if (!casePaths.Add(entry.Name))
                throw new InvalidDataException("The resume output contains case-colliding root paths.");
            if (entry is DirectoryInfo child)
            {
                if (child.Name != "assets" || assets != null)
                    throw new InvalidDataException("The resume output contains an unexpected directory.");
                assets = child;
            }
            else if (entry is FileInfo file)
            {
                if (!required.Contains(file.Name))
                    throw new InvalidDataException("The resume output contains an unexpected root file.");
                actual.Add(file.Name, file);
            }
        }
        if (!required.SetEquals(actual.Keys))
            throw new InvalidDataException("The resume output is missing its closed root inventory.");
        foreach (var entry in assets?.EnumerateFileSystemInfos() ?? Enumerable.Empty<FileSystemInfo>())
        {
            RejectScoReparse(entry);
            var relative = "assets/" + entry.Name;
            if (entry is not FileInfo file || !casePaths.Add(relative) || !ScoAssetPath.IsMatch(relative))
                throw new InvalidDataException("The resume assets contain a directory, unsafe name or case collision.");
            actual.Add(relative, file);
        }
        if (actual.Count > 4104)
            throw new InvalidDataException("The resume output exceeds its 4,096-asset boundary.");

        long total = 0;
        var bytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var item in actual)
        {
            var limit = item.Key.StartsWith("assets/", StringComparison.Ordinal) ? 64L * 1024 * 1024
                : item.Key.EndsWith(".json", StringComparison.Ordinal) ? 64L * 1024 * 1024
                : item.Key == "index.html" ? 128L * 1024 * 1024 : 1024L * 1024;
            if (item.Value.Length < 1 || item.Value.Length > limit || total > 512L * 1024 * 1024 - item.Value.Length)
                throw new InvalidDataException("The resume output exceeds a file or total byte boundary.");
            var content = File.ReadAllBytes(item.Value.FullName);
            if (content.LongLength != item.Value.Length)
                throw new IOException("A resume-output file changed while it was read.");
            total += content.LongLength;
            bytes.Add(item.Key, content);
        }
        var evidence = bytes.OrderBy(item => item.Key, StringComparer.Ordinal).Select(item =>
            new StoryScorm12ScoVerifiedFile(item.Key, item.Value.LongLength,
                Convert.ToHexString(SHA256.HashData(item.Value)))).ToList().AsReadOnly();
        var evidenceByPath = evidence.ToDictionary(item => item.RelativePath, StringComparer.Ordinal);

        if (!bytes["storycanvas-scorm12-runtime.js"].AsSpan().SequenceEqual(GetRuntimeScript().GetUtf8Bytes())
            || !bytes["storycanvas-scorm12-location.js"].AsSpan().SequenceEqual(EmbeddedLocation.Value.GetUtf8Bytes())
            || !bytes["storycanvas-scorm12-course.js"].AsSpan().SequenceEqual(EmbeddedResumeBootstrapBytes.Value))
            throw new InvalidDataException("The resume output does not contain the exact embedded local scripts.");
        ReadScoIntegrity(bytes["integrity.json"], evidenceByPath);
        var (courseIdentifier, launch, completionPolicy, resumePolicy) =
            ReadResumeRuntimeMetadata(bytes["scorm-runtime.json"], evidenceByPath);
        var (title, assetPaths) = ReadScoStaticManifest(bytes["manifest.json"], evidenceByPath);
        var physicalAssets = evidence.Where(file => file.RelativePath.StartsWith("assets/", StringComparison.Ordinal))
            .Select(file => file.RelativePath).ToArray();
        if (!assetPaths.OrderBy(path => path, StringComparer.Ordinal).SequenceEqual(physicalAssets))
            throw new InvalidDataException("The resume output's manifest and physical asset inventories disagree.");
        VerifyResumeLaunch(bytes["index.html"], launch, assetPaths);
        VerifyScoStyles(bytes["styles.css"]);
        return new StoryScorm12ResumeOutputVerification(full, courseIdentifier, title, launch,
            completionPolicy, resumePolicy, new StoryScorm12RuntimeBoundary(true, true, false, true), evidence);
    }

    private static (string CourseIdentifier, string Launch, string CompletionPolicy, string ResumePolicy)
        ReadResumeRuntimeMetadata(byte[] value,
            IReadOnlyDictionary<string, StoryScorm12ScoVerifiedFile> evidence)
    {
        using var document = ParseScoJson(value, "scorm-runtime.json");
        var root = document.RootElement;
        RequireScoProperties(root, "schema", "courseIdentifier", "launch", "scripts", "completion", "score", "resume", "pageHide");
        if (root.GetProperty("schema").GetString() != "storycanvas-scorm12-runtime-v2")
            throw new InvalidDataException("The resume runtime metadata schema is unsupported.");
        var identifier = RequiredScoString(root, "courseIdentifier", 128);
        if (!CourseIdentifierPattern.IsMatch(identifier))
            throw new InvalidDataException("The resume runtime course identifier is invalid.");
        var launch = root.GetProperty("launch");
        RequireScoProperties(launch, "path", "sourceSize", "sourceSha256");
        var launchPath = RequiredScoString(launch, "path", 128);
        if (launchPath != "index.html"
            || !launch.GetProperty("sourceSize").TryGetInt64(out var sourceSize) || sourceSize < 1
            || !Regex.IsMatch(launch.GetProperty("sourceSha256").GetString() ?? "", "\\A[0-9A-F]{64}\\z", RegexOptions.CultureInvariant))
            throw new InvalidDataException("The resume launch source evidence is invalid.");

        var scripts = root.GetProperty("scripts");
        if (scripts.ValueKind != JsonValueKind.Array || scripts.GetArrayLength() != 3)
            throw new InvalidDataException("The resume script metadata count is invalid.");
        string[] paths = ["storycanvas-scorm12-runtime.js", "storycanvas-scorm12-location.js", "storycanvas-scorm12-course.js"];
        string[] roles = ["lms-adapter", "location-model", "course-bootstrap"];
        var offset = 0;
        foreach (var script in scripts.EnumerateArray())
        {
            RequireScoProperties(script, "path", "size", "sha256", "role");
            var path = RequiredScoString(script, "path", 128);
            if (path != paths[offset] || script.GetProperty("role").GetString() != roles[offset]
                || !script.GetProperty("size").TryGetInt64(out var size) || size < 1
                || !evidence.TryGetValue(path, out var actual) || actual.Size != size
                || actual.Sha256 != script.GetProperty("sha256").GetString())
                throw new InvalidDataException("A resume script metadata record is unordered or mismatched.");
            offset++;
        }

        var completion = root.GetProperty("completion");
        RequireScoProperties(completion, "policy", "controlId", "label", "statusId");
        var completionPolicy = RequiredScoString(completion, "policy", 64);
        var resume = root.GetProperty("resume");
        RequireScoProperties(resume, "policy", "schema", "maximumSlides");
        var resumePolicy = RequiredScoString(resume, "policy", 64);
        if (completionPolicy != "explicit-finish-control"
            || completion.GetProperty("controlId").GetString() != "storycanvas-finish-course"
            || completion.GetProperty("label").GetString() != "Finish course"
            || completion.GetProperty("statusId").GetString() != "storycanvas-lms-status"
            || root.GetProperty("score").GetString() != "none"
            || resumePolicy != "static-slide-location-v1"
            || resume.GetProperty("schema").GetString() != "storycanvas-resume-v1"
            || !resume.GetProperty("maximumSlides").TryGetInt32(out var maximumSlides) || maximumSlides != 256
            || root.GetProperty("pageHide").GetString() != "capture-write-suspend-exit-commit-finish")
            throw new InvalidDataException("The resume tracking policy is outside the closed contract.");
        return (identifier, launchPath, completionPolicy, resumePolicy);
    }

    private static void VerifyResumeLaunch(byte[] value, string launch, IReadOnlyCollection<string> assets)
    {
        var html = ReadScoText(value, launch);
        const string button = "<button type=\"button\" id=\"storycanvas-finish-course\" disabled>Finish course</button>";
        const string status = "id=\"storycanvas-lms-status\" role=\"status\" aria-live=\"polite\"";
        string[] scripts =
        [
            "<script src=\"storycanvas-scorm12-runtime.js\"></script>",
            "<script src=\"storycanvas-scorm12-location.js\"></script>",
            "<script src=\"storycanvas-scorm12-course.js\"></script>"
        ];
        var scriptOffsets = scripts.Select(script => html.IndexOf(script, StringComparison.Ordinal)).ToArray();
        if (!html.StartsWith("<!doctype html>\n<html lang=\"en\">", StringComparison.OrdinalIgnoreCase)
            || CountOrdinal(html, button) != 1 || CountOrdinal(html, status) != 1
            || scripts.Any(script => CountOrdinal(html, script) != 1)
            || scriptOffsets.Any(offset => offset < 0)
            || !scriptOffsets.SequenceEqual(scriptOffsets.OrderBy(offset => offset))
            || !html.Contains("<main id=\"course\">", StringComparison.Ordinal)
            || !html.Contains("class=\"skip-link\" href=\"#course\"", StringComparison.Ordinal)
            || ScoForbiddenElement.IsMatch(html) || ScoEventAttribute.IsMatch(StoryHtmlExportVerifier.StartTags(html))
            || !StoryHtmlExportVerifier.HasExactlyTheExportPolicy(html))
            throw new InvalidDataException("The resume launch document is outside its semantic/control/script boundary.");
        foreach (Match match in ScoUrlAttribute.Matches(html))
        {
            var name = match.Groups["name"].Value.ToLowerInvariant();
            var url = match.Groups["value"].Value;
            var allowed = name == "href"
                ? url == "styles.css" || url == "#course" || Regex.IsMatch(url, "\\A#slide-[1-9][0-9]*\\z", RegexOptions.CultureInvariant)
                : url is "storycanvas-scorm12-runtime.js" or "storycanvas-scorm12-location.js" or "storycanvas-scorm12-course.js"
                    || assets.Contains(url);
            if (!allowed)
                throw new InvalidDataException("The resume launch document contains an external or unsupported URL.");
        }
    }
}
