using System.Security.Cryptography;
using System.Text.Json;

namespace TramaRamo.Core;

public enum StoryDiagnosticSeverity { Information, Warning }

public sealed record StoryDiagnosticNotice(string Code, StoryDiagnosticSeverity Severity, string Message);
public sealed record StoryDiagnosticsLimits(long MaximumPackageParts, long MaximumExpandedPackageBytes,
    long MaximumRecoveryEntries, long MaximumRecoveryMetadataBytes, long MaximumRecoveryChangedBytes,
    long MaximumPriorSessionMarkerBytes);
public sealed record StoryProjectDiagnosticEvidence(string SourcePath, long SourceSize, string SourceSha256,
    bool SourceMatchesOpenedBytes, string AppVersion, int EntryCount, int SceneCount, int SlideCount,
    int VariableCount, int MediaCount, bool IsDirty, int PendingChanges, bool CanUndo, bool CanRedo);
public sealed record StoryRecoveryDiagnosticEvidence(int CandidateCount, int CatalogDiagnosticCount,
    int MatchingCount, int ChangedCount, int MissingCount, long PackageBytes,
    int RetainedCount, int ReviewCount, long ReviewBytes);
public sealed record StoryDiagnosticsReport(DateTimeOffset GeneratedUtc,
    StoryProjectDiagnosticEvidence Project, StoryRecoveryDiagnosticEvidence Recovery,
    StoryPriorSessionMarkerEvidence? PriorSession, StoryDiagnosticsLimits Limits,
    IReadOnlyList<StoryDiagnosticNotice> Notices, string EvidenceSha256);

internal static class StoryDiagnosticsEvidence
{
    internal static string ComputeSha256(DateTimeOffset generatedUtc,
        StoryProjectDiagnosticEvidence project, StoryRecoveryDiagnosticEvidence recovery,
        StoryPriorSessionMarkerEvidence? priorSession, StoryDiagnosticsLimits limits,
        IReadOnlyList<StoryDiagnosticNotice> notices)
    {
        var canonical = JsonSerializer.SerializeToUtf8Bytes(new
        {
            generatedUtc, project, recovery, priorSession, limits, notices
        });
        return Convert.ToHexString(SHA256.HashData(canonical));
    }
}

public sealed partial class StoryProject
{
    public StoryDiagnosticsReport CreateDiagnosticsReport(StoryRecoveryCatalogResult catalog,
        StoryRecoveryRetentionPlan retention, StoryPriorSessionMarkerEvidence? priorSession,
        DateTimeOffset generatedUtc)
    {
        ArgumentNullException.ThrowIfNull(catalog); ArgumentNullException.ThrowIfNull(retention);
        if (generatedUtc.Offset != TimeSpan.Zero || generatedUtc.Year is < 2000 or > 2100)
            throw new ArgumentOutOfRangeException(nameof(generatedUtc), "Use a bounded UTC diagnostics timestamp.");
        _ = StoryRecoveryCatalog.CreateSelectionSession(catalog);
        var currentRetention = StoryRecoveryCatalog.CreateRetentionPlan(catalog, retention.KeepNewestPerSource,
            retention.MinimumAge, retention.EvaluatedUtc);
        if (retention.KeepNewestPerSource != currentRetention.KeepNewestPerSource
            || retention.MinimumAge != currentRetention.MinimumAge || retention.EvaluatedUtc != currentRetention.EvaluatedUtc
            || retention.ReviewBeforeUtc != currentRetention.ReviewBeforeUtc || retention.RetainedCount != currentRetention.RetainedCount
            || retention.ReviewCount != currentRetention.ReviewCount || retention.ReviewBytes != currentRetention.ReviewBytes
            || !retention.Items.SequenceEqual(currentRetention.Items))
            throw new InvalidOperationException("The retention evidence changed; create a current plan before reporting.");
        if (priorSession != null)
        {
            var currentPrior = StoryPriorSessionMarkerReader.Read(Path.GetDirectoryName(priorSession.MarkerPath)!);
            if (priorSession != currentPrior)
                throw new InvalidOperationException("The prior-session evidence changed; read it again before reporting.");
        }

        long sourceSize; string sourceSha;
        using (var source = File.OpenRead(FilePath))
        {
            sourceSize = source.Length; sourceSha = Convert.ToHexString(SHA256.HashData(source));
        }
        var sourceMatches = sourceSha == Convert.ToHexString(_sourceHash);
        var project = new StoryProjectDiagnosticEvidence(FilePath, sourceSize, sourceSha, sourceMatches,
            AppVersion, EntryCount, Scenes.Count, Slides.Count, Variables.Count, Media.Count,
            IsDirty, PendingChanges, CanUndo, CanRedo);
        var recovery = new StoryRecoveryDiagnosticEvidence(catalog.Candidates.Count, catalog.Diagnostics.Count,
            catalog.Candidates.Count(item => item.SourceState == StoryRecoverySourceState.Matching),
            catalog.Candidates.Count(item => item.SourceState == StoryRecoverySourceState.Changed),
            catalog.Candidates.Count(item => item.SourceState == StoryRecoverySourceState.Missing),
            catalog.Candidates.Aggregate(0L, (total, item) => checked(total + item.PackageSize)),
            retention.RetainedCount, retention.ReviewCount, retention.ReviewBytes);
        var limits = new StoryDiagnosticsLimits(30000, 4L * 1024 * 1024 * 1024, 1024,
            4L * 1024 * 1024, 512L * 1024 * 1024, 1024 * 1024);
        var notices = new List<StoryDiagnosticNotice>();
        void Add(string code, StoryDiagnosticSeverity severity, string message)
        {
            if (notices.Count < 2048) notices.Add(new(code, severity, message.Length <= 1000 ? message : message[..1000]));
        }
        if (!sourceMatches) Add("SOURCE_CHANGED", StoryDiagnosticSeverity.Warning,
            "The source file differs from the bytes opened by TramaRamo. Reopen it before saving or recovery work.");
        foreach (var warning in Warnings) Add("PROJECT_NOTICE", StoryDiagnosticSeverity.Information, warning);
        foreach (var diagnostic in catalog.Diagnostics) Add("RECOVERY_INVALID", StoryDiagnosticSeverity.Warning,
            diagnostic.RecoveryDirectory + ": " + diagnostic.Message);
        if (recovery.ChangedCount > 0) Add("RECOVERY_SOURCE_CHANGED", StoryDiagnosticSeverity.Warning,
            recovery.ChangedCount + " recovery candidate(s) refer to a source that has changed.");
        if (recovery.MissingCount > 0) Add("RECOVERY_SOURCE_MISSING", StoryDiagnosticSeverity.Warning,
            recovery.MissingCount + " recovery candidate(s) refer to a missing source.");
        if (recovery.ReviewCount > 0) Add("RECOVERY_REVIEW", StoryDiagnosticSeverity.Information,
            recovery.ReviewCount + " redundant older recovery candidate(s) are proposed for manual review only.");
        if (priorSession != null) Add("PRIOR_SESSION_MARKER", StoryDiagnosticSeverity.Information,
            "A prior-session marker remains with recorded source state " + priorSession.SourceState + ".");
        return new StoryDiagnosticsReport(generatedUtc, project, recovery, priorSession, limits,
            notices.AsReadOnly(), StoryDiagnosticsEvidence.ComputeSha256(generatedUtc, project, recovery,
                priorSession, limits, notices));
    }
}
