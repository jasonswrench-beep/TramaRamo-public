# Installer identity and policy plan contract

Status: `[~]` implemented in isolated UTF-8 Core/test source; C# compilation, installer authoring and all Windows install/signature behavior are deferred.

`StoryStandaloneRelease.CreateInstallerPolicyPlan` consumes only an exact same-process current release inventory and the strict current runtime/deployment evidence. It enforces Windows Installer's three-part version bounds and binds the payload aggregate SHA-256, exact `TramaRamo.exe`, deployment kind and Windows Desktop runtime version to one pure policy record.

Since round 21 (2026-11-27) the product is TramaRamo: the policy names the product `TramaRamo` and installs per user to `Programs/TramaRamo`. The UpgradeCode below is unchanged, so a TramaRamo install upgrades an earlier StoryCanvas one, and the preserved user-data root stays `LocalAppDataFolder/StoryCanvas` because the app still keeps its data there.

The installer family has one permanent UpgradeCode, `e6d17f93-2b57-4426-943d-3bb7775fdf60`. Future released MSI ProductCode and PackageCode values must be fresh and must never replace that family identity. The closed initial policy is per-user under `LocalAppDataFolder/Programs/StoryCanvas`, creates a Start-menu shortcut only, does not create a desktop shortcut or take over `.story` file associations, does not auto-launch, blocks downgrade, has no silent network updater, and preserves app-owned user data under `LocalAppDataFolder/StoryCanvas` during uninstall. Framework-dependent payloads explicitly require a separate prerequisite bootstrapper decision; the plan never downloads a runtime.

Only the exact process-attested policy can be reverified; reconstruction, changed fields or a changed payload reject. The focused disposable source fixture covers the stable family identity, exact payload/runtime binding, safe defaults, current verification, reconstructed-policy rejection, payload change and Windows Installer version bounds.

This is policy, not an installer. No MSI/bundle, ProductCode, PackageCode, component GUID, shortcut, registry key, service, scheduled task, runtime bootstrapper, update feed, certificate signature or timestamp is produced. Architecture/RID and complete dependency closure, prerequisite detection/offline UX, install/repair/uninstall/update/rollback testing, user-data retention evidence, downgrade/same-version behavior, code signing and release acceptance remain Windows-only gates.
