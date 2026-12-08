# Explicit prior-session review dialog — UNTESTED SOURCE

The toolbar **Session…** command is the only route. Activation reads the configured app-owned marker through the strict read-only reader; nothing runs at startup. The accessible dialog states only that a prior-session marker remains and explicitly says this does not prove the application stopped unexpectedly.

The dialog shows the recorded Matching/Changed/Missing source warning, session UTC/identity, marker path/size/SHA-256 and original source path/state/size/SHA-256. Its only actions are **Close** and **Review recoverable copies**. The latter invokes the already explicit recovery-review route; it does not select, restore or open anything by itself.

Review never removes or repairs the marker, changes/replaces the active project, starts timers, enables automatic snapshots, scans at startup or performs retention cleanup. The routed WPF source fixture verifies accessible naming, neutral language, exact evidence, explicit review routing and unchanged marker/current project. C# compilation and actual keyboard/screen-reader/minimum-width inspection remain pending.
