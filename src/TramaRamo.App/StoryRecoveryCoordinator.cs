using System.IO;
using TramaRamo.Core;

namespace TramaRamo.App;

public enum StoryRecoveryCoordinatorOutcome
{
    Disabled,
    NoProject,
    Deferred,
    Succeeded,
    Failed
}

public sealed record StoryRecoveryCoordinatorStatus(
    StoryRecoveryCoordinatorOutcome Outcome,
    StoryRecoveryScheduleDecision? Decision,
    StoryRecoverySnapshotWriteResult? WriteResult,
    DateTimeOffset? LastSuccessfulSnapshotUtc,
    DateTimeOffset? LastFailedAttemptUtc,
    string? ErrorMessage);

public sealed class StoryRecoveryCoordinator
{
    private readonly Func<StoryProject?> _currentProject;
    private readonly Func<DateTimeOffset> _utcNow;
    private readonly Func<Guid> _newRecoveryId;
    private readonly string _recoveryRoot;
    private readonly TimeSpan _snapshotInterval;
    private readonly TimeSpan _retryBackoff;
    private readonly object _stateGate = new();
    private DateTimeOffset? _lastSuccess;
    private DateTimeOffset? _lastFailure;
    private int _enabled;
    private int _writeInFlight;

    public bool IsEnabled => Volatile.Read(ref _enabled) != 0;
    public bool IsWriteInFlight => Volatile.Read(ref _writeInFlight) != 0;

    public StoryRecoveryCoordinator(Func<StoryProject?> currentProject, string recoveryRoot,
        TimeSpan snapshotInterval, TimeSpan retryBackoff,
        Func<DateTimeOffset>? utcNow = null, Func<Guid>? newRecoveryId = null)
    {
        ArgumentNullException.ThrowIfNull(currentProject);
        ArgumentException.ThrowIfNullOrWhiteSpace(recoveryRoot);
        if (snapshotInterval < TimeSpan.FromMinutes(1) || snapshotInterval > TimeSpan.FromHours(1))
            throw new ArgumentOutOfRangeException(nameof(snapshotInterval));
        if (retryBackoff < TimeSpan.FromSeconds(10) || retryBackoff > snapshotInterval)
            throw new ArgumentOutOfRangeException(nameof(retryBackoff));
        _currentProject = currentProject; _recoveryRoot = Path.GetFullPath(recoveryRoot);
        _snapshotInterval = snapshotInterval; _retryBackoff = retryBackoff;
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow); _newRecoveryId = newRecoveryId ?? Guid.NewGuid;
    }

    public void Enable() => Interlocked.Exchange(ref _enabled, 1);
    public void Disable() => Interlocked.Exchange(ref _enabled, 0);

    public async Task<StoryRecoveryCoordinatorStatus> TickAsync(CancellationToken cancellationToken = default)
    {
        var (lastSuccess, lastFailure) = GetAttemptState();
        if (!IsEnabled) return new(StoryRecoveryCoordinatorOutcome.Disabled, null, null, lastSuccess, lastFailure, null);
        var project = _currentProject();
        if (project == null) return new(StoryRecoveryCoordinatorOutcome.NoProject, null, null, lastSuccess, lastFailure, null);
        var evaluatedUtc = _utcNow(); var recoveryId = _newRecoveryId();
        if (Interlocked.CompareExchange(ref _writeInFlight, 1, 0) != 0)
        {
            var busy = project.EvaluateRecoverySnapshotSchedule(new StoryRecoveryScheduleRequest(
                ReferenceEquals(project, _currentProject()), true, _snapshotInterval, _retryBackoff,
                evaluatedUtc, lastSuccess, lastFailure, recoveryId));
            return new(StoryRecoveryCoordinatorOutcome.Deferred, busy, null, lastSuccess, lastFailure, null);
        }
        StoryRecoveryScheduleDecision? decision = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            decision = project.EvaluateRecoverySnapshotSchedule(new StoryRecoveryScheduleRequest(
                ReferenceEquals(project, _currentProject()), false, _snapshotInterval, _retryBackoff,
                evaluatedUtc, lastSuccess, lastFailure, recoveryId));
            if (!decision.ShouldSnapshot)
                return new(StoryRecoveryCoordinatorOutcome.Deferred, decision, null, lastSuccess, lastFailure, null);
            var plan = project.CreateRecoverySnapshotPlan(_recoveryRoot, decision.RecoveryId, decision.CapturedUtc);
            if (!ReferenceEquals(project, _currentProject()))
            {
                decision = project.EvaluateRecoverySnapshotSchedule(new StoryRecoveryScheduleRequest(
                    false, false, _snapshotInterval, _retryBackoff, evaluatedUtc, lastSuccess, lastFailure, recoveryId));
                return new(StoryRecoveryCoordinatorOutcome.Deferred, decision, null, lastSuccess, lastFailure, null);
            }
            var written = await Task.Run(() => project.WriteRecoverySnapshot(plan), cancellationToken);
            lock (_stateGate) { _lastSuccess = evaluatedUtc; _lastFailure = null; }
            return new(StoryRecoveryCoordinatorOutcome.Succeeded, decision, written, evaluatedUtc, null, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            lock (_stateGate) _lastFailure = evaluatedUtc;
            return new(StoryRecoveryCoordinatorOutcome.Failed, decision, null, lastSuccess, evaluatedUtc, error.Message);
        }
        finally { Interlocked.Exchange(ref _writeInFlight, 0); }
    }

    private (DateTimeOffset? Success, DateTimeOffset? Failure) GetAttemptState()
    {
        lock (_stateGate) return (_lastSuccess, _lastFailure);
    }
}
