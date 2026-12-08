# Recovery quarantine restore contract

Status: `[~]` implemented in isolated UTF-8 Core/test source; Windows compilation and filesystem failure injection are deferred.

## Catalog and restore boundary

- `ScanRecoveryTrash` accepts only an existing real app-owned `StoryCanvas/RecoveryTrash` directory beside an existing `StoryCanvas/Recovery` directory. It bounds discovery at 1,024 entries and does not write.
- Each admitted directory must be a strict valid recovery snapshot whose directory name exactly equals the stored recovery GUID. Exact metadata/package/source identities, sizes, SHA-256 values, capture time and current source state are returned as detached evidence. Invalid entries become bounded diagnostics.
- A restore plan accepts only the exact current entry object produced by that catalog. It rereads the snapshot, rechecks metadata and package evidence, requires a fresh `StoryCanvas/Recovery/<recovery-guid>` destination and writes nothing.
- The restore transaction rereads again, atomically moves the single selected directory, rereads it at the destination and verifies exact metadata/package evidence. Failure attempts to move only that directory back to RecoveryTrash.
- Successful restore returns exact old/new paths, identity, size and SHA-256. It does not delete data, remove an empty RecoveryTrash root, open/modify a project, change Undo history, or publish/upload anything.

## Source-only coverage

The disposable PackageHistory fixture quarantines one proven redundant older matching-source snapshot, catalogs exact restart-safe RecoveryTrash evidence, rejects reconstructed/forged plans, proves no-write planning, restores the selected directory, verifies exact metadata/package hashes and recovery/trash counts, then rejects repeat use while preserving the restored evidence. C# and Windows rename/reparse/sharing/permission/failure behavior remain deferred because this runtime has no .NET/Windows toolchain.
