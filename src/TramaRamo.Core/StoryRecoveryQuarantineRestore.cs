using System.Runtime.CompilerServices;

namespace TramaRamo.Core;

public sealed record StoryRecoveryQuarantineEntry(
    Guid RecoveryId,
    DateTimeOffset CapturedUtc,
    string QuarantineDirectory,
    string SourcePath,
    long SourceSize,
    string SourceSha256,
    StoryRecoverySourceState SourceState,
    long PackageSize,
    string PackageSha256);

public sealed record StoryRecoveryQuarantineCatalogResult(
    IReadOnlyList<StoryRecoveryQuarantineEntry> Entries,
    IReadOnlyList<StoryRecoveryDiagnostic> Diagnostics);

public sealed record StoryRecoveryQuarantineRestorePlan(
    Guid RecoveryId,
    string SourceDirectory,
    string DestinationDirectory,
    string RecoveryRoot,
    long PackageSize,
    string PackageSha256,
    DateTimeOffset CapturedUtc);

public sealed record StoryRecoveryQuarantineRestoreResult(
    Guid RecoveryId,
    string SourceDirectory,
    string DestinationDirectory,
    long PackageSize,
    string PackageSha256);

public static partial class StoryRecoveryCatalog
{
    private static string CanonicalRecoveryDirectoryName(StoryRecoveryCandidate candidate) =>
        "storycanvas-" + candidate.SourceSha256[..16].ToLowerInvariant() + "-" + candidate.RecoveryId.ToString("N");

    private sealed record QuarantineEntryAttestation(
        StoryRecoveryCandidate Candidate,
        string RecoveryTrashRoot,
        string MetadataSha256);
    private sealed record QuarantineRestorePlanAttestation(
        StoryRecoveryQuarantineEntry Entry,
        StoryRecoveryCandidate Candidate,
        string MetadataSha256);
    private static readonly ConditionalWeakTable<StoryRecoveryQuarantineEntry, QuarantineEntryAttestation> QuarantineEntries = new();
    private static readonly ConditionalWeakTable<StoryRecoveryQuarantineRestorePlan, QuarantineRestorePlanAttestation> QuarantineRestorePlans = new();

    public static StoryRecoveryQuarantineCatalogResult ScanRecoveryTrash(string recoveryTrashRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recoveryTrashRoot);
        var trash = Path.GetFullPath(recoveryTrashRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var storyCanvas = Path.GetDirectoryName(trash);
        if (storyCanvas == null) throw new DirectoryNotFoundException("Choose the existing app-owned StoryCanvas/RecoveryTrash directory.");
        var recoveryRoot = Path.Combine(storyCanvas, "Recovery");
        if (!Directory.Exists(trash) || !Directory.Exists(recoveryRoot)
            || ValidateRecoveryTrashRoot(trash, recoveryRoot) != trash)
            throw new DirectoryNotFoundException("Choose the existing app-owned StoryCanvas/RecoveryTrash directory beside Recovery.");
        var entries = new DirectoryInfo(trash).EnumerateFileSystemInfos()
            .OrderBy(item => item.Name, StringComparer.Ordinal).Take(1025).ToArray();
        if (entries.Length > 1024) throw new NotSupportedException("The recovery quarantine catalog exceeds the 1,024-entry limit.");
        var results = new List<StoryRecoveryQuarantineEntry>();
        var diagnostics = new List<StoryRecoveryDiagnostic>();
        foreach (var item in entries)
        {
            try
            {
                if (item is not DirectoryInfo directory || (item.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("A recovery quarantine entry is not a real snapshot directory.");
                var candidate = ReadCandidate(directory);
                if (!directory.Name.Equals(candidate.RecoveryId.ToString("D"), StringComparison.Ordinal))
                    throw new InvalidDataException("A recovery quarantine directory does not match its recovery identity.");
                var entry = new StoryRecoveryQuarantineEntry(candidate.RecoveryId, candidate.CapturedUtc,
                    candidate.RecoveryDirectory, candidate.SourcePath, candidate.SourceSize, candidate.SourceSha256,
                    candidate.SourceState, candidate.PackageSize, candidate.PackageSha256);
                QuarantineEntries.Add(entry, new QuarantineEntryAttestation(candidate, trash, HashFile(candidate.MetadataPath)));
                results.Add(entry);
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidDataException or IOException or UnauthorizedAccessException
                or NotSupportedException or System.Text.Json.JsonException or System.Xml.XmlException)
            {
                diagnostics.Add(new StoryRecoveryDiagnostic(item.FullName, exception.Message));
            }
        }
        return new StoryRecoveryQuarantineCatalogResult(results.AsReadOnly(), diagnostics.AsReadOnly());
    }

    public static StoryRecoveryQuarantineRestorePlan CreateQuarantineRestorePlan(
        StoryRecoveryQuarantineEntry entry, string recoveryRoot)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(recoveryRoot);
        if (!QuarantineEntries.TryGetValue(entry, out var attestation))
            throw new InvalidOperationException("Choose an exact current recovery returned by the quarantine catalog.");
        var root = Path.GetFullPath(recoveryRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!Directory.Exists(root) || !Path.GetFileName(root).Equals("Recovery", StringComparison.Ordinal)
            || ValidateRecoveryTrashRoot(attestation.RecoveryTrashRoot, root) != attestation.RecoveryTrashRoot)
            throw new DirectoryNotFoundException("Restore only to the existing app-owned StoryCanvas/Recovery sibling.");
        var current = ReadCandidate(new DirectoryInfo(entry.QuarantineDirectory));
        if (!EqualCandidate(attestation.Candidate, current)
            || HashFile(current.MetadataPath) != attestation.MetadataSha256
            || entry.RecoveryId != current.RecoveryId || entry.PackageSize != current.PackageSize
            || entry.PackageSha256 != current.PackageSha256 || entry.CapturedUtc != current.CapturedUtc)
            throw new InvalidOperationException("The quarantined recovery changed; scan RecoveryTrash again.");
        var destination = Path.Combine(root, CanonicalRecoveryDirectoryName(current));
        if (File.Exists(destination) || Directory.Exists(destination))
            throw new IOException("The original recovery destination is no longer fresh.");
        var plan = new StoryRecoveryQuarantineRestorePlan(entry.RecoveryId, entry.QuarantineDirectory,
            destination, root, entry.PackageSize, entry.PackageSha256, entry.CapturedUtc);
        QuarantineRestorePlans.Add(plan, new QuarantineRestorePlanAttestation(entry, current, attestation.MetadataSha256));
        return plan;
    }

    public static StoryRecoveryQuarantineRestoreResult RestoreQuarantinedRecovery(StoryRecoveryQuarantineRestorePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!QuarantineRestorePlans.TryGetValue(plan, out var attestation)
            || plan.RecoveryId != attestation.Entry.RecoveryId
            || plan.SourceDirectory != attestation.Entry.QuarantineDirectory
            || plan.PackageSize != attestation.Entry.PackageSize
            || plan.PackageSha256 != attestation.Entry.PackageSha256
            || plan.CapturedUtc != attestation.Entry.CapturedUtc)
            throw new InvalidOperationException("Create a current exact recovery-quarantine restore plan first.");
        var current = ReadCandidate(new DirectoryInfo(plan.SourceDirectory));
        if (!EqualCandidate(attestation.Candidate, current)
            || HashFile(current.MetadataPath) != attestation.MetadataSha256)
            throw new InvalidOperationException("The quarantined recovery changed before restore.");
        var root = Path.GetFullPath(plan.RecoveryRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var trash = Path.GetDirectoryName(plan.SourceDirectory)!;
        if (!Directory.Exists(root) || ValidateRecoveryTrashRoot(trash, root) != trash
            || plan.DestinationDirectory != Path.Combine(root, CanonicalRecoveryDirectoryName(current))
            || File.Exists(plan.DestinationDirectory) || Directory.Exists(plan.DestinationDirectory))
            throw new IOException("The recovery restore destination is no longer fresh.");
        try
        {
            Directory.Move(plan.SourceDirectory, plan.DestinationDirectory);
            var moved = ReadCandidate(new DirectoryInfo(plan.DestinationDirectory));
            var expected = attestation.Candidate with
            {
                RecoveryDirectory = plan.DestinationDirectory,
                RecoveryStoryPath = Path.Combine(plan.DestinationDirectory, "recovery.story"),
                MetadataPath = Path.Combine(plan.DestinationDirectory, "recovery.json")
            };
            if (!EqualCandidate(expected, moved) || HashFile(moved.MetadataPath) != attestation.MetadataSha256)
                throw new IOException("The restored recovery did not retain its exact evidence.");
            return new StoryRecoveryQuarantineRestoreResult(plan.RecoveryId, plan.SourceDirectory,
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
            throw;
        }
    }
}
