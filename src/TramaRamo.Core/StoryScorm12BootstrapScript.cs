using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace TramaRamo.Core;

public sealed record StoryScorm12BootstrapScript(string JavaScript, long Utf8Size, string Sha256)
{
    public byte[] GetUtf8Bytes() => new UTF8Encoding(false, true).GetBytes(JavaScript);
}

public static partial class StoryScorm12Packaging
{
    private const string BootstrapResourceName = "TramaRamo.Core.Resources.storycanvas-scorm12-course.js";
    private static readonly UTF8Encoding BootstrapUtf8 = new(false, true);
    private static readonly Lazy<byte[]> EmbeddedBootstrapBytes = new(LoadBootstrapBytes);
    private sealed record BootstrapAttestation(StoryScorm12ScoExportPlan Plan);
    private static readonly ConditionalWeakTable<StoryScorm12BootstrapScript, BootstrapAttestation> BootstrapScripts = new();

    /// <summary>
    /// Renders the exact fixed-policy bootstrap for a current attested SCO
    /// export plan. It returns bytes only and writes or executes nothing.
    /// </summary>
    public static StoryScorm12BootstrapScript RenderScoBootstrap(StoryScorm12ScoExportPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!TryGetScoExportPlanAttestation(plan, out var staticPlan, out var runtimeScript, out var verification)
            || staticPlan == null || runtimeScript == null || verification == null
            || !PackagePlans.TryGetValue(staticPlan, out var packageAttestation)
            || !ReferenceEquals(runtimeScript, EmbeddedRuntime.Value))
            throw new InvalidOperationException("Create a current attested SCO export plan first.");
        var current = StoryHtmlExportVerifier.Verify(plan.SourceDirectory);
        if (!EqualVerification(current, verification) || !EqualVerification(current, packageAttestation.Verification)
            || plan.SourceDirectory != staticPlan.SourceDirectory
            || plan.CourseIdentifier != staticPlan.CourseIdentifier || plan.CourseTitle != staticPlan.CourseTitle
            || plan.LaunchHref != "index.html" || plan.SourceLaunchFile != staticPlan.Files.Single(file => file.RelativePath == "index.html")
            || plan.RuntimeScriptPath != "storycanvas-scorm12-runtime.js"
            || plan.RuntimeScriptSize != runtimeScript.Utf8Size || plan.RuntimeScriptSha256 != runtimeScript.Sha256
            || plan.BootstrapScriptPath != "storycanvas-scorm12-course.js"
            || plan.FinishControlId != "storycanvas-finish-course" || plan.FinishControlLabel != "Finish course"
            || plan.StatusRegionId != "storycanvas-lms-status"
            || plan.CompletionPolicy != StoryScorm12CompletionPolicy.ExplicitFinishControl
            || plan.ScorePolicy != StoryScorm12ScorePolicy.None || plan.ResumePolicy != StoryScorm12ResumePolicy.None
            || !plan.InitializeOnDomReady || !plan.FinishIncompleteSessionOnPageHide || plan.TargetScormType != "sco"
            || plan.PlannedRuntime is not { HasLmsApiAdapter: true, ReportsCompletion: true, ReportsScore: false, PersistsResumeState: false }
            || !plan.SourceFiles.SequenceEqual(staticPlan.Files))
            throw new InvalidOperationException("The SCO export plan or verified source changed before bootstrap rendering.");

        var bytes = EmbeddedBootstrapBytes.Value;
        var document = new StoryScorm12BootstrapScript(BootstrapUtf8.GetString(bytes), bytes.LongLength,
            Convert.ToHexString(SHA256.HashData(bytes)));
        BootstrapScripts.Add(document, new BootstrapAttestation(plan));
        return document;
    }

    internal static bool TryGetBootstrapAttestation(StoryScorm12BootstrapScript document, out StoryScorm12ScoExportPlan? plan)
    {
        if (BootstrapScripts.TryGetValue(document, out var attestation))
        {
            plan = attestation.Plan;
            return true;
        }
        plan = null;
        return false;
    }

    private static byte[] LoadBootstrapBytes()
    {
        using var stream = typeof(StoryScorm12Packaging).Assembly.GetManifestResourceStream(BootstrapResourceName)
            ?? throw new InvalidDataException("The embedded SCORM 1.2 course bootstrap is missing.");
        if (stream.Length is < 2048 or > 32768)
            throw new InvalidDataException("The embedded SCORM 1.2 course bootstrap exceeds its closed size boundary.");
        using var copy = new MemoryStream((int)stream.Length);
        stream.CopyTo(copy);
        var bytes = copy.ToArray();
        if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            throw new InvalidDataException("The embedded SCORM 1.2 course bootstrap must be no-BOM UTF-8.");
        var text = BootstrapUtf8.GetString(bytes);
        string[] required =
        [
            "storycanvas-finish-course", "storycanvas-lms-status", "DOMContentLoaded", "pagehide",
            "setCompletion(\"completed\")", "runtime.commit()", "runtime.finish()"
        ];
        if (required.Any(token => !text.Contains(token, StringComparison.Ordinal))
            || text.Contains("fetch(", StringComparison.Ordinal)
            || text.Contains("XMLHttpRequest", StringComparison.Ordinal)
            || text.Contains("sendBeacon", StringComparison.Ordinal))
            throw new InvalidDataException("The embedded SCORM 1.2 course bootstrap left its closed local boundary.");
        return bytes;
    }
}
