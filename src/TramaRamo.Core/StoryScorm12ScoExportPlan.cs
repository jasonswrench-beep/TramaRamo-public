using System.Runtime.CompilerServices;

namespace TramaRamo.Core;

public enum StoryScorm12CompletionPolicy
{
    ExplicitFinishControl
}

public enum StoryScorm12ScorePolicy
{
    None
}

public enum StoryScorm12ResumePolicy
{
    None
}

public sealed record StoryScorm12ScoExportPlan(
    string SourceDirectory,
    string CourseIdentifier,
    string CourseTitle,
    string LaunchHref,
    StoryScorm12PackageFile SourceLaunchFile,
    string RuntimeScriptPath,
    long RuntimeScriptSize,
    string RuntimeScriptSha256,
    string BootstrapScriptPath,
    string FinishControlId,
    string FinishControlLabel,
    string StatusRegionId,
    StoryScorm12CompletionPolicy CompletionPolicy,
    StoryScorm12ScorePolicy ScorePolicy,
    StoryScorm12ResumePolicy ResumePolicy,
    bool InitializeOnDomReady,
    bool FinishIncompleteSessionOnPageHide,
    string TargetScormType,
    StoryScorm12RuntimeBoundary PlannedRuntime,
    IReadOnlyList<StoryScorm12PackageFile> SourceFiles);

public static partial class StoryScorm12Packaging
{
    private sealed record ScoExportPlanAttestation(
        StoryScorm12PackagePlan StaticPlan,
        StoryScorm12RuntimeScript RuntimeScript,
        StoryHtmlExportVerification Verification);

    private static readonly ConditionalWeakTable<StoryScorm12ScoExportPlan, ScoExportPlanAttestation> ScoExportPlans = new();

    /// <summary>
    /// Creates a detached, fixed-policy transformation plan only. It writes no
    /// file and does not change the attested static package's asset identity.
    /// </summary>
    public static StoryScorm12ScoExportPlan CreateScoExportPlan(
        StoryScorm12PackagePlan staticPlan,
        StoryScorm12RuntimeScript runtimeScript)
    {
        ArgumentNullException.ThrowIfNull(staticPlan);
        ArgumentNullException.ThrowIfNull(runtimeScript);
        if (!PackagePlans.TryGetValue(staticPlan, out var packageAttestation)
            || !IsAttestedRuntimeScript(runtimeScript))
            throw new InvalidOperationException("Create a current static package plan and use the embedded runtime script.");
        var current = StoryHtmlExportVerifier.Verify(staticPlan.SourceDirectory);
        if (!EqualVerification(current, packageAttestation.Verification)
            || staticPlan.SourceDirectory != current.Directory
            || staticPlan.LaunchHref != "index.html"
            || staticPlan.ScormType != "asset"
            || staticPlan.Runtime is not { HasLmsApiAdapter: false, ReportsCompletion: false, ReportsScore: false, PersistsResumeState: false }
            || !staticPlan.Files.SequenceEqual(current.Files.Select(file =>
                new StoryScorm12PackageFile(file.RelativePath, file.Size, file.Sha256))))
            throw new InvalidOperationException("The static package plan or verified folder changed before SCO export planning.");
        var launch = staticPlan.Files.SingleOrDefault(file => file.RelativePath == staticPlan.LaunchHref)
            ?? throw new InvalidDataException("The static package plan has no unique launch document.");
        const string runtimePath = "storycanvas-scorm12-runtime.js";
        const string bootstrapPath = "storycanvas-scorm12-course.js";
        var reserved = new[] { runtimePath, bootstrapPath };
        if (staticPlan.Files.Count > 4096
            || staticPlan.Files.Any(file => reserved.Contains(file.RelativePath, StringComparer.OrdinalIgnoreCase)))
            throw new InvalidDataException("The verified static output collides with a reserved runtime path or exceeds the SCO source limit.");

        var plan = new StoryScorm12ScoExportPlan(
            staticPlan.SourceDirectory,
            staticPlan.CourseIdentifier,
            staticPlan.CourseTitle,
            staticPlan.LaunchHref,
            launch,
            runtimePath,
            runtimeScript.Utf8Size,
            runtimeScript.Sha256,
            bootstrapPath,
            "storycanvas-finish-course",
            "Finish course",
            "storycanvas-lms-status",
            StoryScorm12CompletionPolicy.ExplicitFinishControl,
            StoryScorm12ScorePolicy.None,
            StoryScorm12ResumePolicy.None,
            true,
            true,
            "sco",
            new StoryScorm12RuntimeBoundary(true, true, false, false),
            staticPlan.Files.ToList().AsReadOnly());
        ScoExportPlans.Add(plan, new ScoExportPlanAttestation(staticPlan, runtimeScript, current));
        return plan;
    }

    internal static bool TryGetScoExportPlanAttestation(
        StoryScorm12ScoExportPlan plan,
        out StoryScorm12PackagePlan? staticPlan,
        out StoryScorm12RuntimeScript? runtimeScript,
        out StoryHtmlExportVerification? verification)
    {
        if (ScoExportPlans.TryGetValue(plan, out var attestation))
        {
            staticPlan = attestation.StaticPlan;
            runtimeScript = attestation.RuntimeScript;
            verification = attestation.Verification;
            return true;
        }
        staticPlan = null;
        runtimeScript = null;
        verification = null;
        return false;
    }
}
