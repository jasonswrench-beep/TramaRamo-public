using System.Runtime.CompilerServices;

namespace TramaRamo.Core;

public sealed record StoryScorm12ResumeIntegrationPlan(
    StoryScorm12ScoExportPlan BasePlan,
    string LocationScriptPath,
    long LocationScriptSize,
    string LocationScriptSha256,
    string ResumeSchema,
    int MaximumSlides,
    StoryScorm12RuntimeBoundary PlannedRuntime);

public static partial class StoryScorm12Packaging
{
    private sealed record ResumeIntegrationAttestation(
        StoryScorm12ScoExportPlan BasePlan,
        StoryScorm12LocationScript LocationScript,
        StoryHtmlExportVerification Verification);
    private static readonly ConditionalWeakTable<StoryScorm12ResumeIntegrationPlan, ResumeIntegrationAttestation> ResumeIntegrationPlans = new();

    /// <summary>
    /// Plans the exact location/LMS integration only. It does not replace the
    /// current no-resume runtime plan, render scripts, write or execute content.
    /// </summary>
    public static StoryScorm12ResumeIntegrationPlan CreateResumeIntegrationPlan(
        StoryScorm12ScoExportPlan basePlan,
        StoryScorm12LocationScript locationScript)
    {
        ArgumentNullException.ThrowIfNull(basePlan);
        ArgumentNullException.ThrowIfNull(locationScript);
        if (!TryGetScoExportPlanAttestation(basePlan, out var staticPlan, out var runtimeScript, out var verification)
            || staticPlan == null || runtimeScript == null || verification == null
            || !ReferenceEquals(locationScript, EmbeddedLocation.Value))
            throw new InvalidOperationException("Use a current SCO export plan and the exact embedded location model.");
        var current = StoryHtmlExportVerifier.Verify(basePlan.SourceDirectory);
        const string locationPath = "storycanvas-scorm12-location.js";
        if (!EqualVerification(current, verification)
            || basePlan.ResumePolicy != StoryScorm12ResumePolicy.None
            || basePlan.PlannedRuntime is not { HasLmsApiAdapter: true, ReportsCompletion: true, ReportsScore: false, PersistsResumeState: false }
            || basePlan.SourceFiles.Any(file => file.RelativePath.Equals(locationPath, StringComparison.OrdinalIgnoreCase))
            || locationPath.Equals(basePlan.RuntimeScriptPath, StringComparison.OrdinalIgnoreCase)
            || locationPath.Equals(basePlan.BootstrapScriptPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The base runtime plan or verified source is outside the resume-integration boundary.");
        var plan = new StoryScorm12ResumeIntegrationPlan(
            basePlan,
            locationPath,
            locationScript.Utf8Size,
            locationScript.Sha256,
            "storycanvas-resume-v1",
            256,
            new StoryScorm12RuntimeBoundary(true, true, false, true));
        ResumeIntegrationPlans.Add(plan, new ResumeIntegrationAttestation(basePlan, locationScript, current));
        return plan;
    }
}
