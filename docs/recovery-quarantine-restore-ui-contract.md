# Recovery quarantine restore UI contract

Status: `[~]` implemented in isolated UTF-8 WPF/test source; Windows compilation, actual layout/focus/assistive-technology review and filesystem failure injection are deferred.

## Explicit accessible route

- The existing **Recovery…** dialog exposes a separately named **Review old copies…** choice. Ordinary recovery selection remains unchanged, and invoking **Recovery…** alone does not run retention or RecoveryTrash discovery.
- The retention review begins unselected and exposes a separate **Review RecoveryTrash…** choice. Invoking that choice performs the quarantine scan; it does not select, restore or delete an entry.
- The RecoveryTrash dialog begins with no selection, displays current source state plus complete source/package path, size and SHA-256 evidence, and enables restore only after one verified entry is selected.
- Acceptance creates the separately attested exact restore plan and returns only that selected copy to its fresh `StoryCanvas/Recovery/<recovery-guid>` directory. The completion notice reports destination/hash and explicitly states that no project was opened, overwritten or permanently deleted.
- The existing toolbar width is unchanged; the new actions are inside the recovery dialogs.

## Exclusions and source-only coverage

No course is opened, replaced, modified, uploaded or published. No quarantine entry is permanently deleted and no empty directory is automatically removed. The routed disposable WPF fixture drives both explicit handoffs, proves no preselection and accessible name/help/evidence, verifies exact package/metadata hashes across quarantine and restore, and proves the active project/source/history unchanged. These cases remain uncompiled until Windows/.NET access returns.
