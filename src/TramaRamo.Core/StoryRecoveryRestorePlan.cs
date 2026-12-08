using System.Runtime.CompilerServices;

namespace TramaRamo.Core;

public sealed record StoryRecoveryRestorePlan(
    Guid RecoveryId,
    string RecoveryDirectory,
    string RecoveryStoryPath,
    long RecoveryStorySize,
    string RecoveryStorySha256,
    string OriginalSourcePath,
    StoryRecoverySourceState OriginalSourceState,
    string DestinationPath);

public static partial class StoryRecoveryCatalog
{
    private sealed record RestorePlanAttestation(StoryRecoveryCandidate Candidate, string MetadataSha256);
    private static readonly ConditionalWeakTable<StoryRecoveryRestorePlan, RestorePlanAttestation> RestorePlans = new();

    public static StoryRecoveryRestorePlan CreateRestorePlan(StoryRecoveryCandidate candidate, string destination)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        if (!CandidateAttestations.TryGetValue(candidate, out var attestation))
            throw new InvalidOperationException("Choose a current recovery candidate returned by this catalog.");
        var current = ReadCandidate(new DirectoryInfo(candidate.RecoveryDirectory));
        if (!EqualCandidate(candidate, current) || HashFile(candidate.MetadataPath) != attestation.MetadataSha256)
            throw new InvalidOperationException("The recovery candidate changed; scan the catalog again.");

        var fullDestination = Path.GetFullPath(destination);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!Path.GetExtension(fullDestination).Equals(".story", StringComparison.OrdinalIgnoreCase)
            || fullDestination.Equals(Path.GetPathRoot(fullDestination), comparison)
            || fullDestination.Equals(candidate.SourcePath, comparison)
            || fullDestination.Equals(candidate.RecoveryStoryPath, comparison)
            || IsWithin(fullDestination, attestation.RecoveryRoot, comparison)
            || File.Exists(fullDestination) || Directory.Exists(fullDestination))
            throw new IOException("Restore requires a new .story destination outside the source and recovery trees.");
        var parent = Path.GetDirectoryName(fullDestination);
        if (string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent))
            throw new DirectoryNotFoundException("The restore destination directory does not exist.");
        for (DirectoryInfo? item = new(parent); item != null; item = item.Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Restore output cannot traverse a symbolic link or reparse point.");

        var plan = new StoryRecoveryRestorePlan(candidate.RecoveryId, candidate.RecoveryDirectory,
            candidate.RecoveryStoryPath, candidate.PackageSize, candidate.PackageSha256,
            candidate.SourcePath, candidate.SourceState, fullDestination);
        RestorePlans.Add(plan, new RestorePlanAttestation(candidate, attestation.MetadataSha256));
        return plan;
    }

    private static bool EqualCandidate(StoryRecoveryCandidate left, StoryRecoveryCandidate right) =>
        left.RecoveryDirectory == right.RecoveryDirectory && left.RecoveryStoryPath == right.RecoveryStoryPath
        && left.MetadataPath == right.MetadataPath && left.RecoveryId == right.RecoveryId
        && left.CapturedUtc == right.CapturedUtc && left.SourcePath == right.SourcePath
        && left.SourceSize == right.SourceSize && left.SourceSha256 == right.SourceSha256
        && left.SourceState == right.SourceState && left.SnapshotSha256 == right.SnapshotSha256
        && left.PackageSize == right.PackageSize && left.PackageSha256 == right.PackageSha256
        && left.Changes.SequenceEqual(right.Changes);

    private static bool IsWithin(string path, string root, StringComparison comparison)
    {
        root = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return path.Equals(root, comparison) || path.StartsWith(root + Path.DirectorySeparatorChar, comparison);
    }
}
