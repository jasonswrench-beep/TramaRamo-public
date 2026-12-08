# Windows deployment evidence contract

Status: `[~]` implemented in isolated UTF-8 Core/test source; C# compilation and evidence from the final Windows publish folder are deferred.

`StoryStandaloneRelease.InspectWindowsDeployment` accepts only the exact same-process release inventory and revalidates the complete current payload before and after reading `StoryCanvas.runtimeconfig.json`. The runtime configuration must be the exact inventoried root file, 2 bytes through 64 KiB, unchanged size/SHA-256, strict UTF-8 without BOM, bounded JSON with no comments, trailing commas or duplicate properties, and a supported `net10.0`/Windows target.

Exactly one .NET framework declaration family is admitted. `framework`/`frameworks` is classified framework-dependent and explicitly requires the matching Windows Desktop runtime; `includedFrameworks` is classified self-contained and does not claim an external runtime prerequisite. Both forms must declare one unique `Microsoft.NETCore.App` and one unique `Microsoft.WindowsDesktop.App` with bounded .NET 10.0 versions. Other framework names, missing pairs, duplicate names, mixed declaration families and unsupported target/runtime versions reject.

Detached evidence retains deployment kind, target framework, exact config path/size/SHA-256, ordered framework names/versions and the external Windows Desktop runtime requirement. The inspector writes, repairs, builds, downloads or installs nothing and does not execute the application.

The focused disposable source fixture covers framework-dependent and self-contained classifications, exact runtime-config hash linkage, deterministic framework order, missing/malformed/duplicate/unsupported declarations and changed post-inventory bytes. It is not proof that all self-contained native dependencies exist, that a required runtime is installed, or that an installer detects/downloads it correctly. Architecture/RID, OS support, installer identity, prerequisites UI, offline behavior, signing, install/uninstall/update/rollback and Windows acceptance remain separate.
