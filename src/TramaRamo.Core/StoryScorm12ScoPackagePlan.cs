using System.Runtime.CompilerServices;

namespace TramaRamo.Core;

public static partial class StoryScorm12Packaging
{
    private sealed record ScoPackagePlanAttestation(StoryScorm12ScoExportVerification Verification);
    private static readonly ConditionalWeakTable<StoryScorm12PackagePlan, ScoPackagePlanAttestation> ScoPackagePlans = new();

    /// <summary>
    /// Creates detached SCORM 1.2 SCO package metadata only from one freshly
    /// verified StoryCanvas runtime-output folder. It writes and executes
    /// nothing and does not alter the separate static asset plan.
    /// </summary>
    public static StoryScorm12PackagePlan CreateScoPackagePlan(string runtimeDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runtimeDirectory);
        var verified = VerifyScoExport(runtimeDirectory);
        if (verified.LaunchHref != "index.html" || verified.CompletionPolicy != "explicit-finish-control"
            || verified.Runtime is not { HasLmsApiAdapter: true, ReportsCompletion: true, ReportsScore: false, PersistsResumeState: false }
            || !CourseIdentifierPattern.IsMatch(verified.CourseIdentifier)
            || verified.Files.Count is < 7 or > 4103)
            throw new InvalidDataException("The verified runtime output is outside the first closed SCO package boundary.");
        var files = verified.Files.Select(file =>
                new StoryScorm12PackageFile(file.RelativePath, file.Size, file.Sha256))
            .OrderBy(file => file.RelativePath, StringComparer.Ordinal).ToList().AsReadOnly();
        if (files.All(file => file.RelativePath != verified.LaunchHref)
            || files.Any(file => !IsSafePackagePath(file.RelativePath))
            || files.GroupBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase).Any(group => group.Count() != 1))
            throw new InvalidDataException("The verified runtime output contains an unsafe, missing or case-colliding package path.");
        var identifier = verified.CourseIdentifier;
        var plan = new StoryScorm12PackagePlan(
            verified.Directory,
            verified.Title,
            identifier,
            verified.Title,
            "MANIFEST-" + identifier,
            "ORG-" + identifier,
            "ITEM-" + identifier,
            "RESOURCE-" + identifier,
            verified.LaunchHref,
            "ADL SCORM",
            "1.2",
            "webcontent",
            "sco",
            verified.Runtime,
            files);
        ScoPackagePlans.Add(plan, new ScoPackagePlanAttestation(verified));
        return plan;
    }

    internal static bool TryGetScoPackagePlanVerification(
        StoryScorm12PackagePlan plan,
        out StoryScorm12ScoExportVerification? verification)
    {
        if (ScoPackagePlans.TryGetValue(plan, out var attestation))
        {
            verification = attestation.Verification;
            return true;
        }
        verification = null;
        return false;
    }
}
