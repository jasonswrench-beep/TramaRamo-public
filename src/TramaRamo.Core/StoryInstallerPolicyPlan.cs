using System.Runtime.CompilerServices;

namespace TramaRamo.Core;

public enum StoryInstallerScope
{
    PerUser
}

public sealed record StoryInstallerPolicyPlan(
    string ProductName,
    string ProductVersion,
    Guid UpgradeCode,
    StoryInstallerScope Scope,
    string InstallRootToken,
    string InstallDirectory,
    string EntryPoint,
    string PayloadInventorySha256,
    StoryWindowsDeploymentKind DeploymentKind,
    string WindowsDesktopRuntimeVersion,
    bool RequiresPrerequisiteBootstrapper,
    bool CreateStartMenuShortcut,
    bool CreateDesktopShortcut,
    bool RegisterStoryFileAssociation,
    bool LaunchAfterInstall,
    bool AllowDowngrade,
    bool EnableSilentNetworkUpdate,
    bool PreserveUserDataOnUninstall,
    string UserDataRootToken);

public static partial class StoryStandaloneRelease
{
    // This is the permanent installer family identity, unchanged by the TramaRamo rename so a TramaRamo install
    // upgrades an earlier StoryCanvas one. Product and
    // package codes must be fresh per released MSI and remain separate.
    public static readonly Guid InstallerUpgradeCode = Guid.Parse("e6d17f93-2b57-4426-943d-3bb7775fdf60");
    private sealed record InstallerPlanAttestation(StoryStandaloneReleaseInventory Inventory);
    private static readonly ConditionalWeakTable<StoryInstallerPolicyPlan, InstallerPlanAttestation> InstallerPlans = new();

    /// <summary>
    /// Creates one pure per-user installer policy over exact current release
    /// and runtime evidence. It writes, signs and installs nothing.
    /// </summary>
    public static StoryInstallerPolicyPlan CreateInstallerPolicyPlan(StoryStandaloneReleaseInventory inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        var current = VerifyCurrentInventory(inventory);
        var deployment = InspectWindowsDeployment(inventory);
        var versionParts = inventory.ProductVersion.Split('.').Select(int.Parse).ToArray();
        if (versionParts.Length != 3 || versionParts[0] > 255 || versionParts[1] > 255 || versionParts[2] > 65535)
            throw new NotSupportedException("The product version is outside Windows Installer version limits.");
        var desktop = deployment.Frameworks.Single(item => item.Name == "Microsoft.WindowsDesktop.App");
        var plan = new StoryInstallerPolicyPlan(
            StoryProductNames.InstallerProductName,
            inventory.ProductVersion,
            InstallerUpgradeCode,
            StoryInstallerScope.PerUser,
            "LocalAppDataFolder",
            StoryProductNames.InstallDirectory,
            inventory.EntryPoint,
            inventory.InventorySha256,
            deployment.Kind,
            desktop.Version,
            deployment.RequiresWindowsDesktopRuntime,
            true,
            false,
            false,
            false,
            false,
            false,
            true,
            StoryProductNames.UserDataRootToken);
        if (current.InventorySha256 != plan.PayloadInventorySha256)
            throw new IOException("The release payload changed while planning the installer policy.");
        InstallerPlans.Add(plan, new InstallerPlanAttestation(inventory));
        return plan;
    }

    /// <summary>Rechecks that an attested policy still owns the exact payload.</summary>
    public static StoryInstallerPolicyPlan VerifyCurrentInstallerPolicy(StoryInstallerPolicyPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!InstallerPlans.TryGetValue(plan, out var attestation))
            throw new InvalidOperationException("The installer policy was not created by this process.");
        var current = CreateInstallerPolicyPlan(attestation.Inventory);
        if (current != plan) throw new IOException("The installer policy or payload changed after planning.");
        return current;
    }
}
