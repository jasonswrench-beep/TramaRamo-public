# StoryCanvas repair handoff

This source continues guarded checkpoint 259 and retains the already-applied 8.5-second layer-fixture correction. All new C# and PowerShell changes require a fresh Windows build. Read `docs/windows-defect-repair-20261125.md` first.

Claude: reconcile this patch against `C:\Dev\StoryCanvas` using the per-file before/after SHA-256 values in `changed-files.json`. If a file already has its after hash, retain it as already applied. The layer test is expected to be in that state. If any existing file matches neither hash, preserve it and reconcile its changes; do not force a patch over another live edit. Keep validation logs outside the source under `C:\Dev\StoryCanvas-validation`.

The patch is relative to pristine version 259; if the layer expectation is the only already-applied edit, apply the remaining patch with that single path excluded. A patch applied to a fresh pristine extraction was independently compared to every repaired source file byte-for-byte. This does not substitute for compilation.

Run focused PackageHistory, both InitialState suites, Groups, Layer UI and NewProject UI in a scratch source copy first. The enhanced serial validation script accepts `-ContinueOnFailure -ResultsDirectory <fresh-external-path>`, includes all 34 suites, and calls ReleaseInventory without arguments. No tests were run against `C:\Dev` here. Do not overwrite original `.story` files or treat existing reports as current-source proof.

Return the measured suite results and earliest remaining errors with full stacks and the new app-error context. Preserve exact checker/Core/source hashes. Node harness results here: 18 player plus 106 SCORM assertions passed. Native/editor/browser/LMS/installer/signature acceptance remains separate.
