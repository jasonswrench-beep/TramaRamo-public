using System.Runtime.CompilerServices;

namespace TramaRamo.Core;

public sealed record StoryRecoveryQuarantinePlan(
    Guid RecoveryId,
    string SourceDirectory,
    string DestinationDirectory,
    string RecoveryTrashRoot,
    long PackageSize,
    string PackageSha256,
    DateTimeOffset CapturedUtc);

public sealed record StoryRecoveryQuarantineResult(
    Guid RecoveryId,
    string SourceDirectory,
    string DestinationDirectory,
    long PackageSize,
    string PackageSha256);

public static partial class StoryRecoveryCatalog
{
    private sealed record QuarantinePlanAttestation(
        StoryRecoveryRetentionPlan RetentionPlan,
        StoryRecoveryRetentionItem Item,
        StoryRecoveryCandidate Candidate,
        string MetadataSha256);
    private static readonly ConditionalWeakTable<StoryRecoveryQuarantinePlan, QuarantinePlanAttestation> QuarantinePlans = new();

    public static StoryRecoveryQuarantinePlan CreateQuarantinePlan(
        StoryRecoveryRetentionPlan retentionPlan,
        StoryRecoveryRetentionItem item,
        string recoveryTrashRoot)
    {
        ArgumentNullException.ThrowIfNull(retentionPlan);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentException.ThrowIfNullOrWhiteSpace(recoveryTrashRoot);
        if (!RetentionPlans.TryGetValue(retentionPlan, out var retentionAttestation)
            || !retentionPlan.Items.Any(candidate => ReferenceEquals(candidate, item)))
            throw new InvalidOperationException("Choose an exact current item from an attested retention plan.");
        if (item.Disposition != StoryRecoveryRetentionDisposition.ReviewForCleanup
            || item.Reasons != StoryRecoveryRetentionReason.RedundantOlderMatchingSource
            || item.SourceState != StoryRecoverySourceState.Matching)
            throw new InvalidOperationException("Only one explicitly selected redundant older matching-source recovery may be quarantined.");
        var candidate = retentionAttestation.Candidates.SingleOrDefault(value =>
            value.RecoveryId == item.RecoveryId && value.RecoveryDirectory == item.RecoveryDirectory)
            ?? throw new InvalidOperationException("The retention item has no exact current candidate.");
        if (!CandidateAttestations.TryGetValue(candidate, out var candidateAttestation))
            throw new InvalidOperationException("The recovery candidate is not current.");
        var current = ReadCandidate(new DirectoryInfo(candidate.RecoveryDirectory));
        if (!EqualCandidate(candidate, current) || HashFile(candidate.MetadataPath) != candidateAttestation.MetadataSha256
            || candidate.PackageSize != item.PackageSize || candidate.PackageSha256 != item.PackageSha256)
            throw new InvalidOperationException("The selected recovery changed; scan and plan retention again.");

        var trash = ValidateRecoveryTrashRoot(recoveryTrashRoot, candidateAttestation.RecoveryRoot);
        if (Path.GetFileName(candidate.RecoveryDirectory) != CanonicalRecoveryDirectoryName(candidate))
            throw new NotSupportedException("Only canonically named app-owned recovery snapshots can be quarantined and restored to their original directory.");
        var destination = Path.Combine(trash, candidate.RecoveryId.ToString("D"));
        if (File.Exists(destination) || Directory.Exists(destination))
            throw new IOException("The recovery quarantine destination already exists.");
        var plan = new StoryRecoveryQuarantinePlan(candidate.RecoveryId, candidate.RecoveryDirectory,
            destination, trash, candidate.PackageSize, candidate.PackageSha256, candidate.CapturedUtc);
        QuarantinePlans.Add(plan, new QuarantinePlanAttestation(retentionPlan, item, candidate,
            candidateAttestation.MetadataSha256));
        return plan;
    }

    public static StoryRecoveryQuarantineResult Quarantine(StoryRecoveryQuarantinePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!QuarantinePlans.TryGetValue(plan, out var attestation)
            || !RetentionPlans.TryGetValue(attestation.RetentionPlan, out _)
            || !ReferenceEquals(attestation.RetentionPlan.Items.Single(item => item.RecoveryId == plan.RecoveryId), attestation.Item)
            || plan.SourceDirectory != attestation.Candidate.RecoveryDirectory
            || plan.PackageSize != attestation.Candidate.PackageSize
            || plan.PackageSha256 != attestation.Candidate.PackageSha256
            || plan.CapturedUtc != attestation.Candidate.CapturedUtc)
            throw new InvalidOperationException("Create a current exact recovery quarantine plan first.");
        var current = ReadCandidate(new DirectoryInfo(plan.SourceDirectory));
        if (!EqualCandidate(attestation.Candidate, current)
            || HashFile(attestation.Candidate.MetadataPath) != attestation.MetadataSha256)
            throw new InvalidOperationException("The selected recovery changed before quarantine.");
        var trash = ValidateRecoveryTrashRoot(plan.RecoveryTrashRoot,
            Path.GetDirectoryName(plan.SourceDirectory)!);
        if (trash != plan.RecoveryTrashRoot || plan.DestinationDirectory != Path.Combine(trash, plan.RecoveryId.ToString("D"))
            || File.Exists(plan.DestinationDirectory) || Directory.Exists(plan.DestinationDirectory))
            throw new IOException("The recovery quarantine destination is no longer fresh.");
        var createdTrash = false;
        try
        {
            if (!Directory.Exists(trash))
            {
                Directory.CreateDirectory(trash);
                createdTrash = true;
            }
            if ((new DirectoryInfo(trash).Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The recovery quarantine root is a symbolic link or reparse point.");
            Directory.Move(plan.SourceDirectory, plan.DestinationDirectory);
            var moved = ReadCandidate(new DirectoryInfo(plan.DestinationDirectory));
            var expected = attestation.Candidate with
            {
                RecoveryDirectory = plan.DestinationDirectory,
                RecoveryStoryPath = Path.Combine(plan.DestinationDirectory, "recovery.story"),
                MetadataPath = Path.Combine(plan.DestinationDirectory, "recovery.json")
            };
            if (!EqualCandidate(expected, moved) || HashFile(moved.MetadataPath) != attestation.MetadataSha256)
                throw new IOException("The quarantined recovery did not retain its exact evidence.");
            return new StoryRecoveryQuarantineResult(plan.RecoveryId, plan.SourceDirectory,
                plan.DestinationDirectory, moved.PackageSize, moved.PackageSha256);
        }
        catch
        {
            try
            {
                if (!Directory.Exists(plan.SourceDirectory) && Directory.Exists(plan.DestinationDirectory))
                    Directory.Move(plan.DestinationDirectory, plan.SourceDirectory);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            try
            {
                if (createdTrash && Directory.Exists(trash) && !Directory.EnumerateFileSystemEntries(trash).Any())
                    Directory.Delete(trash);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    private static string ValidateRecoveryTrashRoot(string value, string recoveryRoot)
    {
        var trash = Path.GetFullPath(value).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var recovery = Path.GetFullPath(recoveryRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var storyCanvas = Path.GetDirectoryName(recovery);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!Path.GetFileName(recovery).Equals("Recovery", StringComparison.Ordinal)
            || storyCanvas == null || !Path.GetFileName(storyCanvas).Equals("StoryCanvas", StringComparison.Ordinal)
            || !Path.GetFileName(trash).Equals("RecoveryTrash", StringComparison.Ordinal)
            || !string.Equals(Path.GetDirectoryName(trash), storyCanvas, comparison)
            || File.Exists(trash))
            throw new IOException("Recovery quarantine must use the app-owned StoryCanvas/RecoveryTrash sibling.");
        for (DirectoryInfo? parent = new(storyCanvas); parent != null; parent = parent.Parent)
            if ((parent.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Recovery quarantine cannot traverse a symbolic link or reparse point.");
        if (Directory.Exists(trash) && (new DirectoryInfo(trash).Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("The recovery quarantine root is a symbolic link or reparse point.");
        return trash;
    }
}
