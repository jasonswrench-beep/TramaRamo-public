using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace TramaRamo.Core;

public sealed record StoryRecoverySnapshotWriteResult(
    string RecoveryDirectory,
    string RecoveryStoryPath,
    string MetadataPath,
    long StorySize,
    string StorySha256,
    long MetadataSize,
    string MetadataSha256);

public sealed partial class StoryProject
{
    public StoryRecoverySnapshotWriteResult WriteRecoverySnapshot(StoryRecoverySnapshotPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        lock (_mediaGate)
        {
            if (!_recoveryPlans.TryGetValue(plan, out var attestation)
                || !EqualSnapshots(attestation.Snapshot, CaptureSnapshot()))
                throw new InvalidOperationException("Create a new recovery plan from the current dirty project state.");
            VerifyRecoveryPlanCurrent(plan, attestation.Snapshot);
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!Path.GetDirectoryName(plan.RecoveryDirectory)!.Equals(plan.RecoveryRoot, comparison)
                || !plan.RecoveryStoryPath.Equals(Path.Combine(plan.RecoveryDirectory, "recovery.story"), comparison)
                || !plan.MetadataPath.Equals(Path.Combine(plan.RecoveryDirectory, "recovery.json"), comparison)
                || File.Exists(plan.RecoveryDirectory) || Directory.Exists(plan.RecoveryDirectory))
                throw new IOException("The recovery destination is unsafe, changed or already exists.");

            var leaf = Path.GetFileName(plan.RecoveryDirectory);
            var staging = Path.Combine(plan.RecoveryRoot, "." + leaf + ".storycanvas-" + Guid.NewGuid().ToString("N"));
            var stagingStory = Path.Combine(staging, "recovery.story");
            var stagingMetadata = Path.Combine(staging, "recovery.json");
            try
            {
                if (Directory.Exists(staging) || File.Exists(staging)) throw new IOException("The owned recovery staging path already exists.");
                Directory.CreateDirectory(staging);
                BuildRecoveryPackageChanges(out var replacements, out var additions);
                PreservingZip.WriteCopy(FilePath, stagingStory, replacements, additions, _removedParts, overwrite: false);
                VerifyRecoveryPackage(stagingStory, plan);
                _ = StoryProject.Open(stagingStory);
                var storySize = new FileInfo(stagingStory).Length;
                var storySha = HashFile(stagingStory);
                var metadata = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    schema = "storycanvas-recovery-v1",
                    recoveryId = plan.RecoveryId,
                    capturedUtc = plan.CapturedUtc,
                    source = new { path = plan.SourcePath, size = plan.SourceSize, sha256 = plan.SourceSha256 },
                    snapshotSha256 = plan.SnapshotSha256,
                    package = new { file = "recovery.story", size = storySize, sha256 = storySha },
                    changes = plan.Changes.Select(change => new
                    {
                        part = change.PartName, kind = change.Kind.ToString(), size = change.Size, sha256 = change.Sha256
                    }).ToArray()
                }, new JsonSerializerOptions { WriteIndented = true });
                using (var output = new FileStream(stagingMetadata, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    output.Write(metadata);
                    output.Flush(flushToDisk: true);
                }
                var metadataSha = Convert.ToHexString(SHA256.HashData(metadata));
                VerifyRecoveryPlanCurrent(plan, attestation.Snapshot);
                if (File.Exists(plan.RecoveryDirectory) || Directory.Exists(plan.RecoveryDirectory))
                    throw new IOException("The recovery destination appeared while the snapshot was being written.");
                Directory.Move(staging, plan.RecoveryDirectory);
                return new StoryRecoverySnapshotWriteResult(plan.RecoveryDirectory, plan.RecoveryStoryPath,
                    plan.MetadataPath, storySize, storySha, metadata.LongLength, metadataSha);
            }
            catch
            {
                CleanupRecoveryStaging(staging);
                throw;
            }
        }
    }

    private void VerifyRecoveryPlanCurrent(StoryRecoverySnapshotPlan plan, ProjectSnapshot attested)
    {
        if (!EqualSnapshots(attested, CaptureSnapshot()) || !IsDirty)
            throw new InvalidOperationException("The recovery plan is stale or the project is no longer dirty.");
        byte[] currentSourceHash;
        long currentSourceSize;
        using (var source = File.OpenRead(FilePath))
        {
            currentSourceSize = source.Length;
            currentSourceHash = SHA256.HashData(source);
        }
        if (plan.SourcePath != FilePath || plan.SourceSize != currentSourceSize
            || plan.SourceSha256 != Convert.ToHexString(currentSourceHash)
            || !CryptographicOperations.FixedTimeEquals(currentSourceHash, _sourceHash))
            throw new IOException("The original source changed before recovery could be written.");
        var evidence = CaptureRecoveryEvidence(attested, out var changedBytes);
        if (changedBytes != plan.ChangedBytes || !evidence.SequenceEqual(plan.Changes))
            throw new InvalidOperationException("The recovery evidence no longer matches the attested project state.");
    }

    private void BuildRecoveryPackageChanges(out Dictionary<string, byte[]> replacements,
        out Dictionary<string, byte[]> additions)
    {
        replacements = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var partName in _edits.Keys.Select(edit => edit.Part).Distinct())
        {
            var part = GetPart(partName);
            var text = part.PatchedText(_edits);
            _ = LexicalXml.Parse(text);
            replacements[partName] = part.Encode(text);
        }
        foreach (var pair in _partOverrides)
            if (!replacements.ContainsKey(pair.Key)) replacements.Add(pair.Key, pair.Value);
        additions = replacements.Where(pair => !_sourceEntrySizes.ContainsKey(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        foreach (var name in additions.Keys) replacements.Remove(name);
    }

    private void VerifyRecoveryPackage(string path, StoryRecoverySnapshotPlan plan)
    {
        using var archive = new ZipArchive(File.OpenRead(path), ZipArchiveMode.Read, leaveOpen: false, entryNameEncoding: LegacyZipEncoding);
        var entries = archive.Entries.ToArray();
        if (entries.GroupBy(entry => entry.FullName, StringComparer.Ordinal).Any(group => group.Count() != 1)
            || !entries.Select(entry => entry.FullName).ToHashSet(StringComparer.Ordinal).SetEquals(_entrySizes.Keys))
            throw new InvalidDataException("The staged recovery package inventory does not match the attested project.");
        foreach (var change in plan.Changes)
        {
            var entry = archive.GetEntry(change.PartName);
            if (change.Kind == StoryRecoveryPartKind.Removed)
            {
                if (entry != null) throw new InvalidDataException("A removed part remained in the staged recovery package.");
                continue;
            }
            if (entry == null || entry.Length != change.Size) throw new InvalidDataException("A changed recovery part is missing or has the wrong size.");
            var bytes = ReadEntry(entry);
            if (Convert.ToHexString(SHA256.HashData(bytes)) != change.Sha256)
                throw new InvalidDataException("A changed recovery part does not match its planned hash.");
        }
    }

    private static string HashFile(string path)
    {
        using var source = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(source));
    }

    private static void CleanupRecoveryStaging(string staging)
    {
        try { if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
