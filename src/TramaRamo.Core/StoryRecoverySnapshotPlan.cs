using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace TramaRamo.Core;

public enum StoryRecoveryPartKind
{
    Added,
    Modified,
    Removed
}

public sealed record StoryRecoveryPartEvidence(
    string PartName,
    StoryRecoveryPartKind Kind,
    long Size,
    string Sha256);

public sealed record StoryRecoverySnapshotPlan(
    Guid RecoveryId,
    DateTimeOffset CapturedUtc,
    string SourcePath,
    long SourceSize,
    string SourceSha256,
    string RecoveryRoot,
    string RecoveryDirectory,
    string RecoveryStoryPath,
    string MetadataPath,
    string SnapshotSha256,
    long ChangedBytes,
    IReadOnlyList<StoryRecoveryPartEvidence> Changes);

public sealed partial class StoryProject
{
    private sealed record RecoveryPlanAttestation(ProjectSnapshot Snapshot);
    private readonly ConditionalWeakTable<StoryRecoverySnapshotPlan, RecoveryPlanAttestation> _recoveryPlans = new();

    /// <summary>
    /// Plans one app-owned recovery snapshot without writing any file or
    /// changing saved/Undo state. The caller supplies identity/time only.
    /// </summary>
    public StoryRecoverySnapshotPlan CreateRecoverySnapshotPlan(
        string recoveryRoot, Guid recoveryId, DateTimeOffset capturedUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recoveryRoot);
        if (recoveryId == Guid.Empty) throw new ArgumentException("A nonempty recovery identity is required.", nameof(recoveryId));
        if (capturedUtc.Offset != TimeSpan.Zero || capturedUtc.Year is < 2000 or > 2100)
            throw new ArgumentOutOfRangeException(nameof(capturedUtc), "Use a bounded UTC recovery timestamp.");

        lock (_mediaGate)
        {
            var snapshot = CaptureSnapshot();
            if (EqualSnapshots(snapshot, _savedSnapshot)) throw new InvalidOperationException("A clean project does not need a recovery snapshot.");
            var root = Path.GetFullPath(recoveryRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (root == Path.GetPathRoot(root) || !Directory.Exists(root))
                throw new DirectoryNotFoundException("The app-owned StoryCanvas recovery directory does not exist.");
            var recoveryDirectory = new DirectoryInfo(root);
            if (!recoveryDirectory.Name.Equals("Recovery", StringComparison.OrdinalIgnoreCase)
                || recoveryDirectory.Parent == null || !recoveryDirectory.Parent.Name.Equals("StoryCanvas", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Recovery output must stay below an app-owned StoryCanvas/Recovery directory.");
            for (DirectoryInfo? item = recoveryDirectory; item != null; item = item.Parent)
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Recovery output cannot traverse a symbolic link or reparse point.");

            byte[] sourceHash;
            long sourceSize;
            using (var source = File.OpenRead(FilePath))
            {
                sourceSize = source.Length;
                sourceHash = SHA256.HashData(source);
            }
            if (!CryptographicOperations.FixedTimeEquals(sourceHash, _sourceHash))
                throw new IOException("The source project changed outside TramaRamo. Open it again before planning recovery.");
            var sourceSha = Convert.ToHexString(sourceHash);

            var changes = CaptureRecoveryEvidence(snapshot, out var changedBytes);

            var leaf = "storycanvas-" + sourceSha[..16].ToLowerInvariant() + "-" + recoveryId.ToString("N");
            var recoveryDirectoryPath = Path.Combine(root, leaf);
            var storyPath = Path.Combine(recoveryDirectoryPath, "recovery.story");
            var metadataPath = Path.Combine(recoveryDirectoryPath, "recovery.json");
            if (recoveryDirectoryPath.Equals(FilePath, StringComparison.OrdinalIgnoreCase)
                || File.Exists(recoveryDirectoryPath) || Directory.Exists(recoveryDirectoryPath))
                throw new IOException("Choose a new recovery identity; its app-owned target already exists.");
            var snapshotBytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "storycanvas-recovery-plan-v1",
                source = new { path = FilePath, size = sourceSize, sha256 = sourceSha },
                changes = changes.Select(change => new
                {
                    part = change.PartName, kind = change.Kind.ToString(), size = change.Size, sha256 = change.Sha256
                }).ToArray()
            });
            var plan = new StoryRecoverySnapshotPlan(recoveryId, capturedUtc, FilePath, sourceSize, sourceSha,
                root, recoveryDirectoryPath, storyPath, metadataPath, Convert.ToHexString(SHA256.HashData(snapshotBytes)),
                changedBytes, changes.AsReadOnly());
            _recoveryPlans.Add(plan, new RecoveryPlanAttestation(snapshot));
            return plan;
        }
    }

    private List<StoryRecoveryPartEvidence> CaptureRecoveryEvidence(ProjectSnapshot snapshot, out long changedBytes)
    {
        var names = snapshot.Edits.Keys.Select(key => key.Part).Concat(snapshot.Parts.Keys).Concat(snapshot.Removed)
            .Distinct(StringComparer.Ordinal).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        if (names.Length is < 1 or > 30000) throw new InvalidDataException("The recovery change set is empty or too large.");
        var changes = new List<StoryRecoveryPartEvidence>(names.Length);
        changedBytes = 0;
        foreach (var name in names)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 4096 || name.StartsWith('/') || name.Contains('\\')
                || name.Split('/').Any(segment => segment is "" or "." or ".."))
                throw new InvalidDataException("The recovery change set contains an unsafe package part name.");
            if (snapshot.Removed.Contains(name))
            {
                changes.Add(new StoryRecoveryPartEvidence(name, StoryRecoveryPartKind.Removed, 0, ""));
                continue;
            }
            var bytes = CurrentPartBytes(name);
            if (bytes.LongLength > 128L * 1024 * 1024 || changedBytes > 512L * 1024 * 1024 - bytes.LongLength)
                throw new NotSupportedException("The recovery change set exceeds the 512 MiB snapshot limit.");
            changedBytes += bytes.LongLength;
            changes.Add(new StoryRecoveryPartEvidence(name,
                _sourceEntrySizes.ContainsKey(name) ? StoryRecoveryPartKind.Modified : StoryRecoveryPartKind.Added,
                bytes.LongLength, Convert.ToHexString(SHA256.HashData(bytes))));
        }
        return changes;
    }
}
