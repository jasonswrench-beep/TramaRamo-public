using System.Runtime.CompilerServices;

namespace TramaRamo.Core;

public sealed record StoryReleaseSecurityFinding(string Code, string RelativePath, string Message);

public sealed record StoryReleaseSecurityReview(
    string ProductVersion,
    string PayloadInventorySha256,
    StoryWindowsDeploymentKind DeploymentKind,
    bool Passed,
    int FileCount,
    long TotalBytes,
    IReadOnlyList<StoryReleaseSecurityFinding> Findings);

public static partial class StoryStandaloneRelease
{
    private sealed record SecurityReviewAttestation(StoryStandaloneReleaseInventory Inventory);
    private static readonly ConditionalWeakTable<StoryReleaseSecurityReview, SecurityReviewAttestation> SecurityReviews = new();
    private static readonly HashSet<string> ProhibitedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdb", ".cs", ".csproj", ".sln", ".xaml", ".ps1", ".bat", ".cmd", ".sh",
        ".story", ".storytemplate", ".zip", ".7z", ".rar", ".msi", ".msix", ".appx",
        ".pfx", ".p12", ".pem", ".key", ".snk", ".cer", ".crt", ".log", ".tmp", ".bak"
    };

    /// <summary>
    /// Performs a deterministic read-only leakage and package-limit review of
    /// the current framework-dependent release payload.
    /// </summary>
    public static StoryReleaseSecurityReview ReviewFrameworkDependentPayload(StoryStandaloneReleaseInventory inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        VerifyCurrentInventory(inventory);
        var deployment = InspectWindowsDeployment(inventory);
        if (deployment.Kind != StoryWindowsDeploymentKind.FrameworkDependent)
            throw new NotSupportedException("The current security review is closed to framework-dependent payloads.");

        var findings = new List<StoryReleaseSecurityFinding>();
        void Add(string code, string path, string message) => findings.Add(new StoryReleaseSecurityFinding(code, path, message));
        if (inventory.FileCount > 512) Add("release.file-count", "", "The install payload exceeds the 512-file release-review limit.");
        if (inventory.TotalBytes > 512L * 1024 * 1024) Add("release.total-bytes", "", "The install payload exceeds the 512 MiB release-review limit.");

        var paths = inventory.Files.Select(file => file.RelativePath).ToHashSet(StringComparer.Ordinal);
        foreach (var required in new[] { StoryProductNames.Executable, StoryProductNames.AppLibrary, StoryProductNames.CoreLibrary, StoryProductNames.DependencyFile, StoryProductNames.RuntimeConfigFile })
            if (!paths.Contains(required)) Add("release.required-missing", required, "A required root release file is missing.");

        foreach (var file in inventory.Files)
        {
            var segments = file.RelativePath.Split('/');
            var extension = Path.GetExtension(file.RelativePath);
            if (file.Size == 0) Add("release.empty-file", file.RelativePath, "Install payload files must not be empty.");
            if (segments.Any(segment => segment.StartsWith('.')))
                Add("release.hidden-path", file.RelativePath, "Hidden path segments are not admitted to the install payload.");
            if (ProhibitedExtensions.Contains(extension))
                Add("release.prohibited-extension", file.RelativePath, "Source, debug, course, script, archive, certificate or temporary files are not admitted.");
            if (extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) && file.RelativePath != StoryProductNames.Executable)
                Add("release.unexpected-executable", file.RelativePath, $"Only the exact {StoryProductNames.Executable} entry point is admitted.");
            if (extension.Equals(".json", StringComparison.OrdinalIgnoreCase)
                && file.RelativePath is not (StoryProductNames.DependencyFile or StoryProductNames.RuntimeConfigFile))
                Add("release.unexpected-json", file.RelativePath, "Only the exact .NET dependency and runtime configuration JSON files are admitted.");
            if (!extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)
                && !extension.Equals(".dll", StringComparison.OrdinalIgnoreCase)
                && !extension.Equals(".json", StringComparison.OrdinalIgnoreCase))
                Add("release.unapproved-type", file.RelativePath, "The framework-dependent payload contains an unapproved file type.");
        }

        var ordered = findings.OrderBy(item => item.RelativePath, StringComparer.Ordinal).ThenBy(item => item.Code, StringComparer.Ordinal).ToList().AsReadOnly();
        VerifyCurrentInventory(inventory);
        var review = new StoryReleaseSecurityReview(inventory.ProductVersion, inventory.InventorySha256, deployment.Kind,
            ordered.Count == 0, inventory.FileCount, inventory.TotalBytes, ordered);
        SecurityReviews.Add(review, new SecurityReviewAttestation(inventory));
        return review;
    }

    public static StoryReleaseSecurityReview VerifyCurrentSecurityReview(StoryReleaseSecurityReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        if (!SecurityReviews.TryGetValue(review, out var attestation))
            throw new InvalidOperationException("The security review was not created by this process.");
        var current = ReviewFrameworkDependentPayload(attestation.Inventory);
        if (current.ProductVersion != review.ProductVersion || current.PayloadInventorySha256 != review.PayloadInventorySha256
            || current.DeploymentKind != review.DeploymentKind || current.Passed != review.Passed
            || current.FileCount != review.FileCount || current.TotalBytes != review.TotalBytes
            || !current.Findings.SequenceEqual(review.Findings))
            throw new IOException("The security review or payload changed after review.");
        return current;
    }
}
