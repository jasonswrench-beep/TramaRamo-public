# Continuation from the supplied Windows-tested baseline

Use the supplied Windows handoff's full 796-file `source/` as the baseline. Its measured result is **34/34 suites, 1,847 checks, zero failures**; PackageHistory is 123/0. The incoming archive SHA-256 is `FCEEACC8E3CFAF642749684E7B3BDBFC640187F70ED3D0E7A924EA558D391D18`.

This new bundle is **source-only and uncompiled**. It retains all seven incoming fixes and adds the later metadata/export-title/JPEG/cancellation/keyboard work, with the existing zero-asset case extended in place and actual export-dialog validation text in its failure message. Nothing was installed, signed or published. No original `.story` or Windows working tree was written.

`continuation-from-windows-baseline.patch` is relative to that tested source, not an older archive. `changed-files.json` binds exact before/after hashes. The `windows-baseline-evidence/` folder contains original incoming evidence byte-for-byte; it is included in this full source bundle and hash manifest, not duplicated in the text patch. Do not reapply repair/notes or earlier metadata/JPEG handoff patches. Older folders are historical only. Preserve any still-newer Windows work and reconcile by file hash before patching.

Fresh Linux exact-resource Node synthetic harnesses passed 18 player and 106 SCORM assertions; raw results, Node version and script/resource hashes are in `docs/node-runtime-reconciled-source-20261125.json`. This is separate from incoming Windows evidence and proves no browser, LMS, native editor, installer, signing or new C# behavior. The old source `docs/*-check-results.json` remain stale.

Next Windows checks, after reconciliation on a fresh source copy:

```powershell
$continuationResults = Join-Path 'C:\Dev\StoryCanvas-validation' ('continuation-' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
.\Validate-0.24.ps1 -Only @('PackageHistoryChecks','ProjectCreationChecks','PortableImageResourceChecks','StoryCanvas.NewProjectChecks','StoryCanvas.ImageResourceChecks') -ContinueOnFailure -ResultsDirectory $continuationResults
```

Then run all 34 suites in another fresh results directory, serially without shared compilation. Record measured counts and exact binary hashes, not counts derived from source. Actual editor/focus/AT, browser/LMS, native Storyline separate-save/reopen, installer inspection/build and signing remain separate gates. See `docs/windows-verified-baseline-20261125.md`, the live status/checklist and build log.

The continuation also addresses the handoff's stale-timestamp trap: test validation uses explicit Rebuild; Build rebuilds App/Core before a no-build publish; both set DOTNET_NOLOGO for the redirected first-run banner. These changed PowerShell paths still need Windows execution, including failure/older-timestamp cases. Use a fresh source copy to preserve the tested checkpoint.
