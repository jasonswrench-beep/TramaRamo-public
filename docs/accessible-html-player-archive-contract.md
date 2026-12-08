# Portable accessible-player archive contract

Status: `[~]` implemented in isolated UTF-8 Core/editor/test source; C# compilation, Windows filesystem/failure tests and real browser/assistive-technology validation are deferred.

The writer accepts one path only after the standalone interactive-folder verifier succeeds. It copies the verifier's exact ordinal file inventory into a fresh local `.zip`: no compression, fixed 1980-01-01 timestamp, zero external attributes, exact member names/bytes/sizes/SHA-256 and no directory entries. Work occurs in one unpredictable sibling staging file using `CreateNew`, disk flush and complete staged reopen verification. The source folder is independently reverified immediately before an atomic no-overwrite rename. Failure removes only the writer-owned staging file.

The independent preflight accepts no plan, writer result or in-memory attestation. It requires a bounded regular non-reparse `.zip`, safe ordinal noncolliding member paths, canonical timestamps/attributes/no-compression and aggregate bounds. It extracts only those members beneath a unique owned temporary directory with disk flush, runs the full standalone player-folder verifier, compares exact entry/file evidence, rechecks the unchanged archive, and always removes the temporary directory. It never repairs, rewrites, launches, uploads or publishes the archive.

The accessible HTML workflow exposes portable ZIP creation as a separate default-off option and automatically keeps the required verified player-folder option enabled. Existing `<base>-player.zip` targets reject. Success reports but does not open the archive; written-but-unverified output is identified and never launched or published.

Focused PackageHistory source covers exact result/archive/preflight evidence, verified title/slide/runtime retention, source purity and existing-target rejection. The routed WPF source requests, independently preflights and cleans the owned disposable archive alongside its static/player/SCORM fixtures while preserving the original `.story` bytes and project history.
