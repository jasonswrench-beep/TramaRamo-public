# Stored course metadata continuation from checkpoint 264

This is isolated, uncompiled source. It does not replace a Windows-tested app or supply new binary test results. Apply/reconcile the delta only after retaining the current Windows source and logs; never overwrite later Claude changes with this full tree. The parent SHA-256 is `BCDB7F154682972857066872B45584DD5E4647AD21B103771DBDE5445053005B`.

`metadata-from-v264.patch` and `changed-files.json` provide the exact delta and before/after hashes. Older `repair-handoff` and `notes-handoff` folders remain historical evidence; do not reapply them over reconciled source.

Implemented: closed metadata ownership through the root OPC relationship and effective content type, including shared/aliased-owner rejection; stored title plus paired native author/core creator edit as one package transaction; exact lexical preservation/UTF-16 byte order/Undo; accessible **Course metadata…** dialog/route with cancellation, no-op and stale-result protection. A separately editable accessible HTML export title defaults to stored metadata with filename fallback and enters the existing attested output chain without changing project metadata. Raw/control/output limits reject growth before either owned part changes; capability caching follows model invalidation and the original two-argument export API/delegate contract is retained. Filename, native publish/player metadata, other metadata fields, timestamps and originals remain separate. Thirteen new Core/six WPF cases are authored but unrun.

After file-by-file reconciliation on a fresh Windows source copy, the focused runner accepts:

```powershell
$metadataResults = Join-Path 'C:\Dev\StoryCanvas-validation' ('metadata-' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
.\Validate-0.24.ps1 -Only @('ProjectCreationChecks', 'StoryCanvas.NewProjectChecks') -ContinueOnFailure -ResultsDirectory $metadataResults
```

Use a new results directory for each later full run. This command has not executed here.

Queued: compile Core/App and all tests serially with `-m:1 -p:UseSharedCompilation=false -nodeReuse:false`; run `project-creation`, `StoryCanvas.NewProjectChecks`, then all 34 suites in a fresh external results directory using `Validate-0.24.ps1`. Keep reports paired with their exact App/Core hashes. Inspect the actual dialog/command bar, keyboard/focus/AT, Save Copy and disposable native Storyline separate-save/reopen. No original course should be written.

See `docs/project-metadata-edit-contract.md`, `docs/DEVELOPMENT_STATUS.md`, `docs/final-build-checklist.md` and `docs/build-run-log.md` for bounds and current evidence.
