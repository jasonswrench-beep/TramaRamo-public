# Read-only recovery catalog — UNTESTED SOURCE

`StoryRecoveryCatalog.Scan()` reads only immediate entries below an existing non-reparse `StoryCanvas/Recovery` root. The root is capped at 1,024 entries and every valid candidate must be a real immediate directory containing exactly `recovery.json` and `recovery.story`, with no links, nested directories or extra files. Entries are processed in ordinal directory-name order.

Metadata is capped at 4 MiB, must be strict UTF-8 without a byte-order mark, strict JSON with bounded depth, and match the exact `storycanvas-recovery-v1` schema. Recovery identity/time, absolute source path, source size/hash, canonical snapshot hash, package filename/size/hash and ordered Added/Modified/Removed evidence are fully revalidated. Package bytes must match metadata, changed parts must match ZIP member size/hash, removed parts must remain absent, duplicate ZIP members reject, and `StoryProject.Open()` must independently reopen the recovery course.

For each otherwise valid candidate, the original source is classified without modification as Matching, Changed or Missing using its recorded absolute path, size and SHA-256. A changed or missing source does not invalidate the recoverable copy. Valid candidates and per-directory diagnostics are detached read-only records; malformed entries do not suppress other valid candidates.

Scanning never writes, renames, deletes, expires, repairs or restores any file. It does not open a candidate in editor UI, alter an open project, create a timer, run at startup, enforce retention or send data. A later recovery-selection workflow must preserve the source and save any restored copy to a new caller-chosen destination.

The focused disposable PackageHistory fixture catalogs independently written Matching, Missing and Changed candidates plus one corrupted package diagnostic, then proves the valid recovery bytes remained unchanged. C# and Windows filesystem/reparse failure cases remain pending.
