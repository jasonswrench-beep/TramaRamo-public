# Standalone release inventory contract

Status: `[~]` implemented in isolated UTF-8 Core/test source; C# compilation, real Windows publish-folder evidence, Authenticode validation and installer behavior are deferred.

`StoryStandaloneRelease.CaptureInventory` accepts one explicit already-published StoryCanvas application directory and a canonical three-component numeric product version. It reads only that directory, requires the exact root `StoryCanvas.exe` entry point, rejects root paths, missing/unreadable entries, links/reparse points, unsafe or case-colliding paths, more than 1,024 files or 2,048 directories, path depth over eight, individual files over 256 MiB and aggregate payload over 1 GiB. It never discovers a build, runs an executable, modifies a payload or invokes a signer/installer.

Every regular file is opened read-only, bounded, SHA-256 hashed and rechecked for exact size/time/path ownership. Detached evidence is ordinal and contains canonical relative path, size and uppercase SHA-256 plus exact product/version/entry point, totals and a deterministic aggregate digest over length-prefixed UTF-8 path bytes, little-endian size and raw file hash. A process attestation allows later code to reacquire and compare the complete current payload; reconstructed evidence and any changed file reject.

The focused disposable source fixture covers deterministic nested evidence, exact entrypoint hash, current revalidation, version/root/missing-entry/case-collision rejection, forged inventory, changed payload, source purity and platform-supported symbolic-link rejection. It cleans only its owned temporary directory after all checks pass.

This is a prerequisite, not an installer. It does not decide framework-dependent versus self-contained deployment, runtime prerequisites, install scope, Start menu/file associations, stable upgrade/product identities, uninstall/update policy, rollback, per-user data retention, publisher identity, certificate/signature/timestamp trust or release acceptance. Those remain separate Windows-tested contracts; the tested app and reports are not changed or repackaged by this increment.
