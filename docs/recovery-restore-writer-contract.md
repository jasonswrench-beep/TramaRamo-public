# Recovery restore-copy writer — UNTESTED SOURCE

`StoryRecoveryCatalog.WriteRestoreCopy()` accepts only the exact restore plan attested by `CreateRestorePlan()`. Immediately before copying and again before commit, it rereads the full recovery candidate through the catalog validator, compares every candidate and plan field, checks metadata SHA-256, reclassifies original source state and requires the destination/parent/reparse boundary to remain fresh.

The writer creates one uniquely owned dot-prefixed staging file beside the caller's destination. It byte-copies `recovery.story` under read sharing, flushes to disk, verifies exact planned size/SHA-256 and independently opens the staged copy through `StoryProject.Open()`. After the second candidate/destination check, `File.Move(..., overwrite:false)` atomically publishes the new `.story`. Failure removes only the owned staging file on a best-effort basis.

The original source, recovery directory, recovery story and metadata are never overwritten, renamed or deleted. The writer does not alter an open project's saved/dirty/Undo state, auto-open the restored copy in editor UI, remove/expire recovery, add timers/startup prompts or send data externally.

The focused disposable PackageHistory fixture covers forged-plan rejection, exact destination size/hash and independent reopen, unchanged source/recovery bytes, staging cleanup and repeat-write rejection once the destination exists. Windows sharing/rename denial injection remains pending.
