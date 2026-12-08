# Crash-session marker lifecycle — UNTESTED SOURCE

`WriteCrashSessionMarker()` accepts only the exact process-attested plan created by the same project. It rereads the app-owned non-reparse root, fresh final target and exact original source identity, writes the attested closed-schema bytes to one unique owned staging file, flushes to disk, verifies exact size/SHA-256, rereads all safety evidence and atomically renames without overwrite. A plan is single-use; failure cleans only its staging file.

`CompleteCleanShutdown()` removes a marker only when the caller explicitly authorizes clean shutdown, supplies bounded UTC at or after session start, and passes the exact write result retained by this process. It rereads the source and exact non-reparse marker bytes/size/SHA-256 before deleting only `active-session.json`. Changed, forged, foreign or reused evidence rejects and leaves the marker for review.

Neither method scans for markers, infers a crash, prompts/restores/opens a course, replaces an active project, deletes recovery snapshots or applies retention cleanup. Startup discovery remains a later explicit read-only contract.

The focused disposable PackageHistory source fixture covers forged/single-use plan rejection, atomic no-BOM exact bytes, closed JSON evidence, staging cleanup, unauthorized/forged/changed removal rejection, exact clean removal, repeat rejection and unchanged project/source history. C# compilation and Windows sharing/rename/delete failure injection remain pending.
