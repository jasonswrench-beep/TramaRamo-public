# Atomic recovery snapshot writer — UNTESTED SOURCE

`StoryProject.WriteRecoverySnapshot()` accepts only the exact plan instance attested by the same open project. Before work and again before commit, it requires the exact private project snapshot, dirty state, original source path/size/SHA-256, ordered changed-part evidence and fresh final snapshot directory. Forged record copies, changed/undone projects, externally changed sources and appearing destinations reject.

The writer creates one uniquely owned sibling staging directory below the verified `StoryCanvas/Recovery` root. It uses the existing preserving ZIP transaction directly, not `SaveCopy`, to create `recovery.story` from current lexical edits, full-part overrides, additions and removals. It then verifies exact current ZIP inventory and every changed/removed part's planned size/hash, and independently opens the staged project through `StoryProject.Open()`.

`recovery.json` is deterministic UTF-8 without a byte-order mark. It records schema `storycanvas-recovery-v1`, recovery identity/time, source path/size/hash, snapshot hash, recovery package filename/size/hash and ordered change evidence. Both files are flushed inside the staging directory. After a final source/snapshot/evidence/target recheck, one `Directory.Move` promotes the complete directory, so readers cannot observe only one member of the pair. Failure removes only the uniquely owned staging directory on a best-effort basis.

The opened source is never overwritten or changed. Recovery writing does not update the saved snapshot, clear dirty state, add/remove Undo/Redo, change package models, create a user Save Copy, start timers, scan startup locations, enforce retention, restore a file, show UI or send data anywhere.

The focused disposable PackageHistory fixture covers forged/stale/collision/source-change rejection, no partial stale output, exact final path/size/hash evidence, independent recovery reopen with the edit, metadata schema/hash/no-BOM evidence, unchanged original source/current package/dirty/Undo state, staging cleanup and exact Undo restoration. C# and Windows failure injection remain pending.
