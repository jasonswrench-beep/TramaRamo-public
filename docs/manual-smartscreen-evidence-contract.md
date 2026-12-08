# Manual SmartScreen/downloaded-launch evidence contract

Status: **SOURCE ONLY / UNTESTED** until the continuation compiles and the focused release-inventory cases pass on Windows.

## Purpose

`StoryStandaloneRelease.InspectManualSmartScreenEvidence` imports explicit manual Windows observations for the exact published `StoryCanvas.exe` bytes and one exact separate installer file. It binds both SHA-256 values, the expected displayed publisher, Windows edition/version/build, policy state, observation time and screenshot SHA-256 references into a process-attested review record.

The report requires exactly two observations: `application_entrypoint` and `installer`. Each must state that the observed file was acquired as a download, retained zone-identifier evidence, had a launch attempted and had no bypass attempt. Outcomes are limited to `no_warning`, `warning`, `blocked` or `unavailable`. Warnings/blocks/unavailable policy or outcome stay visible and make `Passed=false`; they are never converted into a pass.

## Closed safety boundary

The installer and strict no-BOM JSON report must be distinct regular non-reparse files outside the application payload. The installer is stream-hashed without buffering its bounded payload in memory; only the at-most-1-MiB JSON report is captured for strict parsing. Both SHA-256 values and filesystem metadata are rechecked before return, and the current payload is reverified. Observations older than seven days or future-dated beyond five minutes reject. The explicit publisher shown in both observations must match the caller-supplied expected signer subject; this display check does not replace Authenticode trust verification.

The importer never:

- downloads or launches the application or installer;
- clicks **Run anyway**, changes SmartScreen policy, removes zone information or supplies bypass guidance;
- creates or validates a screenshot file beyond retaining its exact supplied SHA-256;
- substitutes publisher display text for signature/timestamp trust;
- changes the installer, report or payload; or
- signs, installs, uploads or publishes anything.

Actual Windows compilation, Authenticode/timestamp verification, controlled downloaded-file acquisition, manual SmartScreen observation and independent screenshot retention remain required before this source boundary can carry acceptance evidence.

## Focused source cases

The focused release-inventory source covers exact two-subject/pass evidence, current-evidence reverification, forged-result rejection, retained warning/nonpass behavior and mandatory rejection of any bypass-attempt record. These cases are authored but uncompiled in the current environment.
