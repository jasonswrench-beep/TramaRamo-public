using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace TramaRamo.Core;

public sealed record StoryInstallerFileComponent(
    string ComponentId,
    Guid ComponentGuid,
    string RelativePath,
    long Size,
    string Sha256,
    bool IsApplicationEntryPoint);

public sealed record StoryInstallerComponentPlan(
    string ProductName,
    string ProductVersion,
    Guid UpgradeCode,
    Guid ProductCode,
    Guid PackageCode,
    StoryInstallerScope Scope,
    string InstallRootToken,
    string InstallDirectory,
    string PayloadInventorySha256,
    string EntryPoint,
    string EntryPointComponentId,
    bool CreateStartMenuShortcut,
    bool CreateDesktopShortcut,
    bool RegisterStoryFileAssociation,
    bool PreserveUserDataOnUninstall,
    IReadOnlyList<StoryInstallerFileComponent> Components);

public static partial class StoryStandaloneRelease
{
    private sealed record InstallerComponentAttestation(
        StoryStandaloneReleaseInventory Inventory,
        Guid ProductCode,
        Guid PackageCode);

    private static readonly ConditionalWeakTable<StoryInstallerComponentPlan, InstallerComponentAttestation> InstallerComponentPlans = new();

    /// <summary>
    /// Produces a pure one-file-per-component MSI identity plan. It creates no
    /// MSI database and performs no installation or registration.
    /// </summary>
    public static StoryInstallerComponentPlan CreateInstallerComponentPlan(
        StoryStandaloneReleaseInventory inventory,
        Guid productCode,
        Guid packageCode)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        VerifyCurrentInventory(inventory);
        if (productCode == Guid.Empty || packageCode == Guid.Empty || productCode == packageCode
            || productCode == InstallerUpgradeCode || packageCode == InstallerUpgradeCode)
            throw new ArgumentException("ProductCode and PackageCode must be explicit, nonempty, distinct and separate from the permanent UpgradeCode.");
        var security = ReviewFrameworkDependentPayload(inventory);
        if (!security.Passed) throw new InvalidDataException("The exact payload must pass the closed security review before installer component planning.");
        _ = InspectFrameworkDependentDependencies(inventory);
        var policy = CreateInstallerPolicyPlan(inventory);

        var components = new List<StoryInstallerFileComponent>(inventory.FileCount);
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var guids = new HashSet<Guid>();
        foreach (var file in inventory.Files)
        {
            var digest = SHA256.HashData(Encoding.UTF8.GetBytes("StoryCanvas MSI file component v1\n" + file.RelativePath));
            var id = "cmp_" + Convert.ToHexString(digest.AsSpan(0, 16)).ToLowerInvariant();
            var guid = new Guid(digest.AsSpan(16, 16));
            if (guid == Guid.Empty || !ids.Add(id) || !guids.Add(guid))
                throw new InvalidDataException("The installer component identity derivation collided.");
            components.Add(new StoryInstallerFileComponent(id, guid, file.RelativePath, file.Size, file.Sha256,
                file.RelativePath == inventory.EntryPoint));
        }
        if (components.Count != inventory.FileCount || components.Count(item => item.IsApplicationEntryPoint) != 1)
            throw new InvalidDataException("The installer plan does not close every exact payload file and one entry point.");
        var entry = components.Single(item => item.IsApplicationEntryPoint);
        VerifyCurrentInventory(inventory);
        var plan = new StoryInstallerComponentPlan(policy.ProductName, policy.ProductVersion, policy.UpgradeCode,
            productCode, packageCode, policy.Scope, policy.InstallRootToken, policy.InstallDirectory,
            inventory.InventorySha256, inventory.EntryPoint, entry.ComponentId, policy.CreateStartMenuShortcut,
            policy.CreateDesktopShortcut, policy.RegisterStoryFileAssociation, policy.PreserveUserDataOnUninstall,
            components.AsReadOnly());
        InstallerComponentPlans.Add(plan, new InstallerComponentAttestation(inventory, productCode, packageCode));
        return plan;
    }

    public static StoryInstallerComponentPlan VerifyCurrentInstallerComponentPlan(StoryInstallerComponentPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!InstallerComponentPlans.TryGetValue(plan, out var attestation))
            throw new InvalidOperationException("The installer component plan was not created by this process.");
        var current = CreateInstallerComponentPlan(attestation.Inventory, attestation.ProductCode, attestation.PackageCode);
        if (current.ProductName != plan.ProductName || current.ProductVersion != plan.ProductVersion
            || current.UpgradeCode != plan.UpgradeCode || current.ProductCode != plan.ProductCode || current.PackageCode != plan.PackageCode
            || current.Scope != plan.Scope || current.InstallRootToken != plan.InstallRootToken || current.InstallDirectory != plan.InstallDirectory
            || current.PayloadInventorySha256 != plan.PayloadInventorySha256 || current.EntryPoint != plan.EntryPoint
            || current.EntryPointComponentId != plan.EntryPointComponentId || current.CreateStartMenuShortcut != plan.CreateStartMenuShortcut
            || current.CreateDesktopShortcut != plan.CreateDesktopShortcut || current.RegisterStoryFileAssociation != plan.RegisterStoryFileAssociation
            || current.PreserveUserDataOnUninstall != plan.PreserveUserDataOnUninstall || !current.Components.SequenceEqual(plan.Components))
            throw new IOException("The installer component plan or exact payload changed after planning.");
        return current;
    }
}
