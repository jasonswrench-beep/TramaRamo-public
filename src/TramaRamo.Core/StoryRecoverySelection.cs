using System.Runtime.CompilerServices;

namespace TramaRamo.Core;

public sealed record StoryRecoverySelectionItem(
    Guid RecoveryId,
    DateTimeOffset CapturedUtc,
    string SourcePath,
    long SourceSize,
    string SourceSha256,
    StoryRecoverySourceState SourceState,
    string RecoveryDirectory,
    long PackageSize,
    string PackageSha256);

public sealed class StoryRecoverySelectionSession
{
    private readonly IReadOnlyDictionary<Guid, StoryRecoveryCandidate> _candidates;
    private readonly ConditionalWeakTable<StoryRecoveryRestorePlan, StoryRecoveryCandidate> _plans = new();
    public IReadOnlyList<StoryRecoverySelectionItem> Items { get; }
    public IReadOnlyList<StoryRecoveryDiagnostic> Diagnostics { get; }

    internal StoryRecoverySelectionSession(
        IReadOnlyList<(StoryRecoveryCandidate Candidate, StoryRecoverySelectionItem Item)> entries,
        IReadOnlyList<StoryRecoveryDiagnostic> diagnostics)
    {
        _candidates = entries.ToDictionary(entry => entry.Candidate.RecoveryId, entry => entry.Candidate);
        Items = entries.Select(entry => entry.Item).ToArray();
        Diagnostics = diagnostics.ToArray();
    }

    public StoryRecoveryRestorePlan CreateRestorePlan(Guid recoveryId, string destination)
    {
        if (recoveryId == Guid.Empty || !_candidates.TryGetValue(recoveryId, out var candidate))
            throw new ArgumentException("Choose one current recovery candidate.", nameof(recoveryId));
        var plan = StoryRecoveryCatalog.CreateRestorePlan(candidate, destination);
        _plans.Add(plan, candidate);
        return plan;
    }

    public StoryRecoveryRestoreWriteResult RestoreCopy(StoryRecoveryRestorePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!_plans.TryGetValue(plan, out var candidate)
            || plan.RecoveryId != candidate.RecoveryId
            || plan.RecoveryDirectory != candidate.RecoveryDirectory
            || plan.RecoveryStoryPath != candidate.RecoveryStoryPath
            || plan.RecoveryStorySize != candidate.PackageSize
            || plan.RecoveryStorySha256 != candidate.PackageSha256
            || plan.OriginalSourcePath != candidate.SourcePath
            || plan.OriginalSourceState != candidate.SourceState)
            throw new InvalidOperationException("Create the restore plan from this manual selection session before copying.");
        return StoryRecoveryCatalog.WriteRestoreCopy(plan);
    }
}

public static partial class StoryRecoveryCatalog
{
    public static StoryRecoverySelectionSession CreateSelectionSession(StoryRecoveryCatalogResult catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(catalog.Candidates);
        ArgumentNullException.ThrowIfNull(catalog.Diagnostics);
        if (catalog.Candidates.Count > 1024 || catalog.Diagnostics.Count > 1024)
            throw new NotSupportedException("A recovery selection session accepts at most 1,024 candidates and diagnostics.");

        var directories = new HashSet<string>(StringComparer.Ordinal);
        var identities = new HashSet<Guid>();
        var entries = new List<(StoryRecoveryCandidate Candidate, StoryRecoverySelectionItem Item)>(catalog.Candidates.Count);
        foreach (var candidate in catalog.Candidates)
        {
            if (candidate == null || !CandidateAttestations.TryGetValue(candidate, out var attestation))
                throw new InvalidOperationException("Choose current recovery candidates returned by this catalog.");
            if (!directories.Add(candidate.RecoveryDirectory) || !identities.Add(candidate.RecoveryId))
                throw new InvalidDataException("The recovery selection contains a duplicate directory or identity.");
            var current = ReadCandidate(new DirectoryInfo(candidate.RecoveryDirectory));
            if (!EqualCandidate(candidate, current) || HashFile(candidate.MetadataPath) != attestation.MetadataSha256)
                throw new InvalidOperationException("A recovery candidate changed; scan the catalog again.");
            entries.Add((candidate, new StoryRecoverySelectionItem(candidate.RecoveryId, candidate.CapturedUtc,
                candidate.SourcePath, candidate.SourceSize, candidate.SourceSha256, candidate.SourceState,
                candidate.RecoveryDirectory, candidate.PackageSize, candidate.PackageSha256)));
        }

        var ordered = entries.OrderByDescending(entry => entry.Item.CapturedUtc)
            .ThenBy(entry => entry.Item.SourcePath, StringComparer.Ordinal)
            .ThenBy(entry => entry.Item.RecoveryDirectory, StringComparer.Ordinal).ToArray();
        return new StoryRecoverySelectionSession(ordered, catalog.Diagnostics);
    }
}
