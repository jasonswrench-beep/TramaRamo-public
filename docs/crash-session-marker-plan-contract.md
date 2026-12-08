# Crash-session marker plan — UNTESTED SOURCE

`StoryProject.CreateCrashSessionMarkerPlan()` is a pure plan for one exact open project. The caller supplies a nonempty session GUID and bounded UTC start time plus an existing non-reparse app-owned `StoryCanvas/Session` root. The only target is a fresh `active-session.json`; an existing file or directory rejects so an earlier marker cannot be hidden or replaced.

The planner rereads the original source file and requires its SHA-256 to match the bytes opened by this `StoryProject`. It returns exact session/root/marker paths, original source path/size/SHA-256 and deterministic strict UTF-8 marker size/SHA-256 evidence under the closed `storycanvas-session-v1` schema. The marker payload is process-attested for the later writer.

Planning creates, writes, removes, scans and interprets no marker. It does not start at application startup, change package/Undo state, snapshot dirty edits, restore a project, prompt the user or run retention cleanup. Recovery snapshots remain the independent edit-preservation mechanism; the marker only supplies evidence that a session did not complete its later clean-shutdown lifecycle.

The focused PackageHistory source fixture verifies exact evidence, no output, wrong root/identity/time/collision/external-source-change rejection and package/history purity. C# compilation and Windows path/reparse behavior remain pending.
