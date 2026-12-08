# Recovery retention quarantine — UNTESTED SOURCE

Retention plans are now attested to their exact current catalog candidates. `CreateQuarantinePlan()` accepts one original item from that plan only when it is explicitly classified `ReviewForCleanup`, has the sole reason `RedundantOlderMatchingSource`, and its original source still matches. Retained, recent, newest, unique, changed-source, missing-source, forged and stale items reject.

The only destination is the app-owned `StoryCanvas/RecoveryTrash` sibling of the exact `StoryCanvas/Recovery` root. The destination leaf is the recovery GUID and must be fresh. Planning writes nothing. `Quarantine()` rereads the source metadata/package and attestation, creates the trash root only when needed, performs one same-volume directory move, rereads the moved evidence and verifies exact metadata/package identity. Failure attempts to move the directory back and removes only an empty trash root created by that call.

This is a recoverable quarantine, not permanent deletion. It never deletes a recovery snapshot, original `.story` source or project data; never changes the open project, dirty state or Undo history; and never uploads/publishes anything. A later accessible UI must require an explicit item selection and explain the destination. Permanent deletion remains unimplemented and requires a separately reviewed irreversible workflow.

Focused PackageHistory source covers exact selection/provenance, retain/forged rejection, no-write planning, atomic move, byte/hash retention, catalog removal, repeat rejection and retained quarantined evidence. C# compilation, Windows same-volume/race/sharing/permission failure injection and UI remain deferred.
