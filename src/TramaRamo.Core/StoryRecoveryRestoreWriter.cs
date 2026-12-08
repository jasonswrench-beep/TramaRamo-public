using System.Security.Cryptography;

namespace TramaRamo.Core;

public sealed record StoryRecoveryRestoreWriteResult(
    string DestinationPath,
    long Size,
    string Sha256);

public static partial class StoryRecoveryCatalog
{
    public static StoryRecoveryRestoreWriteResult WriteRestoreCopy(StoryRecoveryRestorePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!RestorePlans.TryGetValue(plan, out var attestation))
            throw new InvalidOperationException("Create a current attested restore plan before copying.");
        VerifyRestorePlanCurrent(plan, attestation);
        var parent = Path.GetDirectoryName(plan.DestinationPath)!;
        var staging = Path.Combine(parent, "." + Path.GetFileName(plan.DestinationPath)
            + ".storycanvas-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            if (File.Exists(staging) || Directory.Exists(staging)) throw new IOException("The owned restore staging path already exists.");
            using (var source = new FileStream(plan.RecoveryStoryPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                source.CopyTo(output);
                output.Flush(flushToDisk: true);
            }
            var size = new FileInfo(staging).Length;
            var sha = HashFile(staging);
            if (size != plan.RecoveryStorySize || sha != plan.RecoveryStorySha256)
                throw new InvalidDataException("The staged restore copy does not match the recovery package.");
            _ = StoryProject.Open(staging);
            VerifyRestorePlanCurrent(plan, attestation);
            File.Move(staging, plan.DestinationPath, overwrite: false);
            return new StoryRecoveryRestoreWriteResult(plan.DestinationPath, size, sha);
        }
        catch
        {
            CleanupRestoreStaging(staging);
            throw;
        }
    }

    private static void VerifyRestorePlanCurrent(StoryRecoveryRestorePlan plan, RestorePlanAttestation attestation)
    {
        var candidate = attestation.Candidate;
        var current = ReadCandidate(new DirectoryInfo(candidate.RecoveryDirectory));
        if (!EqualCandidate(candidate, current) || HashFile(candidate.MetadataPath) != attestation.MetadataSha256
            || plan.RecoveryId != candidate.RecoveryId || plan.RecoveryDirectory != candidate.RecoveryDirectory
            || plan.RecoveryStoryPath != candidate.RecoveryStoryPath || plan.RecoveryStorySize != candidate.PackageSize
            || plan.RecoveryStorySha256 != candidate.PackageSha256 || plan.OriginalSourcePath != candidate.SourcePath
            || plan.OriginalSourceState != candidate.SourceState)
            throw new InvalidOperationException("The recovery candidate or restore plan changed before copying.");
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (File.Exists(plan.DestinationPath) || Directory.Exists(plan.DestinationPath)
            || plan.DestinationPath.Equals(candidate.SourcePath, comparison)
            || plan.DestinationPath.Equals(candidate.RecoveryStoryPath, comparison)
            || IsWithin(plan.DestinationPath, Path.GetDirectoryName(candidate.RecoveryDirectory)!, comparison))
            throw new IOException("The restore destination is no longer fresh or safe.");
        var parent = Path.GetDirectoryName(plan.DestinationPath);
        if (string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent))
            throw new DirectoryNotFoundException("The restore destination directory no longer exists.");
        for (DirectoryInfo? item = new(parent); item != null; item = item.Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Restore output cannot traverse a symbolic link or reparse point.");
    }

    private static void CleanupRestoreStaging(string staging)
    {
        try { if (File.Exists(staging)) File.Delete(staging); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
