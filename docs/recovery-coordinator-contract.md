# Opt-in recovery coordinator — UNTESTED SOURCE

`StoryRecoveryCoordinator` is disabled by default and has no timer. Its constructor receives the current-project provider, existing recovery root, bounded interval/backoff and injectable UTC/identity providers. `Enable()` is the only opt-in; `Disable()` prevents later ticks without cancelling an already atomic write.

Each explicit `TickAsync()` captures one project reference, reads prior success/failure state and consumes the pure scheduling decision. An interlocked gate permits only one operation. A Ready decision creates the existing attested snapshot plan, rechecks that the same project is still current, and runs the existing atomic-directory writer on a worker task. Success records interval state; a handled plan/write failure records retry state. Deferred, disabled, no-project and failure outcomes carry detached evidence without altering the editor project.

The coordinator creates no timer or recovery identity internally when providers are injected, enables nothing at startup, scans/restores/opens no course, replaces no active project and performs no retention cleanup. A later WPF timer/setting route must remain opt-in and disabled until Windows failure-injection tests pass.

The routed source fixture verifies disabled/no-output behavior, explicit enable/disable, first eligible write, interval deferral, later eligible write, recorded failure/retry backoff, released in-flight gate and unchanged dirty project bytes/history. C# compilation, concurrent tick injection and Windows timer/filesystem behavior remain pending.
