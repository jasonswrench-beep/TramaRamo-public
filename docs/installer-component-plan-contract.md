# Installer component identity plan contract

Status: **SOURCE ONLY / UNTESTED** until the continuation compiles and the focused release-inventory cases pass on Windows.

## Purpose

`StoryStandaloneRelease.CreateInstallerComponentPlan` closes the exact current framework-dependent release inventory into a pure one-file-per-component MSI identity plan. It runs only after current payload security, managed dependency and permanent installer-policy gates pass.

The caller must supply explicit nonempty, distinct ProductCode and PackageCode GUIDs that are also distinct from the permanent installer-family UpgradeCode `e6d17f93-2b57-4426-943d-3bb7775fdf60`. The plan retains the conservative per-user `LocalAppDataFolder/Programs/StoryCanvas` policy, Start-menu-only shortcut choice, no `.story` association takeover and preserved app-owned user data.

For every exact ordinal payload file, the plan derives:

- a WiX/MSI-safe `cmp_` identifier from the first 128 bits of SHA-256 over a versioned domain separator plus exact relative path;
- a stable per-path component GUID from the other 128 digest bits;
- exact relative path, size and SHA-256 evidence; and
- one and only one application-entrypoint component.

Component IDs and GUIDs are collision-checked case-insensitively/structurally across the complete plan. They remain stable when only the caller's fresh ProductCode/PackageCode changes. The complete plan is process-attested and rechecks the current payload; reconstruction or changed payload/policy rejects.

`StoryStandaloneRelease.RenderInstallerComponentManifest` renders only an exact current attested plan into deterministic strict no-BOM JSON. Its fixed status is `planning-only-not-wix-or-msi`; it retains product/version/family/build GUIDs, scope/install tokens, payload hash, entrypoint ownership, all conservative policy Booleans and every ordinal component ID/GUID/path/size/hash. It returns byte-count/SHA-256 evidence in memory and writes nothing. A reconstructed or edited manifest rejects.

`StoryStandaloneRelease.InspectInstallerComponentManifestFile` independently reopens a standalone abstract manifest without process attestation. It requires exact closed property sets, planning-only status, canonical product version/GUIDs/hashes, the permanent UpgradeCode, distinct build GUIDs, exact safe per-user tokens/policy, 5–512 unique collision-free component IDs/GUIDs/paths in ordinal order and exactly one matching entrypoint owner. It returns detached file size/SHA and component evidence and still makes no WiX/MSI validity claim.

## Non-actions and limitations

This is an identity/input plan and abstract review manifest only. It does not create WiX source, an MSI database or a bootstrapper; assign directory/feature/registry/shortcut rows; sign anything; or install, repair, update, roll back or uninstall TramaRamo. ProductCode/PackageCode freshness across historical shipped releases remains a release-process responsibility. Actual MSI component rules, ICE validation and Windows behavior remain required.

## Focused source cases

The focused release-inventory source covers complete exact-file closure, stable unique component IDs/GUIDs across fresh product/package identities, exact entrypoint ownership, retained safe installer policy, current-plan reverification, forged-policy rejection and empty/duplicate/UpgradeCode-reuse rejection. It also checks deterministic manifest bytes/hash, explicit planning status, independent detached reopen, exact identities/components and forged promoted-status rejection. These cases are authored but uncompiled in the current environment.
