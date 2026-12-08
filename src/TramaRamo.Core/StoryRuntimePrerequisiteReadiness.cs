using System.Runtime.CompilerServices;

namespace TramaRamo.Core;

public sealed record StoryRuntimePrerequisiteReadiness(
    string ProductVersion,
    string PayloadInventorySha256,
    StoryWindowsArchitecture Architecture,
    string RequiredWindowsDesktopVersion,
    bool CurrentMachineExactRuntimeSatisfied,
    bool RuntimeInstallRequired,
    bool OfflinePackageEvidencePassed,
    string OfflinePackageSha256,
    bool BootstrapperAuthoringAllowed,
    IReadOnlyList<string> BlockingGates);

public static partial class StoryStandaloneRelease
{
    private sealed record RuntimeReadinessAttestation(
        StoryRuntimePrerequisitePlan Plan,
        StoryInstalledRuntimeEvidence Installed,
        StoryOfflineRuntimePackageEvidence Package);

    private static readonly ConditionalWeakTable<StoryRuntimePrerequisiteReadiness, RuntimeReadinessAttestation> RuntimeReadinessReviews = new();

    /// <summary>
    /// Aggregates exact installed-runtime and offline-package evidence while
    /// retaining bootstrapper authoring blocked pending real Windows UX/tests.
    /// </summary>
    public static StoryRuntimePrerequisiteReadiness CreateRuntimePrerequisiteReadiness(
        StoryRuntimePrerequisitePlan plan,
        StoryInstalledRuntimeEvidence installed,
        StoryOfflineRuntimePackageEvidence package)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(installed);
        ArgumentNullException.ThrowIfNull(package);
        var currentPlan = VerifyCurrentRuntimePrerequisitePlan(plan);
        var currentInstalled = VerifyCurrentInstalledRuntimeEvidence(installed);
        var currentPackage = VerifyCurrentOfflineRuntimePackageEvidence(package);
        if (currentInstalled.Architecture != currentPlan.Architecture
            || currentPackage.Architecture != currentPlan.Architecture
            || currentPackage.FrameworkName != "Microsoft.WindowsDesktop.App"
            || currentPackage.Version != currentPlan.RequiredWindowsDesktopVersion)
            throw new InvalidDataException("Runtime readiness evidence does not share the exact prerequisite architecture/version.");
        var blockers = new[]
        {
            "author and compile the prerequisite bootstrapper",
            "validate installed-runtime detection on supported Windows systems",
            "validate explicit consent, offline fallback, cancellation, failure and reboot UX",
            "validate prerequisite signature trust and install/repair/uninstall behavior on final bytes"
        };
        var review = new StoryRuntimePrerequisiteReadiness(currentPlan.ProductVersion,
            currentPlan.PayloadInventorySha256, currentPlan.Architecture, currentPlan.RequiredWindowsDesktopVersion,
            currentInstalled.ExactRequirementsSatisfied, !currentInstalled.ExactRequirementsSatisfied,
            currentPackage.AuthenticodeValid && currentPackage.TimestampPresent && currentPackage.SigntoolPolicyAllPassed,
            currentPackage.PackageSha256, false, Array.AsReadOnly(blockers));
        RuntimeReadinessReviews.Add(review, new RuntimeReadinessAttestation(plan, installed, package));
        return review;
    }

    public static StoryRuntimePrerequisiteReadiness VerifyCurrentRuntimePrerequisiteReadiness(
        StoryRuntimePrerequisiteReadiness readiness)
    {
        ArgumentNullException.ThrowIfNull(readiness);
        if (!RuntimeReadinessReviews.TryGetValue(readiness, out var attestation))
            throw new InvalidOperationException("The runtime readiness review was not created by this process.");
        var current = CreateRuntimePrerequisiteReadiness(attestation.Plan, attestation.Installed, attestation.Package);
        if (current.ProductVersion != readiness.ProductVersion || current.PayloadInventorySha256 != readiness.PayloadInventorySha256
            || current.Architecture != readiness.Architecture || current.RequiredWindowsDesktopVersion != readiness.RequiredWindowsDesktopVersion
            || current.CurrentMachineExactRuntimeSatisfied != readiness.CurrentMachineExactRuntimeSatisfied
            || current.RuntimeInstallRequired != readiness.RuntimeInstallRequired
            || current.OfflinePackageEvidencePassed != readiness.OfflinePackageEvidencePassed
            || current.OfflinePackageSha256 != readiness.OfflinePackageSha256
            || current.BootstrapperAuthoringAllowed != readiness.BootstrapperAuthoringAllowed
            || !current.BlockingGates.SequenceEqual(readiness.BlockingGates, StringComparer.Ordinal))
            throw new IOException("The runtime readiness review or its exact evidence changed after aggregation.");
        return current;
    }
}
