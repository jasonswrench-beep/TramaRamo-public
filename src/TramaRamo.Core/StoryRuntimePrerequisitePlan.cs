using System.Runtime.CompilerServices;

namespace TramaRamo.Core;

public sealed record StoryRuntimePrerequisitePlan(
    string ProductVersion,
    string PayloadInventorySha256,
    StoryWindowsArchitecture Architecture,
    StoryWindowsDeploymentKind DeploymentKind,
    IReadOnlyList<StoryWindowsRuntimeFramework> RequiredFrameworks,
    string RequiredWindowsDesktopVersion,
    bool RequiresExternalWindowsDesktopRuntime,
    bool AllowUnattendedNetworkAcquisition,
    bool RequireExplicitUserConsentBeforeOfficialDownload,
    bool RequireOfflinePackageHashAndSignatureEvidence,
    bool BundleAuthoringAllowed,
    string BlockingReason);

public static partial class StoryStandaloneRelease
{
    private sealed record RuntimePrerequisiteAttestation(StoryStandaloneReleaseInventory Inventory);
    private static readonly ConditionalWeakTable<StoryRuntimePrerequisitePlan, RuntimePrerequisiteAttestation> RuntimePrerequisitePlans = new();

    /// <summary>
    /// Produces a closed prerequisite-input plan from exact runtimeconfig and
    /// PE architecture evidence. It downloads, detects and bundles nothing.
    /// </summary>
    public static StoryRuntimePrerequisitePlan CreateRuntimePrerequisitePlan(StoryStandaloneReleaseInventory inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        VerifyCurrentInventory(inventory);
        var security = ReviewFrameworkDependentPayload(inventory);
        if (!security.Passed) throw new InvalidDataException("The payload must pass the closed security review before prerequisite planning.");
        _ = InspectFrameworkDependentDependencies(inventory);
        var deployment = InspectWindowsDeployment(inventory);
        if (deployment.Kind != StoryWindowsDeploymentKind.FrameworkDependent || !deployment.RequiresWindowsDesktopRuntime)
            throw new NotSupportedException("The current prerequisite plan is closed to an external framework-dependent Windows Desktop runtime.");
        var architecture = InspectWindowsEntrypointArchitecture(inventory);
        var desktop = deployment.Frameworks.Single(item => item.Name == "Microsoft.WindowsDesktop.App");
        var frameworks = deployment.Frameworks
            .OrderBy(item => item.Name, StringComparer.Ordinal)
            .Select(item => new StoryWindowsRuntimeFramework(item.Name, item.Version))
            .ToList().AsReadOnly();
        VerifyCurrentInventory(inventory);
        var plan = new StoryRuntimePrerequisitePlan(inventory.ProductVersion, inventory.InventorySha256,
            architecture.Architecture, deployment.Kind, frameworks, desktop.Version, true,
            false, true, true, false,
            "Official architecture-specific runtime package identity, source, SHA-256, Authenticode trust, installed-runtime detection and consent/offline UX are not yet supplied.");
        RuntimePrerequisitePlans.Add(plan, new RuntimePrerequisiteAttestation(inventory));
        return plan;
    }

    public static StoryRuntimePrerequisitePlan VerifyCurrentRuntimePrerequisitePlan(StoryRuntimePrerequisitePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!RuntimePrerequisitePlans.TryGetValue(plan, out var attestation))
            throw new InvalidOperationException("The runtime prerequisite plan was not created by this process.");
        var current = CreateRuntimePrerequisitePlan(attestation.Inventory);
        if (current.ProductVersion != plan.ProductVersion || current.PayloadInventorySha256 != plan.PayloadInventorySha256
            || current.Architecture != plan.Architecture || current.DeploymentKind != plan.DeploymentKind
            || !current.RequiredFrameworks.SequenceEqual(plan.RequiredFrameworks)
            || current.RequiredWindowsDesktopVersion != plan.RequiredWindowsDesktopVersion
            || current.RequiresExternalWindowsDesktopRuntime != plan.RequiresExternalWindowsDesktopRuntime
            || current.AllowUnattendedNetworkAcquisition != plan.AllowUnattendedNetworkAcquisition
            || current.RequireExplicitUserConsentBeforeOfficialDownload != plan.RequireExplicitUserConsentBeforeOfficialDownload
            || current.RequireOfflinePackageHashAndSignatureEvidence != plan.RequireOfflinePackageHashAndSignatureEvidence
            || current.BundleAuthoringAllowed != plan.BundleAuthoringAllowed || current.BlockingReason != plan.BlockingReason)
            throw new IOException("The runtime prerequisite plan or exact payload changed after planning.");
        return current;
    }
}
