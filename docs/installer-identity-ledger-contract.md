# Installer identity history ledger contract

Status: `[~]` implemented in isolated UTF-8 Core/test source; C# compilation and release-owner ledger provenance remain deferred.

`StoryStandaloneRelease.InspectInstallerIdentityLedger` consumes an already-attested exact installer component plan plus one explicit external strict-UTF8 planning-history JSON file. It requires the permanent StoryCanvas UpgradeCode, canonical strictly increasing MSI-compatible versions, globally unique ProductCode and PackageCode values that never cross roles or reuse the family code, and exact payload/component-manifest SHA-256 records for every previous installer family member. The proposed version must be newer than every ledger entry, and both proposed build identities must be fresh across both historical roles.

The ledger is bounded to 1 MiB and 256 releases, rejects links, duplicate properties, trailing commas, unknown fields, noncanonical hashes/GUIDs/versions, changed files, downgrade/equal-version proposals and any identity reuse. Evidence retains the ledger path/size/hash, permanent family identity, highest prior version and exact proposed identities. Process-attested reverification rereads both the ledger and current component plan.

This is planning evidence, not an installer or an authoritative release registry by itself. Core never creates, updates or repairs the ledger, generates GUIDs, writes WiX/MSI bytes, signs, installs, upgrades or uninstalls software. Before installer authoring, the release owner must establish the ledger's complete historical provenance and retain its exact reviewed hash with the final report.
