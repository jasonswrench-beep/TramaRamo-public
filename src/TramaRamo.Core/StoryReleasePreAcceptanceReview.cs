using System.Runtime.CompilerServices;

namespace TramaRamo.Core;

public sealed record StoryReleasePreAcceptanceReview(
    string ProductVersion,
    string PayloadInventorySha256,
    string SbomSha256,
    string VulnerabilityReportSha256,
    string MalwareReportSha256,
    string SmartScreenReportSha256,
    string InstallerSha256,
    Guid InstallerUpgradeCode,
    bool ImportedSecurityEvidencePassed,
    bool ReleaseAllowed,
    IReadOnlyList<string> BlockingGates);

public static partial class StoryStandaloneRelease
{
    private sealed record PreAcceptanceAttestation(
        StoryStandaloneReleaseInventory Inventory,
        StoryReleaseSbomEvidence Sbom,
        StoryOfflineVulnerabilityEvidence Vulnerability,
        StoryOfflineMalwareEvidence Malware,
        StoryManualSmartScreenEvidence SmartScreen);

    private static readonly ConditionalWeakTable<StoryReleasePreAcceptanceReview, PreAcceptanceAttestation> PreAcceptanceReviews = new();

    /// <summary>
    /// Aggregates only current process-attested release-security evidence. It
    /// deliberately cannot grant release acceptance while Windows gates remain.
    /// </summary>
    public static StoryReleasePreAcceptanceReview CreatePreAcceptanceReview(
        StoryStandaloneReleaseInventory inventory,
        StoryReleaseSbomEvidence sbom,
        StoryOfflineVulnerabilityEvidence vulnerability,
        StoryOfflineMalwareEvidence malware,
        StoryManualSmartScreenEvidence smartScreen)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(sbom);
        ArgumentNullException.ThrowIfNull(vulnerability);
        ArgumentNullException.ThrowIfNull(malware);
        ArgumentNullException.ThrowIfNull(smartScreen);
        VerifyCurrentInventory(inventory);
        var currentSbom = VerifyCurrentClosedSbomEvidence(sbom);
        var currentVulnerability = VerifyCurrentOfflineVulnerabilityEvidence(vulnerability);
        var currentMalware = VerifyCurrentOfflineMalwareEvidence(malware);
        var currentSmartScreen = VerifyCurrentManualSmartScreenEvidence(smartScreen);
        var security = ReviewFrameworkDependentPayload(inventory);
        var dependencies = InspectFrameworkDependentDependencies(inventory);
        var installerPolicy = CreateInstallerPolicyPlan(inventory);

        if (currentSbom.PayloadInventorySha256 != inventory.InventorySha256
            || currentVulnerability.PayloadInventorySha256 != inventory.InventorySha256
            || currentMalware.PayloadInventorySha256 != inventory.InventorySha256)
            throw new InvalidDataException("Imported release evidence does not share the exact current payload inventory.");
        if (currentVulnerability.SbomSha256 != currentSbom.Utf8JsonSha256)
            throw new InvalidDataException("Imported vulnerability evidence does not share the exact current SBOM.");
        var installerHash = currentSmartScreen.InstallerSha256;

        var blockers = new List<string>();
        if (!security.Passed) blockers.Add("framework-dependent payload security review");
        if (dependencies.RuntimeAssets.Count < 2) blockers.Add("managed dependency closure");
        if (!currentSbom.DistributedThirdPartyLicenseReviewComplete) blockers.Add("distributed third-party license review");
        if (!currentVulnerability.Passed) blockers.Add("unresolved vulnerability findings");
        if (!currentMalware.Passed) blockers.Add("malware scan findings or incomplete coverage");
        if (!currentSmartScreen.Passed) blockers.Add("SmartScreen warning, block, unavailable policy or observation");

        var importedPassed = blockers.Count == 0;
        blockers.AddRange(new[]
        {
            "full serial Windows continuation compile and regression",
            "actual editor, keyboard, zoom, high-contrast and assistive-technology review",
            "disposable native Storyline open, separate Save As, close/reopen and inventory",
            "real browser, SCORM schema/PIF and LMS validation",
            "installer install, repair, update, rollback and uninstall validation",
            "Authenticode, timestamp and signtool verification on final signed bytes",
            "final report index whose app, Core and installer hashes match delivered bytes"
        });
        var ordered = blockers.Distinct(StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal).ToList().AsReadOnly();
        VerifyCurrentInventory(inventory);
        var review = new StoryReleasePreAcceptanceReview(inventory.ProductVersion, inventory.InventorySha256,
            currentSbom.Utf8JsonSha256, currentVulnerability.ReportSha256, currentMalware.ReportSha256,
            currentSmartScreen.ReportSha256, installerHash, installerPolicy.UpgradeCode, importedPassed, false, ordered);
        PreAcceptanceReviews.Add(review, new PreAcceptanceAttestation(inventory, sbom, vulnerability, malware, smartScreen));
        return review;
    }

    public static StoryReleasePreAcceptanceReview VerifyCurrentPreAcceptanceReview(StoryReleasePreAcceptanceReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        if (!PreAcceptanceReviews.TryGetValue(review, out var attestation))
            throw new InvalidOperationException("The pre-acceptance review was not created by this process.");
        var current = CreatePreAcceptanceReview(attestation.Inventory, attestation.Sbom, attestation.Vulnerability,
            attestation.Malware, attestation.SmartScreen);
        if (current.ProductVersion != review.ProductVersion || current.PayloadInventorySha256 != review.PayloadInventorySha256
            || current.SbomSha256 != review.SbomSha256 || current.VulnerabilityReportSha256 != review.VulnerabilityReportSha256
            || current.MalwareReportSha256 != review.MalwareReportSha256 || current.SmartScreenReportSha256 != review.SmartScreenReportSha256
            || current.InstallerSha256 != review.InstallerSha256 || current.InstallerUpgradeCode != review.InstallerUpgradeCode
            || current.ImportedSecurityEvidencePassed != review.ImportedSecurityEvidencePassed || current.ReleaseAllowed != review.ReleaseAllowed
            || !current.BlockingGates.SequenceEqual(review.BlockingGates, StringComparer.Ordinal))
            throw new IOException("The pre-acceptance review or its exact evidence changed after aggregation.");
        return current;
    }
}
