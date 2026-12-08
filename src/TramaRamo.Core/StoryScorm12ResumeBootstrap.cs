using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace TramaRamo.Core;

public static partial class StoryScorm12Packaging
{
    private const string ResumeBootstrapResourceName = "TramaRamo.Core.Resources.storycanvas-scorm12-course-resume.js";
    private static readonly UTF8Encoding ResumeBootstrapUtf8 = new(false, true);
    private static readonly Lazy<byte[]> EmbeddedResumeBootstrapBytes = new(LoadResumeBootstrapBytes);
    private sealed record ResumeBootstrapAttestation(StoryScorm12ResumeIntegrationPlan Plan);
    private static readonly ConditionalWeakTable<StoryScorm12BootstrapScript, ResumeBootstrapAttestation> ResumeBootstrapScripts = new();

    public static StoryScorm12BootstrapScript RenderResumeBootstrap(StoryScorm12ResumeIntegrationPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!ResumeIntegrationPlans.TryGetValue(plan, out var attestation)
            || !ReferenceEquals(attestation.BasePlan, plan.BasePlan)
            || !ReferenceEquals(attestation.LocationScript, EmbeddedLocation.Value)
            || plan.LocationScriptPath != "storycanvas-scorm12-location.js"
            || plan.LocationScriptSize != attestation.LocationScript.Utf8Size
            || plan.LocationScriptSha256 != attestation.LocationScript.Sha256
            || plan.ResumeSchema != "storycanvas-resume-v1" || plan.MaximumSlides != 256
            || plan.PlannedRuntime is not { HasLmsApiAdapter: true, ReportsCompletion: true, ReportsScore: false, PersistsResumeState: true }
            || !EqualVerification(StoryHtmlExportVerifier.Verify(plan.BasePlan.SourceDirectory), attestation.Verification))
            throw new InvalidOperationException("Create a current exact resume-integration plan first.");
        var bytes = EmbeddedResumeBootstrapBytes.Value;
        var document = new StoryScorm12BootstrapScript(ResumeBootstrapUtf8.GetString(bytes), bytes.LongLength,
            Convert.ToHexString(SHA256.HashData(bytes)));
        ResumeBootstrapScripts.Add(document, new ResumeBootstrapAttestation(plan));
        return document;
    }

    private static byte[] LoadResumeBootstrapBytes()
    {
        using var stream = typeof(StoryScorm12Packaging).Assembly.GetManifestResourceStream(ResumeBootstrapResourceName)
            ?? throw new InvalidDataException("The embedded resume-aware SCORM bootstrap is missing.");
        if (stream.Length is < 2048 or > 32768)
            throw new InvalidDataException("The embedded resume-aware SCORM bootstrap exceeds its closed size boundary.");
        using var copy = new MemoryStream((int)stream.Length); stream.CopyTo(copy); var bytes = copy.ToArray();
        if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })) throw new InvalidDataException("The resume-aware bootstrap must be no-BOM UTF-8.");
        var text = ResumeBootstrapUtf8.GetString(bytes);
        string[] required = ["StoryCanvasScorm12Location", "readSuspendData", "writeResumeState", "clearResumeExit", "pagehide", "setCompletion(\"completed\")"];
        if (required.Any(token => !text.Contains(token, StringComparison.Ordinal))
            || text.Contains("fetch(", StringComparison.Ordinal) || text.Contains("XMLHttpRequest", StringComparison.Ordinal)
            || text.Contains("sendBeacon", StringComparison.Ordinal))
            throw new InvalidDataException("The resume-aware bootstrap left its closed local boundary.");
        return bytes;
    }
}
