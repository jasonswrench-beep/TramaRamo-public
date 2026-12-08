using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TramaRamo.Core;

public sealed record StoryScorm12ResumeOutputWriteResult(
    string DestinationDirectory,
    string LaunchHref,
    IReadOnlyList<StoryScorm12ScoExportFile> Files);

public static partial class StoryScorm12Packaging
{
    /// <summary>
    /// Writes one new local resume-enabled runtime folder. The verified static
    /// source stays unchanged, and no manifest, ZIP, LMS call or publication
    /// is produced.
    /// </summary>
    public static StoryScorm12ResumeOutputWriteResult WriteResumeOutput(
        StoryScorm12ResumeOutputPlan plan,
        StoryScorm12RuntimeMetadataDocument metadata,
        string destinationDirectory)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);
        if (!ResumeOutputPlans.TryGetValue(plan, out var outputAttestation)
            || !ResumeMetadataDocuments.TryGetValue(metadata, out var metadataAttestation)
            || !ReferenceEquals(metadataAttestation.Plan, plan)
            || !ReferenceEquals(outputAttestation.IntegrationPlan, plan.IntegrationPlan)
            || !ResumeIntegrationPlans.TryGetValue(plan.IntegrationPlan, out var integrationAttestation)
            || !ResumeBootstrapScripts.TryGetValue(outputAttestation.Bootstrap, out var bootstrapAttestation)
            || !ReferenceEquals(bootstrapAttestation.Plan, plan.IntegrationPlan)
            || !TryGetScoExportPlanAttestation(plan.IntegrationPlan.BasePlan,
                out var staticPlan, out var runtimeScript, out var baseVerification)
            || staticPlan == null || runtimeScript == null || baseVerification == null)
            throw new InvalidOperationException("Create current exact resume output and metadata documents first.");
        VerifyResumeWriterInputs(plan, metadata, outputAttestation.Bootstrap,
            integrationAttestation.LocationScript, staticPlan, runtimeScript, baseVerification);

        var basePlan = plan.IntegrationPlan.BasePlan;
        var destination = ValidateFreshScoDirectory(destinationDirectory, basePlan.SourceDirectory);
        var parent = Path.GetDirectoryName(destination)!;
        var staging = Path.Combine(parent, "." + Path.GetFileName(destination)
            + ".storycanvas-" + Guid.NewGuid().ToString("N"));
        try
        {
            if (Directory.Exists(staging) || File.Exists(staging))
                throw new IOException("The owned resume-output staging path already exists.");
            Directory.CreateDirectory(staging);
            foreach (var file in basePlan.SourceFiles)
            {
                if (file.RelativePath is "index.html" or "integrity.json") continue;
                WriteScoFile(staging, file.RelativePath, ReadVerifiedSourceFile(staticPlan, file));
            }

            var sourceIndex = ReadVerifiedSourceFile(staticPlan, basePlan.SourceLaunchFile);
            WriteScoFile(staging, plan.IntegrationPlan.BasePlan.LaunchHref,
                InjectResumeLaunchDocument(sourceIndex, plan));
            WriteScoFile(staging, plan.RuntimeScriptPath, runtimeScript.GetUtf8Bytes());
            WriteScoFile(staging, plan.LocationScriptPath, integrationAttestation.LocationScript.GetUtf8Bytes());
            WriteScoFile(staging, plan.BootstrapScriptPath, outputAttestation.Bootstrap.GetUtf8Bytes());
            WriteScoFile(staging, "scorm-runtime.json", metadata.GetUtf8Bytes());

            var withoutIntegrity = EnumerateScoOutput(staging);
            var expectedWithoutIntegrity = basePlan.SourceFiles
                .Where(file => file.RelativePath != "integrity.json")
                .Select(file => file.RelativePath)
                .Concat(plan.ScriptOrder)
                .Append("scorm-runtime.json")
                .OrderBy(path => path, StringComparer.Ordinal).ToArray();
            if (!withoutIntegrity.Select(file => file.RelativePath).SequenceEqual(expectedWithoutIntegrity)
                || expectedWithoutIntegrity.Distinct(StringComparer.OrdinalIgnoreCase).Count() != expectedWithoutIntegrity.Length)
                throw new IOException("The staged resume output has an unexpected or case-colliding file inventory.");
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
                throw new IOException("The completed resume output has an unexpected file inventory.");

            VerifyResumeWriterInputs(plan, metadata, outputAttestation.Bootstrap,
                integrationAttestation.LocationScript, staticPlan, runtimeScript, baseVerification);
            var destinationAgain = ValidateFreshScoDirectory(destination, basePlan.SourceDirectory);
            if (destinationAgain != destination || !completed.SequenceEqual(EnumerateScoOutput(staging)))
                throw new IOException("The staged resume output changed before commit.");
            Directory.Move(staging, destination);
            return new StoryScorm12ResumeOutputWriteResult(destination, basePlan.LaunchHref, completed);
        }
        catch
        {
            CleanupScoDirectory(staging);
            throw;
        }
    }

    private static void VerifyResumeWriterInputs(
        StoryScorm12ResumeOutputPlan plan,
        StoryScorm12RuntimeMetadataDocument metadata,
        StoryScorm12BootstrapScript bootstrap,
        StoryScorm12LocationScript location,
        StoryScorm12PackagePlan staticPlan,
        StoryScorm12RuntimeScript runtime,
        StoryHtmlExportVerification verification)
    {
        var current = StoryHtmlExportVerifier.Verify(plan.IntegrationPlan.BasePlan.SourceDirectory);
        var metadataBytes = metadata.GetUtf8Bytes();
        var bootstrapBytes = bootstrap.GetUtf8Bytes();
        var locationBytes = location.GetUtf8Bytes();
        var runtimeBytes = runtime.GetUtf8Bytes();
        var basePlan = plan.IntegrationPlan.BasePlan;
        if (!EqualVerification(current, verification)
            || !PackagePlans.TryGetValue(staticPlan, out var packageAttestation)
            || !EqualVerification(current, packageAttestation.Verification)
            || basePlan.SourceDirectory != staticPlan.SourceDirectory
            || !basePlan.SourceFiles.SequenceEqual(staticPlan.Files)
            || basePlan.SourceLaunchFile != staticPlan.Files.Single(file => file.RelativePath == "index.html")
            || plan.ScriptOrder.Count != 3
            || !plan.ScriptOrder.SequenceEqual([plan.RuntimeScriptPath, plan.LocationScriptPath, plan.BootstrapScriptPath])
            || plan.RuntimeScriptPath != "storycanvas-scorm12-runtime.js"
            || plan.LocationScriptPath != "storycanvas-scorm12-location.js"
            || plan.BootstrapScriptPath != "storycanvas-scorm12-course.js"
            || plan.ResumePolicy != "static-slide-location-v1"
            || plan.IntegrationPlan.ResumeSchema != "storycanvas-resume-v1"
            || plan.IntegrationPlan.MaximumSlides != 256
            || plan.Runtime is not { HasLmsApiAdapter: true, ReportsCompletion: true, ReportsScore: false, PersistsResumeState: true }
            || runtime.Utf8Size != runtimeBytes.LongLength
            || runtime.Sha256 != Convert.ToHexString(SHA256.HashData(runtimeBytes))
            || basePlan.RuntimeScriptSize != runtime.Utf8Size
            || basePlan.RuntimeScriptSha256 != runtime.Sha256
            || location.Utf8Size != locationBytes.LongLength
            || location.Sha256 != Convert.ToHexString(SHA256.HashData(locationBytes))
            || plan.IntegrationPlan.LocationScriptSize != location.Utf8Size
            || plan.IntegrationPlan.LocationScriptSha256 != location.Sha256
            || bootstrap.Utf8Size != bootstrapBytes.LongLength
            || bootstrap.Sha256 != Convert.ToHexString(SHA256.HashData(bootstrapBytes))
            || plan.BootstrapScriptSize != bootstrap.Utf8Size
            || plan.BootstrapScriptSha256 != bootstrap.Sha256
            || metadata.Utf8Size != metadataBytes.LongLength
            || metadata.Sha256 != Convert.ToHexString(SHA256.HashData(metadataBytes)))
            throw new InvalidOperationException("The resume output plan, source or exact runtime documents changed before writing.");
    }

    private static byte[] InjectResumeLaunchDocument(byte[] source, StoryScorm12ResumeOutputPlan plan)
    {
        string html;
        try { html = ScoUtf8.GetString(source); }
        catch (DecoderFallbackException exception) { throw new InvalidDataException("The launch document is not strict UTF-8.", exception); }
        var basePlan = plan.IntegrationPlan.BasePlan;
        if (source.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })
            || CountOrdinal(html, "</main>") != 1 || CountOrdinal(html, "</body>") != 1
            // Security review T-L3: only attribute values block, not the same words in encoded slide text.
            || html.Contains("=\"" + basePlan.FinishControlId + "\"", StringComparison.Ordinal)
            || plan.ScriptOrder.Any(path => html.Contains("=\"" + path + "\"", StringComparison.Ordinal)))
            throw new InvalidDataException("The launch document is outside the exact resume-runtime injection boundary.");
        var controls = "<section aria-labelledby=\"storycanvas-finish-title\">\n"
            + "<h2 id=\"storycanvas-finish-title\">Course completion</h2>\n"
            + "<button type=\"button\" id=\"" + basePlan.FinishControlId + "\" disabled>" + basePlan.FinishControlLabel + "</button>\n"
            + "<p id=\"" + basePlan.StatusRegionId + "\" role=\"status\" aria-live=\"polite\">Course tracking has not initialized.</p>\n"
            + "</section>\n";
        var scripts = string.Concat(plan.ScriptOrder.Select(path => "<script src=\"" + path + "\"></script>\n"));
        html = html.Replace("</main>", controls + "</main>", StringComparison.Ordinal)
            .Replace("</body>", scripts + "</body>", StringComparison.Ordinal);
        return ScoUtf8.GetBytes(html);
    }

}
