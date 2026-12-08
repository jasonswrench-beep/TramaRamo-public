# Windows installer planning inspection command contract

Status: `[~]` implemented in isolated UTF-8 C#/PowerShell source; it has not been compiled or run on Windows.

`Inspect-InstallerPlan.ps1` requires an explicit existing published folder, canonical three-part version, caller-supplied canonical ProductCode and PackageCode, and an explicit existing identity-history ledger. On Windows it uses private .NET/NuGet state, serially builds only the focused checker with node reuse/shared/parallel compilation disabled, and invokes `--inspect-installer-plan`.

The command first requires the exact closed framework-dependent payload and zero-native-surface proof. It then creates the pure in-memory one-file-per-component plan, deterministic planning-only component manifest and strict read-only identity-history evidence. JSON output retains exact payload/component identities, manifest bytes/hash, ledger path/size/hash and limitations.

The command does not generate identities, write a report or payload file, create WiX/MSI/bootstrapper bytes, sign, launch or install software. The caller owns the completeness and provenance of the supplied ledger. C# compilation, actual installer authoring and Windows install/repair/upgrade/rollback/uninstall behavior remain separate gates.
