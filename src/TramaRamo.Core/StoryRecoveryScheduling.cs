namespace TramaRamo.Core;

public enum StoryRecoveryScheduleReason
{
    Ready,
    ProjectNotCurrent,
    ProjectClean,
    WriteInFlight,
    IntervalPending,
    RetryPending
}

public sealed record StoryRecoveryScheduleRequest(
    bool IsCurrentProject,
    bool IsWriteInFlight,
    TimeSpan SnapshotInterval,
    TimeSpan RetryBackoff,
    DateTimeOffset EvaluatedUtc,
    DateTimeOffset? LastSuccessfulSnapshotUtc,
    DateTimeOffset? LastFailedAttemptUtc,
    Guid RecoveryId);

public sealed record StoryRecoveryScheduleDecision(
    StoryRecoveryScheduleReason Reason,
    DateTimeOffset? NextEligibleUtc,
    Guid RecoveryId,
    DateTimeOffset CapturedUtc,
    string SourcePath,
    int PendingChanges)
{
    public bool ShouldSnapshot => Reason == StoryRecoveryScheduleReason.Ready;
}

public sealed partial class StoryProject
{
    public StoryRecoveryScheduleDecision EvaluateRecoverySnapshotSchedule(StoryRecoveryScheduleRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.SnapshotInterval < TimeSpan.FromMinutes(1) || request.SnapshotInterval > TimeSpan.FromHours(1))
            throw new ArgumentOutOfRangeException(nameof(request), "Recovery snapshot interval must be between one minute and one hour.");
        if (request.RetryBackoff < TimeSpan.FromSeconds(10) || request.RetryBackoff > request.SnapshotInterval)
            throw new ArgumentOutOfRangeException(nameof(request), "Recovery retry backoff must be between ten seconds and the snapshot interval.");
        RequireScheduleUtc(request.EvaluatedUtc, nameof(request.EvaluatedUtc));
        if (request.LastSuccessfulSnapshotUtc is { } success)
        {
            RequireScheduleUtc(success, nameof(request.LastSuccessfulSnapshotUtc));
            if (success > request.EvaluatedUtc) throw new ArgumentOutOfRangeException(nameof(request), "Last successful snapshot cannot be in the future.");
        }
        if (request.LastFailedAttemptUtc is { } failure)
        {
            RequireScheduleUtc(failure, nameof(request.LastFailedAttemptUtc));
            if (failure > request.EvaluatedUtc) throw new ArgumentOutOfRangeException(nameof(request), "Last failed attempt cannot be in the future.");
        }
        if (request.RecoveryId == Guid.Empty)
            throw new ArgumentException("The caller must supply a non-empty deterministic recovery identity.", nameof(request));

        StoryRecoveryScheduleDecision Decision(StoryRecoveryScheduleReason reason, DateTimeOffset? next = null) =>
            new(reason, next, request.RecoveryId, request.EvaluatedUtc, FilePath, PendingChanges);
        if (!request.IsCurrentProject) return Decision(StoryRecoveryScheduleReason.ProjectNotCurrent);
        if (!IsDirty) return Decision(StoryRecoveryScheduleReason.ProjectClean);
        if (request.IsWriteInFlight) return Decision(StoryRecoveryScheduleReason.WriteInFlight);

        var intervalDue = request.LastSuccessfulSnapshotUtc?.Add(request.SnapshotInterval) ?? request.EvaluatedUtc;
        var failureIsCurrent = request.LastFailedAttemptUtc is { } lastFailure
            && (request.LastSuccessfulSnapshotUtc is not { } lastSuccess || lastFailure > lastSuccess);
        var retryDue = failureIsCurrent ? request.LastFailedAttemptUtc!.Value.Add(request.RetryBackoff) : DateTimeOffset.MinValue;
        var next = intervalDue >= retryDue ? intervalDue : retryDue;
        if (request.EvaluatedUtc >= next) return Decision(StoryRecoveryScheduleReason.Ready, request.EvaluatedUtc);
        return retryDue >= intervalDue
            ? Decision(StoryRecoveryScheduleReason.RetryPending, next)
            : Decision(StoryRecoveryScheduleReason.IntervalPending, next);
    }

    private static void RequireScheduleUtc(DateTimeOffset value, string parameter)
    {
        if (value.Offset != TimeSpan.Zero || value.Year is < 2000 or > 2100)
            throw new ArgumentOutOfRangeException(parameter, "Recovery scheduling timestamps must be bounded UTC.");
    }
}
