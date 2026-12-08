# Standalone SBOM and distributed-license evidence contract

Status: **SOURCE ONLY / UNTESTED** until the complete continuation compiles and the focused release-inventory checks pass on Windows.

## Purpose

`StoryStandaloneRelease.CreateClosedSbomEvidence` creates deterministic CycloneDX 1.6 JSON evidence for one exact, current, framework-dependent StoryCanvas release inventory. It runs only after the payload security review and managed dependency closure pass. The result binds the payload inventory SHA-256 and exact `StoryCanvas.deps.json` SHA-256.

The current product projects contain no third-party `PackageReference`. The closed accepted dependency graph therefore contains exactly:

- distributed first-party `StoryCanvas` and `StoryCanvas.Core` components, each closed to exactly one published managed assembly; and
- externally supplied `Microsoft.NETCore.App` and `Microsoft.WindowsDesktop.App` shared-framework prerequisites, marked excluded from the distributed payload.

The evidence records zero distributed third-party components and limits the license conclusion to that exact distribution fact. It does not claim that external frameworks are unlicensed or that their licenses were authored by StoryCanvas.

## Closed failure boundary

The operation rejects when the payload/inventory changes, the security or dependency closure fails, a project identity/version or assembly owner is unexpected, or any dependency-catalog component has a type other than the two closed first-party projects. In particular, the appearance of a `package` component fails closed until a separate exact package-license record, license text/source identity and review contract are implemented. It never converts an absent license record into an assumed license.

The returned evidence is process-attested. Verification reconstructs the evidence from the same current payload and compares the complete deterministic UTF-8 JSON and SHA-256. Reconstructed or edited records reject.

## Non-actions and limitations

The operation reads the already-inventoried release folder and produces in-memory evidence only. It does not:

- add `bom.json`, license or notice files to the payload;
- load or execute an assembly;
- query NuGet, a vulnerability service or any network endpoint;
- perform malware, Defender, SmartScreen or vulnerability scanning;
- sign, install, repair, uninstall, update, upload or publish anything; or
- promote source-only evidence to release acceptance.

Final Windows compilation, exact final-publish inspection, independent CycloneDX schema/tool validation, vulnerability and malware scans, signing, installer behavior and report-to-binary hash binding remain separate acceptance gates.

## Focused source cases

The focused release-inventory source covers deterministic component/dependency ordering, exact first-party assembly ownership, external shared-framework classification, JSON SHA-256, current-evidence reverification, forged evidence rejection and fail-closed handling of a distributed package component without license evidence. These cases are authored but uncompiled in the current non-Windows environment.
