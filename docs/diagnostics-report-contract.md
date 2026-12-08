# Detached diagnostics report — UNTESTED SOURCE

`StoryProject.CreateDiagnosticsReport()` accepts one explicitly supplied current recovery catalog, exact retention plan, optional current prior-session evidence and bounded caller UTC. It revalidates catalog candidates, recomputes and compares the entire retention plan, and rereads optional marker evidence before reporting.

The detached report contains exact source path/size/SHA-256 and opened-byte match, project version/counts/dirty/history state, recovery candidate/diagnostic/source-state counts and package bytes, retention counts/review bytes, optional prior-session evidence, explicit package/recovery/marker limits and bounded notices. A deterministic SHA-256 covers the canonical report evidence. Notices distinguish information from warnings and never authorize repair or deletion.

Reporting discovers no root and writes/exports nothing. It does not repair, delete, restore/open, replace a project, change package/history, start timers or publish externally. A later explicit viewer/export route may render only this detached evidence.

The focused PackageHistory source fixture verifies exact project/recovery/retention/prior-session evidence, limits/notices, deterministic hash, forged retention and stale marker rejection, and byte-for-byte source/marker/package-history purity. C# compilation and larger-corpus reporting remain pending.
