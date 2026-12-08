# Persistent recovery preference store — UNTESTED SOURCE

`StoryRecoveryPreferenceStore` owns one bounded `recovery-preferences.json` beneath an explicitly supplied application-data directory whose leaf is exactly `StoryCanvas` and whose existing ancestors are not symbolic links/reparse points.

Missing storage is a valid no-write disabled default. Reading requires one regular 1–4096 byte, no-BOM strict UTF-8, strict closed JSON object with schema `storycanvas-recovery-preferences-v1`, `rememberChoice` and `automaticSnapshots`. Automatic snapshots cannot be true unless the user explicitly chose to remember the setting. Invalid or unreadable stored content fails closed to both booleans false and returns a diagnostic without rewriting or deleting the file.

Writing forces automatic snapshots false when remembering is false, uses deterministic no-BOM JSON, an owned sibling staging file, disk flush and atomic replace of only the app-owned preference file, then reads the committed value back. Failure cleans only owned staging and an empty directory created by that attempt. It never reads or writes a `.story` file, recovery snapshot, project/history, external service or course publication.

Focused PackageHistory source covers missing/no-write defaults, enabled and disabled round trips, exact size/hash/UTF-8, forced-off semantics, corrupt fail-closed behavior, unsafe directory rejection and staging cleanup. The editor still uses its existing session-only checkbox in this checkpoint; a separate accessible remember-choice route and startup application remain required. C# and Windows filesystem tests remain deferred.
