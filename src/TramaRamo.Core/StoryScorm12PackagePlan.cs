using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml;

namespace TramaRamo.Core;

public sealed record StoryScorm12PackageFile(string RelativePath, long Size, string Sha256);
public sealed record StoryScorm12RuntimeBoundary(
    bool HasLmsApiAdapter,
    bool ReportsCompletion,
    bool ReportsScore,
    bool PersistsResumeState);

public sealed record StoryScorm12PackagePlan(
    string SourceDirectory,
    string SourceTitle,
    string CourseIdentifier,
    string CourseTitle,
    string ManifestIdentifier,
    string OrganizationIdentifier,
    string ItemIdentifier,
    string ResourceIdentifier,
    string LaunchHref,
    string Schema,
    string SchemaVersion,
    string ResourceType,
    string ScormType,
    StoryScorm12RuntimeBoundary Runtime,
    IReadOnlyList<StoryScorm12PackageFile> Files);

public static partial class StoryScorm12Packaging
{
    private sealed record PackagePlanAttestation(StoryHtmlExportVerification Verification);
    private static readonly ConditionalWeakTable<StoryScorm12PackagePlan, PackagePlanAttestation> PackagePlans = new();
    private static readonly Regex CourseIdentifierPattern = new("\\A[A-Za-z_][A-Za-z0-9._-]{0,127}\\z", RegexOptions.CultureInvariant);

    /// <summary>
    /// Creates detached SCORM 1.2 package metadata over a currently verified
    /// local static export. It does not write a manifest, ZIP or LMS runtime.
    /// </summary>
    public static StoryScorm12PackagePlan CreatePlan(string sourceDirectory, string courseIdentifier, string courseTitle)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(courseIdentifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(courseTitle);
        if (!CourseIdentifierPattern.IsMatch(courseIdentifier))
            throw new ArgumentException("Use 1 to 128 ASCII letters, digits, periods, underscores or hyphens, beginning with a letter or underscore.", nameof(courseIdentifier));
        if (courseTitle.Length > 255 || courseTitle != courseTitle.Trim())
            throw new ArgumentException("The course title must contain 1 to 255 characters without leading or trailing whitespace.", nameof(courseTitle));
        XmlConvert.VerifyXmlChars(courseTitle);

        var verified = StoryHtmlExportVerifier.Verify(sourceDirectory);
        if (verified.Files.Count is < 4 or > 4100 || verified.Files.All(file => file.RelativePath != "index.html"))
            throw new InvalidDataException("The verified static export has no closed launch resource.");
        var files = verified.Files.OrderBy(file => file.RelativePath, StringComparer.Ordinal)
            .Select(file => new StoryScorm12PackageFile(file.RelativePath, file.Size, file.Sha256)).ToList().AsReadOnly();
        if (files.GroupBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase).Any(group => group.Count() != 1)
            || files.Any(file => !IsSafePackagePath(file.RelativePath)))
            throw new InvalidDataException("The verified static export contains an unsafe or case-colliding package path.");

        var plan = new StoryScorm12PackagePlan(
            verified.Directory,
            verified.Title,
            courseIdentifier,
            courseTitle,
            "MANIFEST-" + courseIdentifier,
            "ORG-" + courseIdentifier,
            "ITEM-" + courseIdentifier,
            "RESOURCE-" + courseIdentifier,
            "index.html",
            "ADL SCORM",
            "1.2",
            "webcontent",
            "asset",
            new StoryScorm12RuntimeBoundary(false, false, false, false),
            files);
        PackagePlans.Add(plan, new PackagePlanAttestation(verified));
        return plan;
    }

    private static bool IsSafePackagePath(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 128 || value.StartsWith('/') || value.Contains('\\')
            || value.Contains(':') || value.Any(character => char.IsControl(character))) return false;
        var segments = value.Split('/');
        return segments.All(segment => segment.Length > 0 && segment is not "." and not "..");
    }
}
