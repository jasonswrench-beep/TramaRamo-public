# StoryCanvas ownership handoff

Use the complete source in this archive as the continuation. Read `docs/DEVELOPMENT_STATUS.md`, `docs/final-build-checklist.md`, and `docs/development-roadmap.md`. The continuation patch is for review. Its changes are already in this tree.

## Evidence

- The retained Windows baseline in `windows-baseline-evidence/` records 34 suites and 1,847 passing checks. The old `docs/*-check-results.json` files describe older runs.
- Dotbert reported 71 Core image and 28 Windows editor image checks passing on exact checkpoint 285. Its ZIP SHA-256 is `5B3C15BC2C9F1A0DE55C2C2E6326D98C1638DF3F69FFCED0F7E3BE3FADE43C91`. This result applies to 285.
- The handoff source has later picture restore, crop, transform and caption viewer edits. Its Windows compile and native Storyline verification are pending.

## Resume on Windows

Extract into a fresh folder and run from its root in PowerShell. Use a fresh results directory outside the source tree for each run.

```powershell
$results = Join-Path 'C:\Dev\StoryCanvas-validation' ('claude-focused-' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
.\Validate-0.24.ps1 -Only @('PackageHistoryChecks','PortableImageResourceChecks','StoryCanvas.ImageResourceChecks') -ContinueOnFailure -ResultsDirectory $results
```

Use the same runner with a new results directory and omit `-Only` for the full suite. Record measured counts and binary hashes. Inspect the caption viewer with a disposable package containing supported tracks and an empty one. Check Tab, screen-reader labels, copying cue text, Escape, and focus return. Inspect image restore and the compact Media panel. Native comparison uses disposable copies and a separate Save As.

## Source work after handoff

If Windows is unavailable, continue with a routed caption-dialog fixture and inspect existing native evidence for the exact caption-to-media relationship before adding binding or playback. Record blocked checks and keep advancing independent items in the final checklist. Keep StoryCanvas separate from OpenStage, preserve originals and unknown package bytes, build serially with shared compilation disabled, and claim a bounded lease. Keep the last tested checkpoint intact and refresh artifact metadata before any guarded replacement. No scheduled task is needed.
