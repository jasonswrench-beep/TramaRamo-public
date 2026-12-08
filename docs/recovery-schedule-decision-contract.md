# Recovery snapshot scheduling decision — UNTESTED SOURCE

`StoryProject.EvaluateRecoverySnapshotSchedule()` is a pure decision over caller-supplied activity. The request states whether this exact instance is still the current project, whether one recovery write is already in flight, a snapshot interval from one minute through one hour, retry backoff from ten seconds through that interval, bounded UTC evaluation/prior-attempt times and a non-empty deterministic recovery identity supplied by the caller.

The decision first excludes a non-current project, a clean project and concurrent write. For a dirty current project with no in-flight write, the next eligible time is the later of the last-success interval and a retry backoff for a failure newer than the last success. It returns Ready, IntervalPending or RetryPending plus the exact next time, caller recovery identity/capture UTC, project source path and current pending-change count. A failure older than the last success does not delay the next interval.

Evaluation starts no timer, creates no snapshot plan or identity, writes/scans/renames/deletes no file, changes no package/history state and performs no retention or startup work. The later coordinator must supply time/identity, prove the same project is still current, enforce one in-flight write and pass a Ready decision into the existing snapshot plan/writer contract.

The focused PackageHistory source fixture covers clean/dirty/current/in-flight, first-ready, interval, current/obsolete failure backoff, request bounds and exact package/history purity. C# compilation and application timer behavior remain pending.
