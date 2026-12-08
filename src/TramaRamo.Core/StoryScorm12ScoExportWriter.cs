using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TramaRamo.Core;

public sealed record StoryScorm12ScoExportFile(string RelativePath, long Size, string Sha256);
public sealed record StoryScorm12ScoExportWriteResult(
    string DestinationDirectory,
    string LaunchHref,
    IReadOnlyList<StoryScorm12ScoExportFile> Files);

public static partial class StoryScorm12Packaging
{
    private static readonly UTF8Encoding ScoUtf8 = new(false, true);

    /// <summary>
    /// Writes a new local runtime-enabled folder only. The verified static
    /// source stays unchanged, and no manifest, ZIP, LMS call or publication
    /// is produced.
    /// </summary>
    public static StoryScorm12ScoExportWriteResult WriteScoExport(
        StoryScorm12ScoExportPlan plan,
        StoryScorm12BootstrapScript bootstrap,
        string destinationDirectory)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(bootstrap);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);
        if (!TryGetScoExportPlanAttestation(plan, out var staticPlan, out var runtimeScript, out var verification)
            || staticPlan == null || runtimeScript == null || verification == null
            || !TryGetBootstrapAttestation(bootstrap, out var bootstrapPlan)
            || !ReferenceEquals(bootstrapPlan, plan))
            throw new InvalidOperationException("Render a current bootstrap from this exact SCO export plan.");
        VerifyScoWriterInputs(plan, staticPlan, runtimeScript, verification, bootstrap);

        var destination = ValidateFreshScoDirectory(destinationDirectory, plan.SourceDirectory);
        var parent = Path.GetDirectoryName(destination)!;
        var staging = Path.Combine(parent, "." + Path.GetFileName(destination)
            + ".storycanvas-" + Guid.NewGuid().ToString("N"));
        try
        {
            if (Directory.Exists(staging) || File.Exists(staging))
                throw new IOException("The owned SCO export staging path already exists.");
            Directory.CreateDirectory(staging);
            foreach (var file in plan.SourceFiles)
            {
                if (file.RelativePath is "index.html" or "integrity.json") continue;
                WriteScoFile(staging, file.RelativePath, ReadVerifiedSourceFile(staticPlan, file));
            }

            var sourceIndex = ReadVerifiedSourceFile(staticPlan, plan.SourceLaunchFile);
            var index = InjectScoLaunchDocument(sourceIndex, plan);
            WriteScoFile(staging, plan.LaunchHref, index);
            WriteScoFile(staging, plan.RuntimeScriptPath, runtimeScript.GetUtf8Bytes());
            WriteScoFile(staging, plan.BootstrapScriptPath, bootstrap.GetUtf8Bytes());
            WriteScoFile(staging, "scorm-runtime.json", BuildScoRuntimeMetadata(plan, bootstrap));

            var withoutIntegrity = EnumerateScoOutput(staging);
            var expectedWithoutIntegrity = plan.SourceFiles.Where(file => file.RelativePath != "integrity.json")
                .Select(file => file.RelativePath)
                .Concat([plan.RuntimeScriptPath, plan.BootstrapScriptPath, "scorm-runtime.json"])
                .OrderBy(path => path, StringComparer.Ordinal).ToArray();
            if (!withoutIntegrity.Select(file => file.RelativePath).SequenceEqual(expectedWithoutIntegrity)
                || expectedWithoutIntegrity.Distinct(StringComparer.OrdinalIgnoreCase).Count() != expectedWithoutIntegrity.Length)
                throw new IOException("The staged SCO export has an unexpected or case-colliding file inventory.");
            var integrity = ScoUtf8.GetBytes(JsonSerializer.Serialize(new
            {
                schema = "storycanvas-integrity-v1",
                files = withoutIntegrity.Select(file => new
                {
                    path = file.RelativePath, size = file.Size, sha256 = file.Sha256
                }).ToArray()
            }));
            WriteScoFile(staging, "integrity.json", integrity);
            var completed = EnumerateScoOutput(staging);
            var expectedCompleted = expectedWithoutIntegrity.Append("integrity.json")
                .OrderBy(path => path, StringComparer.Ordinal).ToArray();
            if (!completed.Select(file => file.RelativePath).SequenceEqual(expectedCompleted))
                throw new IOException("The completed SCO export has an unexpected file inventory.");
            VerifyScoWriterInputs(plan, staticPlan, runtimeScript, verification, bootstrap);
            var destinationAgain = ValidateFreshScoDirectory(destination, plan.SourceDirectory);
            if (destinationAgain != destination || !completed.SequenceEqual(EnumerateScoOutput(staging)))
                throw new IOException("The staged SCO export changed before commit.");
            Directory.Move(staging, destination);
            return new StoryScorm12ScoExportWriteResult(destination, plan.LaunchHref, completed);
        }
        catch
        {
            CleanupScoDirectory(staging);
            throw;
        }
    }

    private static void VerifyScoWriterInputs(
        StoryScorm12ScoExportPlan plan,
        StoryScorm12PackagePlan staticPlan,
        StoryScorm12RuntimeScript runtimeScript,
        StoryHtmlExportVerification verification,
        StoryScorm12BootstrapScript bootstrap)
    {
        var current = StoryHtmlExportVerifier.Verify(plan.SourceDirectory);
        var bootstrapBytes = bootstrap.GetUtf8Bytes();
        if (!EqualVerification(current, verification)
            || !PackagePlans.TryGetValue(staticPlan, out var packageAttestation)
            || !EqualVerification(current, packageAttestation.Verification)
            || plan.SourceDirectory != staticPlan.SourceDirectory
            || plan.SourceLaunchFile != staticPlan.Files.Single(file => file.RelativePath == "index.html")
            || !plan.SourceFiles.SequenceEqual(staticPlan.Files)
            || plan.RuntimeScriptSize != runtimeScript.Utf8Size || plan.RuntimeScriptSha256 != runtimeScript.Sha256
            || plan.RuntimeScriptPath != "storycanvas-scorm12-runtime.js"
            || plan.BootstrapScriptPath != "storycanvas-scorm12-course.js"
            || bootstrap.Utf8Size != bootstrapBytes.LongLength
            || bootstrap.Sha256 != Convert.ToHexString(SHA256.HashData(bootstrapBytes))
            || plan.FinishControlId != "storycanvas-finish-course" || plan.FinishControlLabel != "Finish course"
            || plan.StatusRegionId != "storycanvas-lms-status"
            || plan.CompletionPolicy != StoryScorm12CompletionPolicy.ExplicitFinishControl
            || plan.ScorePolicy != StoryScorm12ScorePolicy.None || plan.ResumePolicy != StoryScorm12ResumePolicy.None
            || !plan.InitializeOnDomReady || !plan.FinishIncompleteSessionOnPageHide || plan.TargetScormType != "sco"
            || plan.PlannedRuntime is not { HasLmsApiAdapter: true, ReportsCompletion: true, ReportsScore: false, PersistsResumeState: false })
            throw new InvalidOperationException("The SCO export plan, source or runtime documents changed before writing.");
    }

    private static byte[] InjectScoLaunchDocument(byte[] source, StoryScorm12ScoExportPlan plan)
    {
        string html;
        try { html = ScoUtf8.GetString(source); }
        catch (DecoderFallbackException exception) { throw new InvalidDataException("The launch document is not strict UTF-8.", exception); }
        if (source.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })
            || CountOrdinal(html, "</main>") != 1 || CountOrdinal(html, "</body>") != 1
            // Security review T-L3: slide text is HTML-encoded, so ="value" can only be an attribute; the same words in text do not block.
            || html.Contains("=\"" + plan.FinishControlId + "\"", StringComparison.Ordinal)
            || html.Contains("=\"" + plan.RuntimeScriptPath + "\"", StringComparison.Ordinal)
            || html.Contains("=\"" + plan.BootstrapScriptPath + "\"", StringComparison.Ordinal))
            throw new InvalidDataException("The launch document is outside the exact runtime-injection boundary.");
        var controls = "<section aria-labelledby=\"storycanvas-finish-title\">\n"
            + "<h2 id=\"storycanvas-finish-title\">Course completion</h2>\n"
            + "<button type=\"button\" id=\"" + plan.FinishControlId + "\" disabled>" + plan.FinishControlLabel + "</button>\n"
            + "<p id=\"" + plan.StatusRegionId + "\" role=\"status\" aria-live=\"polite\">Course tracking has not initialized.</p>\n"
            + "</section>\n";
        var scripts = "<script src=\"" + plan.RuntimeScriptPath + "\"></script>\n"
            + "<script src=\"" + plan.BootstrapScriptPath + "\"></script>\n";
        html = html.Replace("</main>", controls + "</main>", StringComparison.Ordinal)
            .Replace("</body>", scripts + "</body>", StringComparison.Ordinal);
        return ScoUtf8.GetBytes(html);
    }

    private static byte[] BuildScoRuntimeMetadata(StoryScorm12ScoExportPlan plan,
        StoryScorm12BootstrapScript bootstrap) => ScoUtf8.GetBytes(JsonSerializer.Serialize(new
    {
        schema = "storycanvas-scorm12-runtime-v1",
        courseIdentifier = plan.CourseIdentifier,
        launch = new { path = plan.LaunchHref, sourceSize = plan.SourceLaunchFile.Size, sourceSha256 = plan.SourceLaunchFile.Sha256 },
        runtime = new { path = plan.RuntimeScriptPath, size = plan.RuntimeScriptSize, sha256 = plan.RuntimeScriptSha256 },
        bootstrap = new { path = plan.BootstrapScriptPath, size = bootstrap.Utf8Size, sha256 = bootstrap.Sha256 },
        completion = new { policy = "explicit-finish-control", controlId = plan.FinishControlId, label = plan.FinishControlLabel, statusId = plan.StatusRegionId },
        score = "none",
        resume = "none",
        pageHide = "finish-without-inferring-completion"
    }));

    private static void WriteScoFile(string root, string relativePath, byte[] bytes)
    {
        if (!IsSafePackagePath(relativePath)) throw new InvalidDataException("The SCO output path is unsafe.");
        var path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            1024 * 1024, FileOptions.SequentialScan);
        output.Write(bytes);
        output.Flush(flushToDisk: true);
    }

    private static IReadOnlyList<StoryScorm12ScoExportFile> EnumerateScoOutput(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => (Path: path, RelativePath: Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/')))
            .OrderBy(item => item.RelativePath, StringComparer.Ordinal)
            .Select(item =>
            {
                var info = new FileInfo(item.Path);
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || !IsSafePackagePath(item.RelativePath))
                    throw new IOException("The staged SCO export contains an unsafe file.");
                using var input = new FileStream(item.Path, FileMode.Open, FileAccess.Read, FileShare.Read,
                    1024 * 1024, FileOptions.SequentialScan);
                return new StoryScorm12ScoExportFile(item.RelativePath, info.Length,
                    Convert.ToHexString(SHA256.HashData(input)));
            }).ToList().AsReadOnly();

    private static string ValidateFreshScoDirectory(string value, string sourceDirectory)
    {
        var destination = Path.GetFullPath(value).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var root = Path.GetPathRoot(destination);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var leaf = Path.GetFileName(destination);
        if (destination.Equals(root, comparison) || string.IsNullOrWhiteSpace(leaf) || leaf.Length > 200
            || leaf != leaf.Trim() || leaf.Any(char.IsControl) || File.Exists(destination) || Directory.Exists(destination))
            throw new IOException("SCO export writing requires one new local destination folder.");
        var parent = Path.GetDirectoryName(destination);
        if (string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent))
            throw new DirectoryNotFoundException("The SCO export destination parent does not exist.");
        for (DirectoryInfo? item = new(parent); item != null; item = item.Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("SCO export writing cannot traverse a symbolic link or reparse point.");
        var source = Path.GetFullPath(sourceDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var relative = Path.GetRelativePath(source, destination);
        if (!relative.StartsWith(".." + Path.DirectorySeparatorChar, comparison)
            && relative != ".." && !Path.IsPathRooted(relative))
            throw new IOException("The SCO export destination must be outside its verified static source folder.");
        return destination;
    }

    private static int CountOrdinal(string value, string token)
    {
        var count = 0;
        var offset = 0;
        while ((offset = value.IndexOf(token, offset, StringComparison.Ordinal)) >= 0)
        {
            count++;
            offset += token.Length;
        }
        return count;
    }

    private static void CleanupScoDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
