# Manual recovery-selection controller — UNTESTED SOURCE

`StoryRecoveryCatalog.CreateSelectionSession()` accepts only an explicitly supplied catalog result with at most 1,024 candidates and diagnostics. It requires every candidate to retain its process attestation, unique recovery directory/identity and full current metadata/package/source-state evidence. Public selection rows are detached and ordered newest first; each exposes recovery identity, capture UTC, original source path/size/SHA-256/state and recovery directory/package size/SHA-256. Diagnostics are copied for manual display.

The caller must choose one exact recovery identity and a new `.story` destination. `StoryRecoverySelectionSession.CreateRestorePlan()` delegates destination and current-evidence checks to the existing attested restore planner. `RestoreCopy()` accepts only the exact plan created by that same session and delegates the actual atomic no-overwrite copy to the existing restore writer. Forged, foreign, stale, unknown or reused plans reject.

Nothing scans automatically, prompts at startup, auto-selects a candidate, auto-opens a restored course, changes an open editor project, overwrites the original, or deletes/moves/expires recovery data. There is no retention cleanup or external publication. An accessible manual dialog and route remain a separate WPF increment after this controller compiles.

The focused disposable PackageHistory fixture verifies detached evidence, exact single selection, fresh destination planning, foreign/forged/stale rejection, independently reopenable output, unchanged original/recovery bytes, staging cleanup and repeat-write rejection. C# compilation and Windows filesystem/dialog behavior remain pending.
