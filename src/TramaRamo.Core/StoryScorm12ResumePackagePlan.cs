using System.Runtime.CompilerServices;

namespace TramaRamo.Core;

public static partial class StoryScorm12Packaging
{
    private sealed record ResumePackagePlanAttestation(StoryScorm12ResumeOutputVerification Verification);
    private static readonly ConditionalWeakTable<StoryScorm12PackagePlan, ResumePackagePlanAttestation> ResumePackagePlans = new();

    /// <summary>
    /// Creates detached SCORM 1.2 SCO package metadata only from one freshly
    /// and independently verified resume-enabled runtime folder. It writes and
    /// executes nothing and does not alter either no-resume package path.
    /// </summary>
    public static StoryScorm12PackagePlan CreateResumePackagePlan(string runtimeDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runtimeDirectory);
        var verified = VerifyResumeOutput(runtimeDirectory);
        if (verified.LaunchHref != "index.html"
            || verified.CompletionPolicy != "explicit-finish-control"
            || verified.ResumePolicy != "static-slide-location-v1"
            || verified.Runtime is not { HasLmsApiAdapter: true, ReportsCompletion: true, ReportsScore: false, PersistsResumeState: true }
            || !CourseIdentifierPattern.IsMatch(verified.CourseIdentifier)
            || verified.Files.Count is < 8 or > 4104)
            throw new InvalidDataException("The verified resume output is outside the closed resume SCO package boundary.");
        var files = verified.Files.Select(file =>
                new StoryScorm12PackageFile(file.RelativePath, file.Size, file.Sha256))
            .OrderBy(file => file.RelativePath, StringComparer.Ordinal).ToList().AsReadOnly();
        if (files.All(file => file.RelativePath != verified.LaunchHref)
            || files.Any(file => !IsSafePackagePath(file.RelativePath))
            || files.GroupBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase).Any(group => group.Count() != 1))
            throw new InvalidDataException("The verified resume output contains an unsafe, missing or case-colliding package path.");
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
        ResumePackagePlans.Add(plan, new ResumePackagePlanAttestation(verified));
        return plan;
    }

    internal static bool TryGetResumePackagePlanVerification(
        StoryScorm12PackagePlan plan,
        out StoryScorm12ResumeOutputVerification? verification)
    {
        if (ResumePackagePlans.TryGetValue(plan, out var attestation))
        {
            verification = attestation.Verification;
            return true;
        }
        verification = null;
        return false;
    }
}
