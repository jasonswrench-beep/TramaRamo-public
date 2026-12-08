# Recovery quarantine review UI contract

Status: `[~]` implemented in isolated UTF-8 source; Windows compilation, execution, focus/assistive-technology review and filesystem failure injection are deferred.

## Closed route

- **Review old copies…** is an explicit secondary choice inside the existing **Recovery…** workflow. No retention scan or move occurs at application startup, merely because the editor is open, or merely because the ordinary recovery dialog is shown.
- Activation scans only the app-owned `StoryCanvas/Recovery` root and builds one current retention plan with a fixed policy: retain the three newest exact-source copies and every copy less than 30 days old.
- The dialog lists only exact `ReviewForCleanup` items returned by that plan. It begins with no selection and disables the move command until one item is selected.
- The policy, original-source state/size/hash, recovery directory, package size/hash and sole redundant-older reason remain visible before acceptance.
- Acceptance passes the exact selected plan item to the separately attested quarantine transaction. One recovery directory is moved to the app-owned sibling `StoryCanvas/RecoveryTrash/<recovery-guid>` and reread there.
- The completion notice reports the exact destination and package SHA-256 and explicitly states that the copy was not permanently deleted. The active project, source package and editor history are unchanged.

## Exclusions

This increment does not permanently delete a recovery, empty RecoveryTrash, infer that a retained session marker proves a crash, restore from RecoveryTrash, open a recovery automatically, overwrite a project, or publish/upload any course. Quarantine restore is a separate next contract. Permanent cleanup requires a separate explicit policy and validation.

## Source-only coverage

The routed WPF fixture creates four disposable exact-source recovery snapshots, proves that the fixed policy exposes only the oldest redundant copy, verifies accessible names/help and no preselection, selects that one item, and checks its exact package/metadata hashes after the move. It also proves that three retained recoveries remain, exactly one quarantine directory exists, and active/source project bytes and pending history are unchanged. These assertions are authored but uncompiled here because this runtime has no .NET/Windows toolchain.
