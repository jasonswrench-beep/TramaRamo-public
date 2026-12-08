using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace TramaRamo.Core;

public sealed record StoryLegacyOleWorkingCopyPlan(
    string SourcePath,
    long SourceSize,
    string SourceSha256,
    string DestinationPath);

public sealed record StoryLegacyOleWorkingCopyResult(
    string SourcePath,
    string DestinationPath,
    long Size,
    string Sha256);

public static partial class StoryLegacyOleReader
{
    private sealed record InventoryAttestation(string SourcePath, long SourceSize, string SourceSha256);

    private sealed class WorkingCopyAttestation(InventoryAttestation inventory)
    {
        private int _used;
        public InventoryAttestation Inventory { get; } = inventory;
        public bool TryBegin() => Interlocked.CompareExchange(ref _used, 1, 0) == 0;
    }

    private static readonly ConditionalWeakTable<StoryLegacyOleInventory, InventoryAttestation> Inventories = new();
    private static readonly ConditionalWeakTable<StoryLegacyOleWorkingCopyPlan, WorkingCopyAttestation> WorkingCopyPlans = new();

    private static void RegisterInventory(StoryLegacyOleInventory inventory) =>
        Inventories.Add(inventory, new InventoryAttestation(inventory.SourcePath, inventory.SourceSize, inventory.SourceSha256));

    public static StoryLegacyOleWorkingCopyPlan PlanWorkingCopy(StoryLegacyOleInventory inventory,
        string destinationPath)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        if (!Inventories.TryGetValue(inventory, out var attestation)
            || inventory.SourcePath != attestation.SourcePath || inventory.SourceSize != attestation.SourceSize
            || inventory.SourceSha256 != attestation.SourceSha256)
            throw new InvalidOperationException("Inspect the current legacy source before planning a working copy.");
        var current = Inspect(attestation.SourcePath);
        if (current.SourceSize != attestation.SourceSize || current.SourceSha256 != attestation.SourceSha256)
            throw new InvalidOperationException("The legacy source changed; inspect it again before copying.");
        var destination = ValidateWorkingCopyDestination(destinationPath, attestation.SourcePath);
        var plan = new StoryLegacyOleWorkingCopyPlan(attestation.SourcePath, attestation.SourceSize,
            attestation.SourceSha256, destination);
        WorkingCopyPlans.Add(plan, new WorkingCopyAttestation(attestation));
        return plan;
    }

    public static StoryLegacyOleWorkingCopyResult WriteWorkingCopy(StoryLegacyOleWorkingCopyPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!WorkingCopyPlans.TryGetValue(plan, out var attestation) || !attestation.TryBegin())
            throw new InvalidOperationException("Create one current unused working-copy plan before copying.");
        VerifyWorkingCopyPlanCurrent(plan, attestation.Inventory);
        var parent = Path.GetDirectoryName(plan.DestinationPath)!;
        var staging = Path.Combine(parent, "." + Path.GetFileName(plan.DestinationPath)
            + ".storycanvas-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            if (File.Exists(staging) || Directory.Exists(staging))
                throw new IOException("The owned legacy-copy staging path already exists.");
            string heldSourceSha;
            using (var source = new FileStream(plan.SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (source.Length != plan.SourceSize || HashStream(source) != plan.SourceSha256)
                    throw new IOException("The held legacy source no longer matches the working-copy plan.");
                source.Position = 0;
                using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    source.CopyTo(output, 128 * 1024);
                    output.Flush(flushToDisk: true);
                }
                heldSourceSha = HashStream(source);
            }
            if (heldSourceSha != plan.SourceSha256)
                throw new IOException("The held legacy source changed while its working copy was written.");
            VerifyStagedWorkingCopy(staging, plan);
            VerifyWorkingCopyPlanCurrent(plan, attestation.Inventory);
            VerifyStagedWorkingCopy(staging, plan);
            File.Move(staging, plan.DestinationPath, overwrite: false);
            return new StoryLegacyOleWorkingCopyResult(plan.SourcePath, plan.DestinationPath,
                plan.SourceSize, plan.SourceSha256);
        }
        catch
        {
            CleanupWorkingCopyStaging(staging);
            throw;
        }
    }

    private static void VerifyWorkingCopyPlanCurrent(StoryLegacyOleWorkingCopyPlan plan,
        InventoryAttestation attestation)
    {
        if (plan.SourcePath != attestation.SourcePath || plan.SourceSize != attestation.SourceSize
            || plan.SourceSha256 != attestation.SourceSha256)
            throw new InvalidOperationException("The legacy working-copy plan does not match its inspected source.");
        var current = Inspect(plan.SourcePath);
        if (current.SourceSize != plan.SourceSize || current.SourceSha256 != plan.SourceSha256)
            throw new InvalidOperationException("The legacy source changed before its working copy was committed.");
        if (ValidateWorkingCopyDestination(plan.DestinationPath, plan.SourcePath) != plan.DestinationPath)
            throw new InvalidOperationException("The legacy working-copy destination changed.");
    }

    private static string ValidateWorkingCopyDestination(string destinationPath, string sourcePath)
    {
        var destination = Path.GetFullPath(destinationPath);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var leaf = Path.GetFileName(destination);
        if (!Path.GetExtension(destination).Equals(".story", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(leaf) || leaf.Length > 240 || leaf != leaf.Trim()
            || leaf.Any(char.IsControl) || destination.Equals(Path.GetPathRoot(destination), comparison)
            || destination.Equals(sourcePath, comparison) || File.Exists(destination) || Directory.Exists(destination))
            throw new IOException("A legacy working copy requires a new .story destination separate from its source.");
        var parent = Path.GetDirectoryName(destination);
        if (string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent))
            throw new DirectoryNotFoundException("The legacy working-copy destination directory does not exist.");
        for (DirectoryInfo? item = new(parent); item != null; item = item.Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("A legacy working copy cannot traverse a symbolic link or reparse point.");
        return destination;
    }

    private static void VerifyStagedWorkingCopy(string staging, StoryLegacyOleWorkingCopyPlan plan)
    {
        var file = new FileInfo(staging);
        if (!file.Exists || (file.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0
            || file.Length != plan.SourceSize || HashFile(staging) != plan.SourceSha256)
            throw new InvalidDataException("The staged legacy working copy is not byte-identical to its source.");
    }

    private static string HashStream(FileStream stream)
    {
        stream.Position = 0;
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static string HashFile(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return HashStream(stream);
    }

    private static void CleanupWorkingCopyStaging(string staging)
    {
        try { if (File.Exists(staging)) File.Delete(staging); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
