# Release gate

The owner's release rule: commit and tag first, then build and sign. Each release tag points at the exact commit its
build came from, and a build whose commit is not tagged is never signed.

`Test-ReleaseGate.ps1` enforces the rule. It changes nothing.

1. Before building, packaging or signing a release, run `.\Test-ReleaseGate.ps1 -Phase Before`.
   - It refuses an uncommitted tree: `git status --porcelain` must print nothing.
   - It refuses an untagged HEAD: `git describe --exact-match --tags HEAD` must name a tag.
   - On success it prints the tag and the commit.
2. After the build, run `.\Test-ReleaseGate.ps1 -Phase After -ExpectedCommit <commit from step 1>`.
   - It repeats both checks and refuses a HEAD that moved during the build.
3. Sign only after both phases pass. `Verify-SignedRelease.ps1` then checks the signed files.

The packaging scripts (`package.py`, `package-candidate-0.24.py`, `package-primary.py`) apply the same check before
they write anything and again at the end.
- The end check runs before the success summary.
- If the end check refuses, the script deletes the zip it wrote, so no package that matches no commit is left behind.
- `package.py` and `package-candidate-0.24.py` regenerate tracked docs. Those runs pass the end check only when the
  regenerated docs equal the committed ones. Otherwise, commit the regenerated docs, tag again, and package again.

Build outputs (`bin/`, `obj/`, `dist/`, `check-results/`) are ignored by git, so building does not make the tree
dirty.

If a build has to change after tagging, make a new commit. A tag that was never pushed may move to it; a pushed tag
never moves, so the build takes a new version and a new tag.

## The installer

The MSI is made with the WiX Toolset from `installer/`:
- `installer/Package.wxs`: the per-user package. ReleaseInventoryChecks holds it to the installer policy and component
  plan in Core: the permanent UpgradeCode, per-user scope, `LocalAppDataFolder\Programs\TramaRamo`, one component per
  payload file with the plan's ID and GUID, one Start-menu shortcut, no desktop shortcut, no file association, no
  custom action, downgrades blocked, and nothing under the app's own `StoryCanvas` data folder.
- `installer/TramaRamo.Installer.wixproj`: the WiX SDK project. Restoring the SDK downloads `WixToolset.Sdk` from
  NuGet, so it needs the owner's yes.
- `installer/identity-ledger.json`: every released MSI's version, ProductCode, PackageCode and payload hashes. It is
  empty until the first installer ships. After a release, add the `ledger-entry.json` the build wrote, in a new commit.

`Build-Installer.ps1` is the only way to build it. It runs the gate's Before phase, `Build.ps1`, `Inspect-Release.ps1`,
the WiX build with a fresh ProductCode, a read-back of the MSI's version and codes, `Inspect-InstallerPlan.ps1` against
the ledger, and the gate's After phase. It writes `dist\installer\TramaRamo-<version>-x64.msi`, `installer-plan.json`
and `ledger-entry.json`, and signs nothing.

## Signing

`Build-Installer.ps1 -Sign -ExpectedSignerSubject "<exact certificate subject>"` signs with Azure Artifact Signing through
`Sign-ReleaseFile.ps1`: TramaRamo.exe, TramaRamo.dll and TramaRamo.Core.dll right after `Build.ps1`, so the MSI carries
signed program files, and the MSI after its read-back. Every signature is timestamped; a file counts as signed only when its
signature is valid, timestamped and by `TRAMARAMO_SIGN_PUBLISHER`. `Verify-SignedRelease.ps1` then checks all four files and
its report is `dist\installer\signature-verification.json`. The account comes from `TRAMARAMO_SIGN_ENDPOINT`,
`TRAMARAMO_SIGN_ACCOUNT`, `TRAMARAMO_SIGN_PROFILE` and `TRAMARAMO_SIGN_PUBLISHER` (see the top of `Sign-ReleaseFile.ps1`),
never from the repository, and signing in is `az login` first. `Sign-ReleaseFile.ps1 -Ready` says whether everything is here.
The owner runs the signed build from a double-click file kept outside this repository.

The MSI does not install the .NET 10 Desktop Runtime. Without it, TramaRamo.exe shows .NET's own prompt to get it.

Background: security review of 2026-12-02, finding T-L5.
