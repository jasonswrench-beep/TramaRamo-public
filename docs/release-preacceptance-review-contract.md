# Release pre-acceptance evidence review contract

Status: **SOURCE ONLY / UNTESTED** until the complete continuation compiles and the focused release-inventory cases pass on Windows.

## Purpose

`StoryStandaloneRelease.CreatePreAcceptanceReview` aggregates only current process-attested release-security evidence that already belongs to the same exact payload:

- framework-dependent payload security and managed dependency closure;
- deterministic CycloneDX SBOM and distributed-license scope;
- offline vulnerability result bound to that SBOM;
- exact per-file malware result; and
- manual downloaded-launch/SmartScreen observations bound to the exact app and installer bytes.

The record retains payload, SBOM, vulnerability-report, malware-report, SmartScreen-report and installer SHA-256 values plus the permanent installer UpgradeCode. Imported evidence failures become explicit blockers. Changed, reconstructed or cross-payload evidence rejects through each underlying attestation and current-byte check.

## Deliberate non-promotion boundary

Even when every imported security artifact passes, `ReleaseAllowed` is always `false`. The review always retains these independent blocking gates:

- full serial Windows continuation compile and regression;
- actual editor/keyboard/zoom/high-contrast/assistive-technology review;
- disposable native Storyline separate-save/reopen inventory;
- real browser, SCORM schema/PIF and LMS validation;
- installer install/repair/update/rollback/uninstall validation;
- final Authenticode/timestamp/signtool verification; and
- a final report index whose App/Core/installer hashes match delivered bytes.

No caller Boolean can waive these gates. A reconstructed record that changes `ReleaseAllowed`, hashes, imported status or blocker text rejects.

The review writes no report, launches no executable, installs/signs/scans nothing, changes no payload and never uploads or publishes a course or application.

`StoryStandaloneRelease.RenderPreAcceptanceReport` now turns only that exact current attested review into deterministic in-memory, strict no-BOM JSON. The schema fixes status to `blocked-pending-independent-gates` and `release_allowed` to `false`, retains every exact evidence hash, installer UpgradeCode and ordered blocking gate, and returns byte-count/SHA-256 evidence. It performs no file write; reconstructed or edited report records reject.

`StoryStandaloneRelease.WriteFreshPreAcceptanceReport` now writes only those exact current attested bytes to one caller-supplied new `.json` path outside the release payload. It requires an existing non-reparse parent, creates an unpredictable sibling staging file with `CreateNew`, disk-flushes and byte/hash-verifies it twice around source/destination revalidation, then commits by a no-overwrite move and verifies the final file. Failure cleans only the owned staging file; an existing destination is never replaced. The write result is process-attested and rejects a changed destination or forged result.

`StoryStandaloneRelease.InspectPreAcceptanceReportFile` independently reopens any standalone report without process attestation. It enforces the exact closed property sets, blocked schema/status, canonical product version, `release_allowed=false`, six uppercase SHA-256 values, the permanent StoryCanvas UpgradeCode, a unique ordinal gate list drawn only from the closed vocabulary and the presence of all seven mandatory gates. It returns detached read-only evidence with the report's own size/SHA-256 and never promotes or repairs the file.

## Focused source case

The focused source constructs mutually bound passing SBOM/vulnerability/malware/SmartScreen evidence, verifies the aggregate hashes and permanent installer family, confirms all seven Windows gates remain, proves a forged `ReleaseAllowed=true` record rejects, checks deterministic blocked JSON bytes/hash plus forged-report rejection, writes exact bytes to a fresh destination, reverifies the result, independently reopens the file and rejects overwrite/result forgery and a byte-edited promoted report. It is authored but uncompiled in the current environment.
