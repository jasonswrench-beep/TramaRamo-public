# Recovery restore-copy plan — UNTESTED SOURCE

`StoryRecoveryCatalog.CreateRestorePlan()` accepts only the exact candidate object returned by this process's read-only catalog. Catalog creation now attests each candidate with its recovery root and metadata SHA-256. Restore planning rereads the candidate directory through the full catalog validator, requires identical package/metadata/source-state/change evidence, and rejects forged record copies or candidates changed since the scan.

The destination must be a new `.story` path in an existing non-reparse directory. It must be distinct from the recorded original source and recovery package, outside the entire `StoryCanvas/Recovery` tree, and absent as both file and directory. The detached plan retains only recovery identity/directory/package size/hash, original source path/state and normalized destination.

Planning does not copy or open the recovery in editor UI, write a temporary or destination file, overwrite the source, alter recovery metadata, delete/expire a snapshot, change an open project, or add a timer/startup prompt. A later writer must revalidate the exact attested plan and candidate immediately before and after copying, use a new owned staging file in the destination directory, verify exact bytes and independent reopen, and atomically rename without overwriting.

The focused disposable PackageHistory fixture covers a current Matching candidate, normalized detached evidence, forged-candidate rejection, original/recovery-tree/existing destination rejection, changed recovery bytes and no destination output. C# and Windows path/reparse cases remain pending.
