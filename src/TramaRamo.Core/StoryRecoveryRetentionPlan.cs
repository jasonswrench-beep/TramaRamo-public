using System.Runtime.CompilerServices;

namespace TramaRamo.Core;

public enum StoryRecoveryRetentionDisposition
{
    Retain,
    ReviewForCleanup
}

[Flags]
public enum StoryRecoveryRetentionReason
{
    None = 0,
    NewestForSource = 1,
    WithinMinimumAge = 2,
    OnlyRecoveryForSource = 4,
    OriginalSourceUnavailable = 8,
    RedundantOlderMatchingSource = 16
}

public sealed record StoryRecoveryRetentionItem(
    string SourcePath,
    long SourceSize,
    string SourceSha256,
    Guid RecoveryId,
    DateTimeOffset CapturedUtc,
    string RecoveryDirectory,
    long PackageSize,
    string PackageSha256,
    StoryRecoverySourceState SourceState,
    StoryRecoveryRetentionDisposition Disposition,
    StoryRecoveryRetentionReason Reasons);

public sealed record StoryRecoveryRetentionPlan(
    int KeepNewestPerSource,
    TimeSpan MinimumAge,
    DateTimeOffset EvaluatedUtc,
    DateTimeOffset ReviewBeforeUtc,
    IReadOnlyList<StoryRecoveryRetentionItem> Items,
    int RetainedCount,
    int ReviewCount,
    long ReviewBytes);

public static partial class StoryRecoveryCatalog
{
    private readonly record struct RecoverySourceIdentity(string Path, long Size, string Sha256);
    private sealed record RetentionPlanAttestation(IReadOnlyList<StoryRecoveryCandidate> Candidates);
    private static readonly ConditionalWeakTable<StoryRecoveryRetentionPlan, RetentionPlanAttestation> RetentionPlans = new();

    public static StoryRecoveryRetentionPlan CreateRetentionPlan(
        StoryRecoveryCatalogResult catalog,
        int keepNewestPerSource,
        TimeSpan minimumAge,
        DateTimeOffset evaluatedUtc)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(catalog.Candidates);
        ArgumentNullException.ThrowIfNull(catalog.Diagnostics);
        if (keepNewestPerSource is < 1 or > 1024)
            throw new ArgumentOutOfRangeException(nameof(keepNewestPerSource), "Keep between 1 and 1,024 newest recoveries per source.");
        if (minimumAge < TimeSpan.Zero || minimumAge > TimeSpan.FromDays(3650))
            throw new ArgumentOutOfRangeException(nameof(minimumAge), "Minimum age must be between zero and ten years.");
        if (evaluatedUtc.Offset != TimeSpan.Zero || evaluatedUtc.Year is < 2000 or > 2100)
            throw new ArgumentOutOfRangeException(nameof(evaluatedUtc), "Evaluation time must be bounded UTC.");
        if (catalog.Candidates.Count > 1024)
            throw new NotSupportedException("A retention plan accepts at most 1,024 recovery candidates.");

        var current = new List<StoryRecoveryCandidate>(catalog.Candidates.Count);
        var directories = new HashSet<string>(StringComparer.Ordinal);
        var identities = new HashSet<Guid>();
        foreach (var candidate in catalog.Candidates)
        {
            if (candidate == null || !CandidateAttestations.TryGetValue(candidate, out var attestation))
                throw new InvalidOperationException("Choose current recovery candidates returned by this catalog.");
            if (!directories.Add(candidate.RecoveryDirectory) || !identities.Add(candidate.RecoveryId))
                throw new InvalidDataException("The retention candidate list contains a duplicate directory or identity.");
            var reread = ReadCandidate(new DirectoryInfo(candidate.RecoveryDirectory));
            if (!EqualCandidate(candidate, reread) || HashFile(candidate.MetadataPath) != attestation.MetadataSha256)
                throw new InvalidOperationException("A recovery candidate changed; scan the catalog again.");
            current.Add(candidate);
        }

        var reviewBefore = evaluatedUtc - minimumAge;
        var items = new List<StoryRecoveryRetentionItem>(current.Count);
        foreach (var group in current
            .GroupBy(candidate => new RecoverySourceIdentity(candidate.SourcePath, candidate.SourceSize, candidate.SourceSha256))
            .OrderBy(group => group.Key.Path, StringComparer.Ordinal)
            .ThenBy(group => group.Key.Size)
            .ThenBy(group => group.Key.Sha256, StringComparer.Ordinal))
        {
            var ordered = group.OrderByDescending(candidate => candidate.CapturedUtc)
                .ThenBy(candidate => candidate.RecoveryDirectory, StringComparer.Ordinal).ToArray();
            for (var index = 0; index < ordered.Length; index++)
            {
                var candidate = ordered[index];
                var reasons = StoryRecoveryRetentionReason.None;
                if (index < keepNewestPerSource) reasons |= StoryRecoveryRetentionReason.NewestForSource;
                if (candidate.CapturedUtc >= reviewBefore) reasons |= StoryRecoveryRetentionReason.WithinMinimumAge;
                if (ordered.Length == 1) reasons |= StoryRecoveryRetentionReason.OnlyRecoveryForSource;
                if (candidate.SourceState != StoryRecoverySourceState.Matching)
                    reasons |= StoryRecoveryRetentionReason.OriginalSourceUnavailable;
                var retain = reasons != StoryRecoveryRetentionReason.None;
                if (!retain) reasons = StoryRecoveryRetentionReason.RedundantOlderMatchingSource;
                items.Add(new StoryRecoveryRetentionItem(candidate.SourcePath, candidate.SourceSize, candidate.SourceSha256,
                    candidate.RecoveryId, candidate.CapturedUtc, candidate.RecoveryDirectory, candidate.PackageSize,
                    candidate.PackageSha256, candidate.SourceState,
                    retain ? StoryRecoveryRetentionDisposition.Retain : StoryRecoveryRetentionDisposition.ReviewForCleanup,
                    reasons));
            }
        }

        var retained = items.Count(item => item.Disposition == StoryRecoveryRetentionDisposition.Retain);
        var review = items.Count - retained;
        var reviewBytes = items.Where(item => item.Disposition == StoryRecoveryRetentionDisposition.ReviewForCleanup)
            .Aggregate(0L, (total, item) => checked(total + item.PackageSize));
        var plan = new StoryRecoveryRetentionPlan(keepNewestPerSource, minimumAge, evaluatedUtc, reviewBefore,
            items.AsReadOnly(), retained, review, reviewBytes);
        RetentionPlans.Add(plan, new RetentionPlanAttestation(current.AsReadOnly()));
        return plan;
    }
}
