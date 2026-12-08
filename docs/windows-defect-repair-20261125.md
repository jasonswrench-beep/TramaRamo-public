# November 25 Windows defect repair continuation

Status: `[~]` source repaired in an isolated copy of guarded version 259. Current C# changes have not compiled or run here. Do not credit a reduction from the Windows handoff's 38 remaining failures until Windows reruns the exact changed source.

## Incoming Windows evidence

The supplied November 25 handoff reports Core/App and all 34 test projects compiled without edits, 29/29 release inventory checks, and the 1080px wrapping command-bar case passing. The full as-received run measured 1,802 passes/39 failures. The separately corrected layer suite measured 26/26; 1,803/38 is a derived aggregate, not a measured full run. The only incoming source change is retained: the routed layer fixture expects `8.5`, matching the layer it creates. Original-course protection was reported for 35 sources, with all 30 recorded SHA-256 hashes matching. Full logs remain on Windows; this continuation has read the handoff, not independently executed those logs.

## Repairs and classification

| Area | Cause | Repair | Validation |
| --- | --- | --- | --- |
| State UI fixture | Repeated `stateful.story` destination | Unique filenames for stateful and custom-stateful helper calls | Windows queued |
| Trigger/condition/variable reference scans | Document-owned whitespace has no XElement parent | Treat null parent as outside the selected owner and continue scanning its value; all reference rejection checks stay active | Focused whitespace/Undo regression authored; Windows queued |
| Number preview/condition fixture | AddSlide rebuilds story XML from a constant, erasing variables | Extend current story and relationship XML instead | Variable/unknown-root preservation case authored; Windows queued |
| Activation fixture | Preview asserted a clean baseline after deliberately adding a slide | Compare captured dirty, pending-change, Undo and Redo state as well as exact part bytes | Windows queued |
| Group resize fixture | Undo after saving a changed group must differ from the saved snapshot | Require dirty state plus zero pending source changes, exact original output, Undo exhaustion and available Redo | Windows queued |
| SBV parser | Two one-digit fractional timestamps require only 19 characters including comma | Admit the existing grammar's 19-character minimum | Existing mixed-fraction/BOM/timing cases retained; Windows queued |
| Recovery catalog/trash | InvalidDataException is not IOException and escaped the diagnostic catch | Record an invalid snapshot diagnostic while scanning other candidates | Existing corrupt-candidate case retained; Windows queued |
| Recovery quarantine restore | Restore chose GUID-D folder instead of original source-hash/GUID-N folder | Reconstruct the same canonical app-owned name from checked source hash/ID; reject noncanonical snapshot quarantine | Existing exact destination and restart catalog cases retained; Windows queued |
| Resume archive verifier | Pretty XML writer emits document-level whitespace | Permit only whitespace XText outside root, retaining root/schema/order/attribute and comment/PI/DTD rejection | Writer/archive/preflight chain queued on Windows |
| State fixture ownership | Template already contains Hover states and Review metadata/player strings | Use package-unique custom names for positive rename/delete cases; add explicit shared-template Hover rejection | Template XML independently inspected; Windows queued |
| NewProject notes fixture | AddFirst creates a second note beside the template's empty note | Replace the fixture's existing note nodes before inserting its plain note | Windows queued |
| NewProject variable fixture | Generic Score name collides with retained player metadata under conservative unused-name contract | Use a unique course variable name in the positive unused-variable case | Windows queued |

The book's PDF pages 168–169 (printed 150–151), 183–184 (165–166), and 211–214 (193–196) were reread for state/trigger/variable workflows. This run repairs contracts already implemented; it does not add native source interpretations from the book.

## Available checks

Exact embedded resources passed 18 player assertions plus 40 adapter, 21 bootstrap, 22 location, 9 resume-bootstrap and 14 integrated SCORM Node assertions (106 SCORM total). These use synthetic DOM/LMS harnesses, not a real browser or LMS. Windows/.NET compilation, WPF, native Storyline, browser/AT, installer and signature checks remain queued. Existing parent binaries, reports, blank template and original courses are unchanged.

A fresh Playwright attempt in this run could not launch a browser. The default headless-shell binary is absent, and the installed `/usr/bin/chromium` wrapper points to missing `/usr/lib/chromium/chromium` (exit 127). Zero browser assertions ran. The smoke harness now filters the unhelpful giant launch-command line before bounding its error text, so the actual missing-binary error remains visible. JavaScript syntax and all 124 existing Node assertions pass after that diagnostic-only change; no browser was downloaded or installed.

## Exact next Windows work

The serial `Validate-0.24.ps1` entry point now includes all 34 suites, invokes ReleaseInventory with no arguments, accepts a fresh `-ResultsDirectory` outside the checkpoint, and optionally uses `-ContinueOnFailure` to gather every selected suite result. It always exits with failure if any suite fails and writes a strict UTF-8 `suite-summary.json`; successful suites retain checker/Core hashes. Default early-stop behavior is retained. Run this only from the scratch source tree because individual fixture programs still update their local docs/captures.

NewProject UI failure records now retain the existing full stack plus read-only slide count, pending changes, Undo/Redo, bounded variable names, selected layer and the app's actual error-banner title/text. Diagnostic failure is recorded separately without replacing the original exception. This will distinguish the first product/fixture rejection from later shared-window cascades; no assertions or success criteria are suppressed.

Suggested focused invocation in PowerShell from the scratch tree:

```powershell
.\Validate-0.24.ps1 -Only PackageHistoryChecks,InitialStateChecks,StoryCanvas.InitialStateChecks,GroupChecks,StoryCanvas.LayerCreationChecks,StoryCanvas.NewProjectChecks -ContinueOnFailure -ResultsDirectory C:\Dev\StoryCanvas-validation\next-repair-focused
```

After collecting and resolving focused failures, use the same command without `-Only` and with a different fresh results directory to run all 34. These script changes have been statically reviewed but not executed in PowerShell here.

Use a fresh scratch copy of this source. Build serially with shared compilation and node reuse disabled. Run PackageHistory, both InitialState suites, Groups, Layer UI and NewProject UI first, then all 34 suites. Preserve each failure and stack independently; do not derive a passing total. Any remaining NewProject failure must report the earliest failure before treating downstream `Single()` exceptions as independent defects. Record exact App/Core/source hashes with the new logs outside the checkpoint. Native/editor/browser acceptance and release delivery are still separate gates.
