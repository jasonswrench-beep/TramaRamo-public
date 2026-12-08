using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TramaRamo.Core;

public sealed record StoryScorm12RuntimeMetadataDocument(string Json, long Utf8Size, string Sha256)
{
    public byte[] GetUtf8Bytes() => new UTF8Encoding(false, true).GetBytes(Json);
}

public static partial class StoryScorm12Packaging
{
    private sealed record ResumeMetadataAttestation(StoryScorm12ResumeOutputPlan Plan);
    private static readonly ConditionalWeakTable<StoryScorm12RuntimeMetadataDocument, ResumeMetadataAttestation> ResumeMetadataDocuments = new();
    private static readonly UTF8Encoding ResumeMetadataUtf8 = new(false, true);

    /// <summary>
    /// Renders deterministic closed resume-enabled runtime metadata only.
    /// It writes, packages and executes nothing.
    /// </summary>
    public static StoryScorm12RuntimeMetadataDocument RenderResumeRuntimeMetadata(
        StoryScorm12ResumeOutputPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!ResumeOutputPlans.TryGetValue(plan, out var attestation)
            || !ReferenceEquals(attestation.IntegrationPlan, plan.IntegrationPlan)
            || !ResumeIntegrationPlans.TryGetValue(plan.IntegrationPlan, out var integrationAttestation)
            || plan.ScriptOrder.Count != 3
            || !plan.ScriptOrder.SequenceEqual([plan.RuntimeScriptPath, plan.LocationScriptPath, plan.BootstrapScriptPath])
            || plan.ResumePolicy != "static-slide-location-v1"
            || plan.IntegrationPlan.ResumeSchema != "storycanvas-resume-v1"
            || plan.IntegrationPlan.MaximumSlides != 256
            || plan.Runtime is not { HasLmsApiAdapter: true, ReportsCompletion: true, ReportsScore: false, PersistsResumeState: true }
            || !EqualVerification(StoryHtmlExportVerifier.Verify(plan.IntegrationPlan.BasePlan.SourceDirectory), integrationAttestation.Verification))
            throw new InvalidOperationException("Create a current exact resume-output plan first.");
        var basePlan = plan.IntegrationPlan.BasePlan;
        var json = JsonSerializer.Serialize(new
        {
            schema = "storycanvas-scorm12-runtime-v2",
            courseIdentifier = basePlan.CourseIdentifier,
            launch = new { path = basePlan.LaunchHref, sourceSize = basePlan.SourceLaunchFile.Size, sourceSha256 = basePlan.SourceLaunchFile.Sha256 },
            scripts = new object[]
            {
                new { path = plan.RuntimeScriptPath, size = basePlan.RuntimeScriptSize, sha256 = basePlan.RuntimeScriptSha256, role = "lms-adapter" },
                new { path = plan.LocationScriptPath, size = plan.IntegrationPlan.LocationScriptSize, sha256 = plan.IntegrationPlan.LocationScriptSha256, role = "location-model" },
                new { path = plan.BootstrapScriptPath, size = plan.BootstrapScriptSize, sha256 = plan.BootstrapScriptSha256, role = "course-bootstrap" }
            },
            completion = new { policy = "explicit-finish-control", controlId = basePlan.FinishControlId, label = basePlan.FinishControlLabel, statusId = basePlan.StatusRegionId },
            score = "none",
            resume = new { policy = plan.ResumePolicy, schema = plan.IntegrationPlan.ResumeSchema, maximumSlides = plan.IntegrationPlan.MaximumSlides },
            pageHide = "capture-write-suspend-exit-commit-finish"
        });
        var bytes = ResumeMetadataUtf8.GetBytes(json);
        var document = new StoryScorm12RuntimeMetadataDocument(json, bytes.LongLength,
            Convert.ToHexString(SHA256.HashData(bytes)));
        ResumeMetadataDocuments.Add(document, new ResumeMetadataAttestation(plan));
        return document;
    }
}
