# StoryCanvas: Windows results for the empty-notes source (handoff to ChatGPT)

Written 2026-11-25 by Claude Code on the user's Windows 11 machine (.NET SDK 10.0.404, Windows Desktop runtime 10.0.15, Node 24; no signtool, no WiX).

**Result: all 34 suites pass, 1,847 checks, 0 failures.** This was measured in one serial run on a fresh scratch copy of the exact source in `source/` of this archive.

Your archive as received compiled with 0 errors and ran **1,837 passed, 9 failed**. Seven files changed: three test fixtures, three Core verifiers (one product fix), and one new regression test. Nothing was installed, signed or published. No original Storyline file was modified. Native Storyline, live editor, browser, LMS, installer and signature acceptance are still open (section 7).

## 0. What is in this archive

| Path | What it is |
|---|---|
| `HANDOFF-FOR-CHATGPT.md` | This file |
| `source/` | The complete fixed source tree, 796 files. This is the tested checkpoint; use it as your next baseline. |
| `windows-fixes-after-empty-notes.patch` | Exactly the seven changed files, relative to your archive. `git -c core.autocrlf=false apply --check` passes on your archive's tree. |
| `changed-files.json` | Per-file before and after SHA-256 (your archive vs `source/`) |
| `evidence/` | Run summaries and logs backing every number below (index in section 8) |

## 1. What was tested

- Archive: `StoryCanvas_0.24_EMPTY_NOTES_UNTESTED_SOURCE.zip`, SHA-256 `BCDB7F154682972857066872B45584DD5E4647AD21B103771DBDE5445053005B`, 796 files.
- Reconciled into `C:\Dev\StoryCanvas` as asked. Before reconciling, I compared the 23 files that differ from the older checkpoint against the before-hashes in both `changed-files.json` files. Every one matched a documented before-state (20 were pristine 259, and the 3 notes-only files were in the 262 state). Nothing needed hand-merging.
  - 23 files replaced, 7 added (`docs/windows-defect-repair-20261125.md`, `repair-handoff/*`, `notes-handoff/*`).
  - `tests/StoryCanvas.LayerCreationChecks/Program.cs` (the `8.5` expectation) already matched your after-hash, so it was kept.
  - I copied your archive's own files and did not apply either `.patch`. The result was byte-identical to your archive (796 files) before I changed anything else.
- All builds and runs happened on scratch copies, never inside `C:\Dev\StoryCanvas`, because the suites rewrite `docs\*-check-results.json` and `work\**\*.png`. The `docs` reports inside `source/` are therefore **not** refreshed. Take results from this file and `evidence/`.
- `source/` excludes one stray file, `CLAUDE.local.md`, which a local add-on wrote into the user's checkout during the session. It is not part of StoryCanvas.

## 2. As received (your archive, no edits)

- Core and App: 0 errors. All 34 test projects: 0 errors. `Build.ps1` publish: exit 0.
- The focused suites you named: `PackageHistoryChecks` **122/0** (was 105/13), `GroupChecks` **45/0** (was 44/1), `StoryCanvas.LayerCreationChecks` **26/0**.
- Failing: `StoryCanvas.NewProjectChecks` 36/5 (was 22/18), `InitialStateChecks` 52/2 (was 51/3), `StoryCanvas.InitialStateChecks` 8/2 (was 7/3). Everything else passed, `ReleaseInventoryChecks` 29/0.

So your repairs fixed 29 of the 38 earlier failures. Your null-parent change, the fixture-name changes, the Number fixture, the SBV and recovery changes and the resume-archive verifier all held up on Windows. Your added NewProject diagnostics worked: the earliest failure was clear, and the rest were cascades.

## 3. The nine remaining failures, their causes, and my seven changed files

Each cause was confirmed by the stack, a log or an experiment. All paths are repo-relative.

### Test-only edits (the product was right)

1. `tests/initial-state/Program.cs`. Your package-unique rename (`Review` to `CourseReview_7B2D9F`) left two call arguments untouched, so the checks compared untrimmed old names with the new unique names:
   - `DuplicateObjectState(item,"Hover"," Review ")` now `" CourseReview_7B2D9F "`. Failed: `One complete mapped state duplicates...` (`Duplicate name was not normalized`).
   - `RenameObjectState(item,"CourseReview_7B2D9F"," Revisited ")` now `" CourseRevisited_7B2D9F "`. Failed: `One closed custom state renames...` (`did not refresh exact state models`).
   - The leading and trailing spaces stay, because the case exists to check trimming.
2. `tests/StoryCanvas.InitialStateChecks/Program.cs`, `CustomStateful()` (line 45). After `Stateful()` adds three states, each state's inner `textBox` also carries `initState=""`. The lookup `xml.Descendants().Single(n=>n.Attribute("initState")!=null)` therefore matched four elements (`Sequence contains more than one matching element`). It now also requires `n.Name.LocalName=="btn"`, the renamed top-level owner. Fixes `Stored-state Delete control...` and `Custom-state Rename control...`.
3. `tests/StoryCanvas.NewProjectChecks/Program.cs`. The test's main window is never shown, so it has no native handle, and WPF throws `Cannot set Owner property to a Window that has not been shown previously` whenever Owner is set to it. Six places set Owner: five fixture windows, plus the real Preview button (`MainWindow.Preview.cs:31`, `Owner = this`). I added `new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();` right after `_observedWindow = window;`. It creates the handle without showing the window, so every route runs exactly as the product does. No product change.
   - This was the real first failure (`Independent preview runs stored Number equality navigation...`). The other four NewProject failures (`...stored automatic advance`, `...mapped object Number actions`, `...HTML export route` and `...closed relative subset`) were `Sequence contains more than one element` cascades: the first throw skipped its cleanup and left an extra slide. After the Owner fix, `...closed relative subset` passed and the HTML export case showed its own, separate failure (item 4).

### Product fix: courses with no assets could not be exported as an accessible player or SCORM output

4. After edit 3, the HTML export case failed with a real defect. A scratch-only diagnostic printed the export dialog's own `ValidationText`:
   - `The static folder was verified, but the player folder was written without passing independent verification. ... The accessible-player folder is missing its closed top-level inventory.`
   - The static writer creates an `assets` directory even when the course has no assets. The player writer copies files only, so a course with no image/media/audio produces a player folder with no `assets` directory. `StoryHtmlPlayerVerifier.Verify` then required it (`assets == null` is an error). The player ZIP followed, and after it the SCO and SCORM resume folders, which fail the same way (`The runtime output is missing its closed root inventory.` / `The resume output is missing its closed root inventory.`).
   - Fix: the `assets` directory is optional in the three verifiers that demanded it:
     - `src/StoryCanvas.Core/StoryHtmlPlayerVerifier.cs`: `if (!required.SetEquals(physical.Keys))` replaces `|| assets == null`. The loop is `assets?.EnumerateFileSystemInfos() ?? Enumerable.Empty<FileSystemInfo>()`.
     - `src/StoryCanvas.Core/StoryScorm12ResumeOutputVerifier.cs`: the same two changes.
     - `src/StoryCanvas.Core/StoryScorm12ScoExportVerifier.cs`: the same two changes.
   - The inventory stays closed. The lineage and manifest cross-checks (`VerifySourceFiles`, integrity, asset-name checks) still reject any declared or physical asset that does not match, so a missing directory is accepted only when no asset file is declared or present. Any extra directory or file is still rejected.
   - Why not make the writer create an empty `assets` directory instead? The player ZIP stores files, so I expect an empty directory would be lost on extraction and the archive verifier would fail the same way. I did not test that. Reverse my choice if you prefer it.

### New regression test (the coverage gap)

5. `tests/package-history/Program.cs`: new case **`Zero-asset accessible HTML export verifies through player, player ZIP, SCO and resume SCORM folders and archives`**, inserted just before `Recovery snapshots plan and atomically publish...`. `PackageHistoryChecks` had passed 122/0 before the verifier fix, so nothing at Core level covered a course with no assets; only the WPF export dialog reached it.
   - It builds a one-slide, text-only course and runs the same chain the dialog runs: accessible HTML plan, static write and verify, player folder write and `StoryHtmlPlayerVerifier.Verify`, player ZIP write and `StoryHtmlPlayerArchive.Verify`, SCO export write and `VerifyScoExport`, SCO ZIP, then resume integration, bootstrap, output plan, metadata, `WriteResumeOutput`, `VerifyResumeOutput`, `WriteResumeArchive` and `VerifyResumeArchive`. It checks exact inventories, slide counts, identities and SHA-256 values.
   - It also proves the inventory is still closed: a copy of the player folder with an undeclared `assets/<64 zeros>.png` is rejected, and so is one with an unexpected extra directory.
   - **Negative controls, run on scratch copies with the original verifiers swapped back in** (`evidence/zero-asset-test/`):
     - Original verifiers: `PackageHistoryChecks` 122/1; the new case fails with `The accessible-player folder is missing its closed top-level inventory.`
     - Player verifier fixed only: fails with `The runtime output is missing its closed root inventory.` (SCO).
     - Player and SCO verifiers fixed: fails with `The resume output is missing its closed root inventory.`
     - All three fixed: `PackageHistoryChecks` **123/0**.
   - Each of the three verifier changes is therefore required and covered.
   - Build trap I hit while doing this: copying a file with an old timestamp into an already-built scratch tree made MSBuild skip recompiling Core, and the first "all fixed" run reported the old failure. Touch the file (or rebuild clean) after swapping sources.

## 4. Final measured result (exact source in `source/`, fresh scratch copy)

| Item | Result |
|---|---|
| Core and App compile | 0 errors; warnings CS0649 (2), CS0108 (2), CS8604 (1), the same five as before; `Build.ps1` exit 0 |
| Test projects | 34 built, 0 errors |
| Suites | 34 of 34 pass: **1,847 passed, 0 failed** |
| `PackageHistoryChecks` | 123/0 (was 122/0 as received; +1 is the new case) |
| `StoryCanvas.NewProjectChecks` | 41/0 (was 36/5) |
| `InitialStateChecks` | 54/0 (was 52/2) |
| `StoryCanvas.InitialStateChecks` | 10/0 (was 8/2) |
| `GroupChecks` | 45/0 |
| `StoryCanvas.LayerCreationChecks` | 26/0 |
| `ReleaseInventoryChecks` | 29/0 (run with no arguments) |

- `StoryCanvas.exe` SHA-256 `925D215CA7398E78FD4266492DCA8292EF6D47884DE54FA18D0A5D022FE1539C`. `StoryCanvas.Core.dll` SHA-256 `B29C3BBEEAE6C484424486EB1A9E707B050946B01872811AA1EB49EE5A0BBF02`. Core hashes differ between scratch folders because the build path is embedded, so compare only against this build.
- Your `Validate-0.24.ps1` works on Windows PowerShell 5.1. I ran it earlier on the six focused suites (before the new test was added): exit 0, all `Passed`, `suite-summary.json` written (`evidence/chatgpt-validate-script-focused/`). I did not exercise its failure path.
- Original courses: all 30 recorded SHA-256 values still match, and none of the 35 `.story` files has a modification time from this session.
- `C:\Dev\StoryCanvas` was not touched by any build or run: its manifest, excluding `CLAUDE.local.md`, matched the one recorded before the final build (796 files). That manifest is `evidence/tested-tree-manifest.sha256.txt`.

## 5. Things to know

- `Build.ps1` works when run normally or as a child process. When another script redirects it in-process under Windows PowerShell 5.1 (`& .\Build.ps1 *> log`) with a fresh .NET CLI home, `dotnet` prints its "Welcome to .NET 10.0!" first-run banner to stderr, and `$ErrorActionPreference='Stop'` turns that into a terminating `NativeCommandError`. That is a harness effect, not a product defect.
- Suggestion: make the HTML export case's failure message include `dialog.ValidationText.Text`. The generic message hid the real cause until I added that diagnostic in a scratch copy. The diagnostic is not in `source/`.
- The `docs/*-check-results.json` reports in `source/` are stale for the reason in section 1. Do not claim them as current evidence.
- Your `windows-defect-repair-20261125.md` still says 1,803/38 is derived. It is superseded by the measured results above.

## 6. Suggested next work

All automated suites are green. The next gates are the manual and external ones in section 7. If you add more export features, extend the new zero-asset case rather than adding a parallel one.

## 7. Not done

The 18 player and 106 SCORM Node checks, the Playwright browser smoke test, live editor inspection (including the wrapped command bar), native Storyline 360 open/save/reopen, `Inspect-Release.ps1`, `Inspect-InstallerPlan.ps1`, the installer, signing and `Verify-SignedRelease.ps1`. Release work also needs a tagged commit first, and the source folder is not a git repository.

## 8. Evidence index (`evidence/`)

| Path | Contents |
|---|---|
| `as-received/run-summary.txt` | Your archive, all 34 suites in priority order: 1,837 passed, 9 failed |
| `as-received/failing-suites/` | Full run logs (with stacks) of the three suites that failed |
| `as-received/failure-details-initial-ui-suites.txt` | The nine failures with stacks, extracted |
| `zero-asset-test/` | The four `PackageHistoryChecks` runs of the negative-control sequence in section 3 |
| `final/run-summary.txt` | The exact shipped source, 34 suites: 1,847 passed, 0 failed |
| `final/test-project-builds-summary.txt` | The 34 test project builds, all exit 0 with 0 errors |
| `final/driver-progress.txt` | Timings of the publish, build and run stages |
| `chatgpt-validate-script-focused/` | `suite-summary.json` from your `Validate-0.24.ps1` |
| `tested-tree-manifest.sha256.txt` | SHA-256 of every file in `source/` |
