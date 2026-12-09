# StoryCanvas build run log

## Cross-platform interface, step 2: the read-only slide stage (Claude Code, Windows)

- **What:** choosing a slide now draws it. `SlideStage` (`src/TramaRamo.Desktop/SlideStage.cs`) ports the display half of the WPF stage (`MainWindow.Rendering.cs`): background colour and picture, inherited and own objects, a chosen layer (with Hide base objects and layer backgrounds), state artwork, rectangles, rounded rectangles, pills, ellipses, lines, gradients, rotation, flips, opacity, choice glyphs, and text with the same paragraph, run, wrap, anchoring and opt-in shrink rules. Each object is named for screen readers ("slide object", as in WPF round 73). Layer chooser, Fit, 100%, zoom in and out above the stage. Read-only: selection, dragging and resizing come with the editing step.
- **Pictures:** `PreviewImages` keeps the WPF rules (security review T-M2 and N1): a signature and a matching picture extension, at most 16 megapixels by the header (PNG, JPEG, GIF and BMP headers are read before any decode), at most 4096 pixels on a side, one decode at a time off the interface thread, and a 512 MiB session budget with a placeholder beyond it. EMF/WMF metafiles have no cross-platform decoder and show a "Vector picture … not shown" placeholder; the WPF stage still draws them through GDI+. These helpers are copies of the WPF ones, not shared: moving them to Core would change the WPF app.
- **Checks (Windows):** `TramaRamo.DesktopShellChecks` 42 of 42 (39 old plus 3): the picture rules on bytes made in the check; a new course's slide at the course size, zoom, fit, the stage's screen-reader name, and hiding on a scene; and in every corpus course every slide on its base layer and on each of its layers. That is 644 slides and 625 layers: 18,715 objects drawn in Core's order at their stored bounds, 6,775 with their text, 5,016 pictures, and 94 placeholders, all vector. A planted defect (no text drawn) failed 28 checks. Build 0 warnings; corpus 30/30; tl4 0.
- **Compared with WPF:** a scratch WPF tool measured the WPF stage's text for three corpus slides; font sizes and line breaks match. Skia renders of four slides (in the validation folder) match Storyline's stored thumbnails in layout. The imported "Content Placeholder" boxes in two corpus courses draw larger than Storyline shows them. Core reads them as no-autofit at 16 and 19 pt, and the WPF stage draws them the same size, so this is a shared Core limitation, not one the port added.
- **Evidence:** `round12-stage-20261208-171830` (builds, check logs, the planted-defect run, renders, and both scratch tools).

## Cross-platform interface, step 1b: the async dialog pattern, and the Caption tracks viewer (Claude Code, Windows)

- **Why:** every later dialog port depends on how Avalonia's async `ShowDialog` is shown and tested, so the handoff put this first.
- **Pattern:** `TramaDialog<TResult>` reports its answer through `Completion` (Accept, Cancel, Escape or closing the window); one `internal Func<TDialog, Task<TResult>>` seam per dialog, default `ShowModalAsync(this)`; `MainWindow.RunDialogAsync` shows one dialog at a time and returns focus to the opener; dialogs open focused on `InitialFocus` or the first control. Written up in `docs/avalonia-dialog-pattern.md`.
- **First dialog:** `CaptionTracksDialog`, ported from WPF, behind a new Caption tracks… button that is enabled once a course is open. It is read-only and never changes the course.
- **Test harness fix:** `HeadlessUnitTestSession.Dispatch(async () => ...)` binds to `Dispatch<Task>` and completes at the first `await`, so the step 1 checks never waited for their later assertions. Every check now runs through `OnUi`, which waits for the whole body. A planted failure after an `await` passed with the old form and fails with the new one.
- **Checks (Windows):** `TramaRamo.DesktopShellChecks` 39 of 39 (33 old, now fully awaited, plus 4 pattern checks and 2 caption checks). None of the 27 corpus courses Core opens has caption tracks, so the non-empty viewer runs on a fixture course with one WebVTT and one SRT track. Corpus 30/30; tl4 0. WPF app and Core unchanged, so no full run.

## macOS: Core's upward link checks trust only Apple's /var, /tmp and /etc links (Claude Code, Windows)

- **Why:** Jason's first Mac run (2026-12-08, Apple silicon, .NET 10.0.404, kit `ae95255`) built every suite. Two suites differed from Windows: LegacyOleChecks (6 cases) and ReleaseInventoryChecks (25 cases) refused "a symbolic link or reparse point". Core walks up each path and refuses any link. On macOS every user's temp folder sits under /var, which Apple ships as a link to /private/var, so all temp work failed. The new interface's non-corpus checks passed on the Mac.
- **Fix:** new `StoryPathLinks.IsUntrustedLink`, used by all 18 upward walks in Core (17 loops plus `EnsureRealPath`). On macOS it trusts exactly /var, /tmp and /etc, and only while they point to /private/<same>. Every other link still stops the walk, on every platform. Checks on a file or a folder's own contents are unchanged and strict.
- **Test:** ReleaseInventoryChecks gains "A linked folder above the release still rejects; only the macOS system links are trusted". A folder reached through a link someone created is refused. On macOS, a release folder below /tmp is inventoried.
- **Checks (Windows):** full run, 34 of 34 suites; corpus 30/30; tl4 0. The Mac rerun is with Jason.

## Cross-platform interface, step 1: Avalonia shell that opens a course read-only (Claude Code, Windows)

- **Why:** Jason wants a Mac version. The WPF interface is Windows-only; Core targets plain `net10.0` and has no Windows ties. Decision (2026-12-08): one Avalonia interface, built beside WPF, which it replaces on both platforms once it matches. Assessment: `mac-portMAC-INTERFACE-ASSESSMENT.md` in the validation folder.
- **Added:** `src/TramaRamo.Desktop` (Avalonia 12.2.1, Fluent theme, code-built like the WPF app, brand palette). It opens a `.story` through `StoryProject.Open` on a worker thread and shows scenes and slides with each slide's counts and notes. Polite live status line, Ctrl+O / Cmd+O, a `_pickStoryFile` test seam. It never saves. `tests/TramaRamo.DesktopShellChecks` (Avalonia.Headless) opens copies of all 30 corpus courses and compares the tree with Core.
- **Packages:** MIT licensed, from nuget.org into the checkout's `.nuget-packages`, pinned by `packages.lock.json`. `Avalonia.BuildServices` (Avalonia's build-time usage data) is referenced with `ExcludeAssets="all"`, so no build sends anything. Builds also set `AVALONIA_TELEMETRY_OPTOUT=1`.
- **Checks:** 0 warnings. DesktopShellChecks 33 of 33: 27 courses match Core exactly, and the 3 legacy binary courses show Core's refusal and open nothing. Every copy is byte-identical afterwards. A live launch on Windows shows the window and its UI Automation tree and closes with exit 0. Corpus 30/30.
- **Not in Build.ps1 or Validate-0.24.ps1 yet:** the Windows release is still the WPF app, so the release gate is unchanged.

## Release 1.0.0 signed on Windows: TramaRamo-1.0.0-x64.msi built and verified (Claude Code, Windows)

- **Run:** Jason's second run of the signed-release file (2026-12-08 07:47 local) built v1.0.0 (`66d9de8`) and signed TramaRamo.exe, TramaRamo.dll, TramaRamo.Core.dll and the MSI with Azure Artifact Signing. Verify-SignedRelease.ps1 passed and the release gate passed before and after.
- **Result:** `TramaRamo-1.0.0-x64.msi`, 970,752 bytes, SHA-256 `be9417aa956298c0f25f966f5954bb00bfc768845cb73b1889b4a1a5760a538d`; ProductCode `8d48aa98-83c3-40bd-837f-2af35600f7c0`, PackageCode `57fd49d2-eb26-4b8b-88f7-7bf463f9b5ab`. Signer `CN=Jason Wrench`, timestamped by the Microsoft Public RSA Time Stamping Authority.
- **Checked afterwards:** all four signatures Valid with the expected signer and a timestamp; the MSI hash matches its `.sha256.txt`; the release worktree is clean at tag v1.0.0. The identity ledger gains the 1.0.0 entry (the five fields the ledger allows, from the build's `ledger-entry.json`) in this commit, after the tag; the tag stays on `66d9de8`. ReleaseInventoryChecks now plans its WiX-source check at 255.255.65535, the highest MSI version, so it stays newer than every recorded release.
- **Not done:** nothing installed, published or pushed.

## MSI lock fix on Windows: the read-back no longer holds the MSI open (Claude Code, Windows)

- **Why:** Jason's first signed run (2026-12-08) signed TramaRamo.exe, TramaRamo.dll and TramaRamo.Core.dll with Azure Artifact Signing, then signtool failed three times on the MSI: "The file is being used by another process". The read-back released the database but not its views and records, which kept the MSI open.
- **Fix:** `Build-Installer.ps1` releases every view and record, drops its COM references and collects them; before signing the MSI it waits up to 30 seconds for the file to be free and otherwise stops with a plain message.
- **Checks:** the old read-back left the dry-run MSI locked; the fixed one leaves it free. Parse clean.

## Release signing on Windows: Azure Artifact Signing in Build-Installer.ps1 -Sign (Claude Code, Windows)

- **Why:** Jason signs his apps with Azure Artifact Signing (timestamped) from a double-click file, not with a certificate in the Windows store. The three program files must be signed before they go into the MSI, which Build-Installer.ps1 builds in one run, so signing goes inside it.
- **Added:** `Sign-ReleaseFile.ps1` (sign and timestamp with signtool's `/dlib` Artifact Signing library, three tries, a file counts only when valid, timestamped and by the expected signer; `-Ready`; `-SignToolPath`; account from `TRAMARAMO_SIGN_*`). `Build-Installer.ps1 -Sign -ExpectedSignerSubject` signs the binaries after Build.ps1 and the MSI after its read-back, then runs Verify-SignedRelease.ps1 with that signtool on the PATH and keeps its report. `docs/RELEASE-GATE.md` has a signing section.
- **Checks (no real signing):** both scripts parse; `-Ready` finds the account, the signer name, signtool 10.0.26100, the signing library and .NET 8; a dry run prints the expected signtool command for each of the three files. Copies of the 1.0.0 payload signed with a throwaway certificate kept in a file (never in a certificate store) still pass `Inspect-Release.ps1`, and `Verify-SignedRelease.ps1` rejects them as not Valid.
- **Not done:** no file signed with the real account; Jason runs the signing.

## WiX installer source on Windows: per-user MSI project held to the installer plan (Claude Code, Windows)

- **Why:** Jason chose the WiX Toolset for the installer on 2026-12-07. Signing needs an installer, and the repository had only the installer plans.
- **Added:** `installer/Package.wxs` (per-user package: permanent UpgradeCode, fresh ProductCode from the build, `LocalAppDataFolder\Programs\TramaRamo`, one component per payload file with the component plan's ID and GUID and an HKCU key path, one Start-menu shortcut, downgrades blocked, no desktop shortcut, file association, custom action or launch). `installer/TramaRamo.Installer.wixproj` (WixToolset.Sdk 6.0.2, x64). `installer/identity-ledger.json` (no releases yet). `Build-Installer.ps1` (gate Before, Build.ps1, Inspect-Release, WiX build, MSI read-back of version, UpgradeCode, ProductCode and PackageCode, Inspect-InstallerPlan against the ledger, ledger entry, gate After). `docs/RELEASE-GATE.md` has an installer section.
- **Tests:** ReleaseInventoryChecks 31/0 with the new check "The WiX installer source matches the installer policy and component plan" (`round12-wix1-20261207-213618`). On a scratch copy, a changed component GUID, `perMachine` scope and `AllowDowngrades` each made it fail. `Inspect-InstallerPlan.ps1` on the gated 1.0.0 payload with the new ledger passed and produced the same five component IDs and GUIDs as `Package.wxs`. Corpus 30/30; tl4 0.
- **Not done:** the WiX SDK is not on this machine and no NuGet source is set up, so no MSI has been built; restoring the SDK is a download that needs Jason's yes. Nothing signed. The `v1.0.0` tag is still on `9b30584`, which has no installer source.

## Release 1.0.0 on Windows: version set to 1.0.0 and tagged v1.0.0 (Claude Code, Windows)

- **Why:** Jason chose 1.0.0 for the first release on 2026-12-07, after the section 3 checks on round 99 (`1d6febf`) were green.
- **Changes:** `<Version>` 0.24.0 to 1.0.0 in the App and Core projects; the title-bar label reads "1.0  |  Authoring preview"; `Build.ps1` publishes to `dist1.0app`; `SOURCE_CHECKPOINT.json` version 1.0.0. The ReleaseInventoryChecks fixtures keep their own synthetic 0.24.0 values; they test the checker, not this build. `Validate-0.24.ps1` and `package-candidate-0.24.py` keep their names.
- **Checks:** `Build.ps1` on a fresh copy: 0 warnings, 0 errors; TramaRamo.exe FileVersion 1.0.0.0. ReleaseInventoryChecks, TramaRamo.NewProjectChecks and TramaRamo.InitialStateChecks: 121 cases, 0 failed (`round12-v100-20261207-211220`). `ReleaseInventoryChecks --inspect dist1.0app 1.0.0` passed, ProductVersion 1.0.0 (`{validation}elease-1.0.0inspect-v100.json`). Corpus 30/30 unchanged; tl4 scan 0 lines.
- **Not done:** no installer built, nothing signed, nothing pushed. The tag is local.

## Round 99 on Windows: dialogs open focused on their first control, and Diagnostics, Prior session and Recovery work on a fresh install (Claude Code, Windows)

- **Why:** the final to-do list's section 3 live UI Automation run, 2026-12-07, on Screen 1 (Jason allowed it). Findings: `{validation}\section3-live\FINDINGS-S3-LIVE.md`. The first sweep (round 98 build) opened 34 dialogs on a copy of the round 72 course and found two defects:
  - 22 of the 31 dialogs that opened put keyboard focus on the dialog window itself, so a screen reader read only the title and Tab was needed to reach any control. Course metadata, the four Add shape dialogs, New variable and Rename trigger already focused a control.
  - `%LOCALAPPDATA%\StoryCanvas` does not exist until recovery snapshots are turned on (they are off by default). Diagnostics then failed with "Choose the existing app-owned StoryCanvas/Session directory.", and Recovery and Prior session showed the same kind of developer message in the error banner.
- **App:**
  - `DialogFocus` (new): a class handler on `Window.Loaded`, registered once from `MainWindow`. For an owned window it waits until Input priority, after the dialog's own Loaded handlers, and moves focus to the first tab stop only if focus is still not on one of its controls.
  - Diagnostics reads the prior-session marker only when the Session folder exists (as it already did for Recovery).
  - Prior session review treats a missing Session folder as "No prior-session marker is available for review."
  - Recovery shows "No recoverable copies are available yet. Turn on Recovery snapshots in the status bar to keep verified copies while you edit." when the Recovery folder does not exist. No folder is created.
- **Tests:** TramaRamo.NewProjectChecks 81/0 with two new checks: "Diagnostics, Prior session and Recovery work before their app-data folders exist (round 99)" and "An owned dialog opens with focus on its first control unless it chose one itself (round 99)". All 13 TramaRamo WPF suites and ReleaseInventoryChecks (30/0) passed (`round12-r99a`; ArrangementChecks and AuthoringChecks rerun with their fixture suites in `round12-r99c` and `round12-r99b`). App build 0 warnings.
- **Live re-check on the round 99 build:** sweeps of the round 72, bananas and dice copies reached 32 of the 44 dialog classes. Every one opened with focus on a control, closed with Escape, and had no unnamed, duplicate or dump-like names. Diagnostics opened; Recovery and Prior session showed their message. Course copies unchanged.
- **Full run before the change (round 98 commit `503ce77`):** all 34 suites passed (`round12-full98-20261207-164245`, 1,697 cases; the 800 PackageWriterChecks rows the case parser counts as FAIL are the same as in the round 82 full run). Corpus 30 of 30 unchanged; personal-path scan 0.

## Round 98 on Windows: font scale from the slide size (D5), and answers with no feedback layer go on (Claude Code, Windows)

- **Why:** the final to-do list's section 2 Storyline checks, run 2026-12-07 on Screen 1 (Narrate had Screen 2; Jason said Screen 1 could be used). Results: `storyline-roundtrip\r82acc\R82-SECTION2-RESULTS.md`.
  - **D5:** Storyline's Font Size box shows stored FontSize × max(1, min(width / 720, height / 540)) of the slide size, whatever `UseNewFontScaling` says. Measured on new TramaRamo courses at 1280×720, 720×540, 1024×768, 1920×1080, 1920×540, 720×405, 540×720 and 720×720, and on legacy corpus copies at 1000×750, 960×540, 900×500 and 720×405 (the 1000×750 course's own text too). The old rule (4/3 when the flag is true, else 1) was right only at 720-high slides.
  - **Round 96:** in Storyline's preview of the bananas game, a correct answer whose Correct reference names a deleted layer goes straight to the next question. The preview stayed.
- **Core:**
  - `ComputeFontScale(width, height)` = max(1, min(width/720, height/540)); 1 for a missing or non-positive size. Every caller (create, format, paste, rendering, clipboards) already goes through `FontScale`.
  - `StoryPreviewQuestion.NextSlidePartName`: the next slide of the question's regular scene (`ResolvePreviewJumpDestination`), or empty.
  - `TrySubmitAnswer`: when the graded result has no feedback layer and no Submit-bound jump left the slide, the preview goes on to that next slide (`StoryPreviewGrade.AdvancedToSlideName`). On a scene's last slide, or in a question bank, it stays as before.
- **App:** the answer's status and log wording moved into `GradeText`; a result that went on reads "Graded 6 as correct; with no feedback layer for this result, went on to 6 x 1 = ?."
- **Corpus (read-only probe on copies, `storyline-roundtrip\r82acc\logs\r98-nofb-probe.txt`; originals unchanged):** 11 bananas questions now go on after a correct answer; no other course has a result without feedback. Six courses now report font sizes × 1.25 (900×675: PirateWars, Sample Quiz Modules 1 and 8) or × 1.389 (1000×750: shootout and its backup, Sample Quiz Module 3), as Storyline shows them.
- **Storyline re-check with the round 98 Core (`r93cover\cores\r98`, F926ACD0...):** boxes written at 40 and 24 show 40 and 24 in a new 720×540 course, a new 1000×750 course and a legacy 1000×750 corpus copy (`storyline-roundtrip\r82acc\logs\r98-d5-read.txt`).
- **Tests:**
  - PackageHistoryChecks: the D5 check rewritten, "Font sizes use Storyline's Font Size box units: stored × max(1, min(width/720, height/540)) whatever the flag ... (round 98)": the flag false or absent keeps 4/3 at 1280×720; nine slide sizes; 40 on 1000×750 stored as 28.8; paste from 1280×720 to 720×540 keeps the shown size. New: "A graded answer whose result has no feedback layer goes on to the next slide ... (round 98)" (no Correct layer, a deleted one, a wrong answer with Incorrect stays, the scene's last slide stays). The round 96 near-miss check now expects the advance with `Jump` null.
  - TramaRamo.NewProjectChecks: "The preview words a graded answer that went on to the next slide ... (round 98)".
- **Measured on fresh scratch copies:** InitialStateChecks 54/0, TramaRamo.InitialStateChecks 10/0, ProjectCreationChecks 24/0, TramaRamo.NewProjectChecks 79/0, PortableClipboardChecks 18/0, TramaRamo.ImageResourceChecks 41/0, ObjectCreationChecks 41/0, TextAuthoringChecks 44/0, ObjectClipboardChecks 45/0, TramaRamo.DesktopChecks 24/0, TramaRamo.FlowChecks 18/0, TramaRamo.CreationChecks 7/0 (`round12-r98a-20261207-092609`, where PackageHistoryChecks was 181/1 on the round 96 near-miss assertion), then PackageHistoryChecks 182/0 (`round12-r98b-20261207-093420`). 0 compiler warnings. Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:**
  - Storyline's own rendering of text on 900×675 and 1000×750 slides was read from the Font Size box, not measured as glyph height.
  - A question with no feedback in a question-bank draw: the preview does not run draws, so it stays.
  - New courses still open in Storyline only after its "previous version" Upgrade prompt (app.xml names TramaRamo 1.0.0.0); a product decision for Jason.

## Round 97 on Windows: Else branches on player-button and slide-start jumps (Claude Code, Windows)

- **Why:** the final to-do list's optional round 97, Else branches on click jumps. Survey (`survey-r97.py`, and a search of every corpus XML part for any "else" element or attribute): the corpus holds no Else branch. They come only from TramaRamo's own editor (round 72, `SetTriggerElse`), which gives one to any conditional base-slide navigation trigger. The preview already ran an Else on timeline-end jumps to the next or previous slide (round 72); it refused every other trigger that had one.
- **Core:**
  - `StoryPreviewElseJump` (trigger id, kind, destination) and `TrySplitElse`: a trigger's Else in the round 72 form (`ValidateNavigationTrigger`, checked on a copy without the player-trigger edit list, group and copiedG) whose branch is a closed unconditional Jump to slide. The branch's operand `boolVal="True"` from Storyline's save is set aside. The parent is read without the branch and without the frame actionG it adds. An Else outside that form leaves the trigger out, as before.
  - `StoryPreviewPlayerButtonJump.Else` and `StoryPreviewSlideStartJump.Else`. `Press` runs the Else when the button's conditions do not hold (`StoryPreviewPlayerButtonResult.ElseTaken`). A slide's start runs its jump's Else the same way (`StoryPreviewSlideStartResult.ElseTaken`), under the same 16-jump loop guard.
- **App:** the log and status say when an Else ran and where it went.
- **Corpus:** coverage by trigger id is identical to round 96 (`r93cover` `coverage-r97.out.txt`: 3003 of 3807); originals unchanged.
- **Tests:**
  - PackageHistoryChecks, "The preview runs the Else branch the editor gives ... (round 97)". The editor adds a Score == 4 condition and an Else to slide Three to a Next-button trigger: at Score 3, Next runs the Else to Three; at 4, Next goes to Two; the project is unchanged. No Next with: a condition on the Else, a disabled Else, an Else jump of an unknown kind. The same on a slide-start jump.
  - NewProjectChecks, "The preview log words an Else branch that ran ... (round 97)".
- **Measured on a fresh scratch copy:**
  - PackageHistoryChecks 181/0 (`round12-r97c-20261206-213037`).
  - TramaRamo.NewProjectChecks 78/0, ImageResourceChecks 41/0, DesktopChecks 24/0 and FlowChecks 18/0 (`round12-r97d-20261206-213159`).
  - 0 compiler warnings. Corpus 30 of 30 unchanged; personal-path scan 0 lines. (Run r97a stopped at a test compile error, r97b at a test fixture whose slide ids were not GUIDs; both fixed in the test.)
- **Not covered:**
  - Storyline's built-in Next trigger (edit list, group "next") cannot take an Else in the editor, so its Else was tested in the user spelling only.
  - An Else to a named slide on a timeline-end jump: the relative-navigation plan still leaves that trigger out (round 72).
  - Else branches on object or layer triggers: the editor does not write them, and no Storyline capture shows their form.

## Round 96 on Windows: quiz submit triggers, and Submit-bound jumps at submit (Claude Code, Windows)

- **Why:** the final to-do list's round 96 item, about 200 `submitInteraction` triggers (125 slide, 72 object) that the preview never named. Survey (`survey-r96.py`): all 197 are enabled, unconditional OnClick with `actSubType="next"` and an `<interaction submitG>` naming the question, in Storyline's native data sequence. The player Submit's frame `actionG` is the same id in every course; Storyline files its internalEdit Submit under `group="next"`. Besides the Selected-conditioned actions (round 36), the bananas game's 24 question slides bind a conditional Jump to slide to Submit: when NumberCorrect reaches 5, it goes to the end slide.
- **Core:**
  - `StoryPreviewQuestion.Submits` (`StoryPreviewQuestionSubmit`: trigger id, object id and name, order): the closed triggers that submit the question. The slide's player Submit (`IsPlayerButtonTrigger`, group "none" or "next") or a base-slide object's click (a custom Submit button). Other data children must be inert; a `sldLayer showG` left from an earlier Show layer action is accepted (the shootout games' and Sample Quiz Module 3's 30 buttons).
  - `StoryPreviewQuestion.SubmitJumps`: the slide's closed Jump to slide triggers bound to the player Submit (`SubmitBinding`), without object-state conditions. Reading stops at the first bound trigger the preview does not run.
  - `TrySubmitAnswer` runs the choice's submit actions and the jumps in list order. The first jump whose conditions hold leaves the slide, after the values are committed; the bound triggers after it do not run. The answer is graded and its feedback shown only when the player Submit comes before that jump. `StoryPreviewGrade.Jump` names it.
- **App:** the answer's status and log line say where the Submit's jump went.
- **Corpus probe** (`r96submit`, on copies):
  - Questions 153: submitted by the player Submit 122, by a button 31, by nothing found 0. Submit jumps 24 (all conditional).
  - Bananas game (`logs` `jumps-r96`): with NumberCorrect at 4, the right answer adds 1 and jumps to "Slide 3"; at 3 it stays; a wrong answer shows Incorrect. Originals unchanged.
  - Coverage by trigger id (`r93cover`, core r96): 2826 → 3003 of 3807. Slide OnClick submitInteraction 122 of 125, object 31 of 72 (the other 41 submit kinds of question the preview does not grade), slide OnClick jumpToSlide cond 24 of 24.
- **Tests:** PackageHistoryChecks, "Each gradable question records the triggers that submit it ... (round 96)".
  - The player Submit and the bound jump are read. The right answer adds 1 and the jump listed before Submit leaves the slide without feedback; a wrong answer shows Incorrect and stays. A jump listed after Submit runs after the feedback. The project is unchanged.
  - A Submit button with a leftover Show layer id is read; without a player Submit no jump runs.
  - No Submit with: another interaction, a condition, another subtype, a leftover hide id, another group. No jump with: an unrun bound trigger before it, another binding, an object-state condition.
- **Measured on a fresh scratch copy:**
  - PackageHistoryChecks 180/0 (`round12-r96a-20261206-211038`).
  - TramaRamo.NewProjectChecks 77/0, ImageResourceChecks 41/0, DesktopChecks 24/0 and FlowChecks 18/0 (`round12-r96b-20261206-211213`).
  - 0 compiler warnings. Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:**
  - What Storyline does after a Submit whose result has no feedback layer. The bananas game's correct answers name a deleted Correct layer, and Storyline may go to the next slide; the preview stays on the slide. Added to the final to-do list's Storyline checks.
  - That Submit-bound triggers fire only from Submit, in list order, and that a jump stops the rest. Read from the records and the usual Storyline rule; not checked in Storyline.
  - A custom Submit button's click on the canvas: the preview's answer buttons stand for choice plus Submit.
  - The 41 object Submit triggers on question kinds the preview does not grade (free-form pick-one, the battleship game, Sample Quiz Module 7).

## Round 95 on Windows: Continue buttons on quiz feedback layers run in the preview (Claude Code, Windows)

- **Why:** the final to-do list's round 95 item, actions on layer objects (about 146 hide-layer clicks and 144 jumps). The corpus probe (`r95layer`) found three things that kept those objects from being clicked at all:
  1. On 35 question slides (the bananas game's 24, Sample Quiz Module 1's 11), the slide's own OnClick triggers made `SlideAllowsBaseObjectClicks` refuse every object of the slide. All 35 are bound to the player's Submit button: their frame `actionG` equals the slide's Submit trigger's (`survey-r95b.py`).
  2. On the Jeopardy game's and Sample Quiz Module 2's 20 question slides, a trigger of the Correct layer's Continue button carries a `copiedG` naming the Incorrect layer's button, which made that button a trigger target.
  3. Those Incorrect layers' Hide this layer (`actSubType="me"`) carries a leftover `<sldLayer hideG>` naming the Correct layer; the battleship game's 14 name nothing on the slide. The layer reader refused them.
- **Core:**
  - `SlideAllowsBaseObjectClicks` skips a slide OnClick trigger whose single frame `actionG` equals the one Submit trigger's (`SubmitBinding`, `FrameBinding`; null with no or several Submit triggers).
  - `IsTriggerTarget` ignores `copiedG` on `trig` and `elseTrigger` elements; it is provenance only.
  - `TryClosedLayerAction` accepts a Hide this layer whose `hideG` is any GUID. One that is not the owner's own layer is marked `StoryPreviewObjectLayerAction.LeftoverTarget`, and `ClosedObjectClickOwners` runs it only when the same click then leaves the slide by an unconditional, unblocked jump. The editor's action list (`GetObjectNumberActions`) still leaves such a hide out.
- **Corpus probe** (`r95layer`, on copies):
  - Click owners 580 → 635 (on layers 522); with a jump 455; with a layer hide 350.
  - Layer-object hideSubSlide 350 of 353, jumpToSlide 412 of 453. The 41 left are Sample Quiz Module 1's Next jumps from question-bank slides, which the preview does not resolve.
  - Walks: the bananas game's wrong answer, Continue hides the layer and goes Next to the next question; Sample Quiz Module 1, Continue hides the layer; the Jeopardy game, a right answer adds to TOTAL (200, 600) and jumps to "Quiz Game!", a wrong one jumps there with TOTAL unchanged. Originals unchanged.
  - Coverage by trigger id (`r93cover`, core r95): 2580 → 2826 of 3807.
- **Tests:** PackageHistoryChecks, "Slide triggers bound to the player's Submit button no longer block object clicks ... (round 95)".
  - With a Submit-bound slide trigger, the slide's object, the Correct Continue (named by a copiedG) and the Incorrect Continue (leftover hideG, then a jump) are all click owners.
  - After the Incorrect feedback is shown, its Continue hides the layer and jumps to slide Two; the project is unchanged. The editor does not list the leftover hide.
  - Still refused: a slide trigger bound to another action; two Submit triggers; a leftover hide with no jump after it (that Continue is not an owner).
- **Measured on a fresh scratch copy:**
  - PackageHistoryChecks 179/0 (`round12-r95a-20261206-205118`).
  - TramaRamo.NewProjectChecks 77/0, ImageResourceChecks 41/0, DesktopChecks 24/0 and FlowChecks 18/0 (`round12-r95b-20261206-205259`).
  - 0 compiler warnings. Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:**
  - What Storyline hides for a leftover `hideG`; the preview only runs it when the click then leaves the slide, where either reading ends the same. Not checked in Storyline.
  - Whether Submit-bound triggers really fire only from Submit; read from the records, not checked in Storyline. Running them at submit is round 96.
  - Layer OnStart Move (60), OnMediaComplete showSubSlide (6), jumpToFileUrl, exitProject and restartProject.

## Round 94 on Windows: older-declaration sounds in the preview, and answers that replay their click sound (Claude Code, Windows)

- **Why:** the coverage probe's next-largest group was 120 click-to-play triggers (OnClick `playMedia`). All of them sit on quiz answer radios, in the Jeopardy game and in Sample Quiz Module 2, each replaying a short click sound on its slide.
  - Looking into them showed that the preview's media timeline held no corpus audio at all. Every corpus sound is declared the way older Storyline versions save it: `<audio g type bytes>` in story.xml, with no `<media>` entry and no checksum. The audio inventory required both.
- **Core:**
  - `StoryProject.GetAudioInventory()` (`StoryMediaInventory.cs`) also links a sound whose asset has exactly one older `<audio>` declaration. The link requires that exactly one of the slide's audio relationships holds a media part of exactly the declared byte count. It also requires that no other audio part of the slide carries the name Storyline gives the sound's file ("R" + the sound's name).
    - Survey (`survey-r94d.py`): the size link is unique for 551 of 754 corpus sounds. It agrees with the file name in all but 2 of those 551 cases; those 2 are refused.
    - The `<media>`-with-checksum path is unchanged, and the preview's media timeline is its only consumer.
  - `StoryPreviewQuestionChoice` gains `PlaysSoundId` and `PlaysTriggerId`. A choice gets them when its radio's trigger list holds exactly one trigger: an enabled OnClick Play media of a sound (`actSubType="audio"`, `<audio playG>`) with no conditions and inert data children.
  - `StoryPreviewSession.TrySubmitAnswer` then plays that sound from its start at the preview's current time, when it is one of the slide's base media intervals. `MediaTimelineState` reads the moved interval, `PlayedSounds` lists the sounds played on this visit, and each visit clears them. `StoryPreviewGrade.PlayedSound` names the sound.
- **App:** the answer's log line adds "(played sound X)".
- **Corpus probe** (`r94media`, on copies):
  - Audio inventory 0 → 547 sounds; media intervals 31 → 578.
  - 120 answer radios play a sound, and all 120 sounds are in the plan.
  - Walks: on the Jeopardy game and Sample Quiz Module 2, answering at 3 s restarts the 159 ms click from 0. It is Active 80 ms later and Ended 480 ms later. Originals unchanged.
  - Coverage by trigger id (`r93cover`, core r94): 2460 → 2580 of 3807. Object OnClick playMedia is now 120 of 120.
- **Tests:** PackageHistoryChecks, "Sounds declared the older way ... (round 94)".
  - The older declaration links by size.
  - The answer's sound waits for its timeline start, then plays from 0 when the answer is submitted. The other answer plays nothing, and the project is unchanged.
  - No link with: a different declared size; two audio parts of that size; or a part named for the sound that is not the one of that size. A stray audio part of another size does not block the link.
  - No play with: a second trigger on the radio; a condition; or a play of something that is not a sound of the slide.
- **Measured on a fresh scratch copy:**
  - PackageHistoryChecks 178/0 (`round12-r94a-20261206-203024`).
  - TramaRamo.NewProjectChecks 77/0, ImageResourceChecks 41/0, DesktopChecks 24/0 and FlowChecks 18/0 (`round12-r94b-20261206-203156`).
  - 0 compiler warnings. Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:**
  - The 4 other Play media triggers: 2 layer start, 1 slide state change and 1 slide-list click.
  - Play media on ordinary click owners (none in the corpus), and Pause or Stop media.
  - The 203 sounds whose size is not unique on their slide. The bananas game's 4 byte-identical files are among them.
  - What Storyline does when the click comes before the sound's own timeline start. The preview plays it at the click and no longer at its start; not checked in Storyline.
  - The preview's clock still stops at the base timeline's end even if a played sound runs past it.

## Round 93 on Windows: the preview's player Previous button (Claude Code, Windows)

- **Why:** the round 93 coverage probe (`r93cover`) found that the preview ran 2081 of the corpus's 3807 enabled triggers. The largest group it did not run was 391 slide-list OnClick jumps, nearly all of them Storyline's own player Previous triggers.
- **Core:** `StoryPreviewNextButton.cs` renamed to `StoryPreviewPlayerButtons.cs`. Round 92's Next types become player-button types: `StoryPreviewPlayerButton { Next, Previous }`, `StoryPreviewPlayerButtonJump` (with `Button`) and `StoryPreviewPlayerButtonResult`.
  - `StoryProject.GetPreviewPlayerButtonJumps()`: at most one per button per base slide, under the same rules as round 92. Exactly one enabled trigger for that button on the slide's own list; a closed Jump to slide; no layer trigger for that button; the slide does not hide the button (`navData/@prev` or `@next` = "false"). `GetPreviewNextButtonJumps()` filters it.
  - Storyline stores the Previous trigger as an `OnClick` `jumpToSlide`/`prev` named "Previous", with the navigation edit list, `group="none"`, `NavigationIntent="Previous" NavigationState="Button, Gesture"` (or neither), and `frame actionG` equal to the trigger's own id. Only that self-bound spelling counts as the button. Any other slide-list OnClick names no clicked object and is not read.
  - `StoryPreviewSession`: `StoredPlayerButtonJumpCount`, `CurrentPlayerButtonJump(button)`, `CanPress(button)`, `CanPressPrevious`, `Press(button)` and `PressPrevious()`. Round 92's Next members are kept.
- **App:** a Previous button sits between Back and Next ("Player Previous button", TabIndex 214; Next is 215 and Close 216). It is enabled when the slide has a Previous jump the preview runs. Both buttons log through `PreviewSessionWindow.PlayerButtonPhrase`, for example "Previous button on X: Previous slide: Y".
- **Corpus probe** (`r93prev`, on copies):
  - 364 Previous-button jumps in 15 courses, all to the previous slide and none conditional. The 13 left out of the 377 sit on question-bank draw slides or on slides that break one of the rules above. Next-button jumps are unchanged at 354.
  - Walks on copies: Module 1 runs back 36 slides from its last, Module 3 55, the bananas game 9, and Sample Quiz Module 4 2. Originals unchanged.
  - Coverage (`r93cover`, counted by trigger id) rose from 2081 to 2460 of 3807. Slide-list OnClick jumps went from 0 of 391 run to 377 of 391.
- **Tests:**
  - PackageHistoryChecks, "The preview's Previous button runs the slide's own player Previous trigger ... (round 93)". With the slides in the order Two, One, Previous on One goes to Two. It is offered only there, Back is offered after it, and the project is unchanged; the older spelling without navigation attributes is read too. Previous is not offered when the slide hides it, when the frame is bound to another action, under another trigger name, with a layer Previous trigger, with two Previous triggers, or with intent Next.
  - Round 92's Next check still passes through the kept wrappers.
  - TramaRamo.NewProjectChecks: the log wording check now also covers Previous ("Previous button on Slide 6: Previous slide: Slide 5").
- **Measured on a fresh scratch copy:**
  - Focused: PackageHistoryChecks 177/0 (`round12-r93a-20261206-200239`).
  - TramaRamo.NewProjectChecks 77/0, TramaRamo.ImageResourceChecks 41/0, TramaRamo.DesktopChecks 24/0 and TramaRamo.FlowChecks 18/0 (`round12-r93b-20261206-200337`).
  - 0 compiler warnings. Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:**
  - Player button triggers on question-bank draw slides.
  - Layer-level player triggers.
  - The timeline-end jumps (353), which the preview's automatic advance covers but which the probe does not count by id.
  - Storyline Previous behaviour that differs from a jump to the previous slide in the list (for example after a branch). Storyline's player may follow its own history there; not checked.

## Round 92 on Windows: the preview's player Next button (Claude Code, Windows)

- **Why:** the preview had no player Next button, so the 354 corpus slides whose player Next button carries their navigation (the CMM 125 modules, the bananas game's question slides, sample quiz results slides) could only be left through the slide list or an on-slide button.
- **Core:** new `StoryPreviewNextButton.cs`.
  - `StoryProject.GetPreviewNextButtonJumps()`: one per base slide at most. The slide's own list holds exactly one enabled `OnNextButtonClick` trigger; it is a closed Jump to slide (`TryClosedJumpTrigger`, conditions mapped); no layer of the slide has an enabled `OnNextButtonClick` trigger of its own; and the slide does not hide the player's Next button (`navData/@next="false"`; without `navData` the player's default applies).
  - Storyline's built-in Navigation spelling is read through a normalised copy: `name="Navigation"`, `group="next"`, its fixed `edit` list, and `NavigationIntent="Next" NavigationState="Button, Gesture"` (or neither, or `Unspecified`/`None`). `frame actionG` (the same id, 0ec0db78-..., on all 423 corpus Next triggers and 353 timeline-end jumps) is set aside as the player-action binding, as on the quiz Submit actions.
  - `StoryPreviewSession`: `StoredNextButtonJumpCount`, `CurrentNextButtonJump`, `CanPressNext`, `PressNext()` (runs the jump when its conditions hold; the destination's start actions run as on any visit; Back returns).
- **App:** a Next button beside Back ("Player Next button"), enabled when the slide has a Next jump the preview runs; the log says "Next button on X: Next slide: Y" or why it stayed (`PreviewSessionWindow.NextButtonPhrase`).
- **Corpus probe** (`r92next`, on copies): 354 Next-button jumps (1 to a named slide, none conditional) in 14 courses; earlier counts unchanged. Walks on copies: Module 1 runs 19 slides by Next, Module 3 55, the bananas game's face slides 7, and Sample Quiz Module 1's results slide goes back to Slide 1. Originals unchanged.
- **Tests:**
  - PackageHistoryChecks: "The preview's Next button runs the slide's own player Next trigger (Storyline's Navigation spelling), with conditions; near misses offer no Next (round 92)": the corpus spelling goes to the next slide, Back is offered, no Next on a slide without one, project unchanged; a Score >= 5 condition stays at 3 and runs at 5 (older spelling without navigation attributes). Not offered: a slide hiding Next, a layer with its own Next trigger, two Next triggers, another navigation intent, a non-jump action, a disabled trigger.
  - TramaRamo.NewProjectChecks: "The preview log words what the player Next button did ... (round 92)".
- **Measured on a fresh scratch copy:** focused: PackageHistoryChecks 176/0 (`round12-r92a-20261206-194546`); TramaRamo.NewProjectChecks 77/0, TramaRamo.ImageResourceChecks 41/0, TramaRamo.DesktopChecks 24/0, TramaRamo.FlowChecks 18/0 (`round12-r92b-20261206-194712`); 0 compiler warnings. Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:** Next triggers on question-bank draw slides (`bankSld`, the dice game's 47), which no preview reader takes; a Previous button (no `OnPrevButtonClick` triggers in the corpus; Back covers history); layer-level Next triggers; Storyline settings that lock the player's Next until the timeline ends.

## Round 91 on Windows: the preview runs a slide's own start Show layer actions (Claude Code, Windows)

- **Why:** results and game slides in the corpus pick one layer by a score when the timeline starts (the bananas game's question slides by NumberCorrect and WhistleNeeded, a sample quiz's results slide by score, the dice Board's StartOver by IncorrectAnswers). The preview showed none of them.
- **Core:** new `StoryPreviewSlideStartLayers.cs`.
  - `StoryProject.GetPreviewSlideStartLayerShows()`: per slide, all or nothing. Every enabled OnStart Show layer on the slide's list must be closed (the click Show layer's native or reduced spelling on OnStart; a regular layer of the slide that the preview can show, not quiz feedback, with no OnStart trigger of its own) and have conditions the preview maps. Every other enabled OnStart trigger before the last show must be a start Change state the preview runs; a show that tests an object state also needs every start Change state before the first show.
  - `StoryPreviewSession`: `StoredSlideStartLayerShowCount`; the slide start runs the shows after the start Change state actions and before the start variable actions, reading the values as the visit began, on copies committed with the states. `StoryPreviewSlideStartResult.LayerChanges` lists what they showed.
  - Preview-only readings of older saves (the condition editor stays exact; section A item 5 asks Storyline to confirm):
    - a value comparison with a stale non-zero `varG2`, alone (bananas slide 3, Sample Quiz Module 1 slide 3) or echoed as the `shapeState`'s object (round 87's leftover state test, the bananas game's WhistleNeeded True/False tests), is read with both at their empty defaults;
    - a start Show layer's operand may carry an old action's fields (the dice StartOver show's `time="PT4S"`, `boolVal="False"`), by round 84's layer-end leftover rule.
- **App:** the preview log's slide-start line adds " then showed layer X (hid ...)" (`PreviewSessionWindow.StartLayersPhrase`), and the status adds " Showed layer X.".
- **Corpus probe** (`r91startlayers`, on copies): 221 start shows on 27 slides (bananas 218 on 25, dice 1, sample quiz 2); start jumps 1, click owners 492, click jumps 384, variable-change state changes 50, slide-start state changes 51, all as before. Play on copies: bananas NumberCorrect 0/1/2 shows zero/one/two right (Failure on slide 3, Success at 5); sample quiz score 5 Failure, 7 Success; dice IncorrectAnswers 3 shows StartOver, 0 none. Originals unchanged.
- **Tests:**
  - PackageHistoryChecks: "The preview runs a slide's own start Show layer actions whose conditions hold ... (round 91)": Show Pass if Score >= 5 (with the leftover state test), Show Retry if Score < 5, then Add 1. Score 3 shows Retry alone and ends at 4; Score 5 shows Pass alone and ends at 6; nothing without the opt-in; project bytes, dirty and undo unchanged. Near misses not run: a layer with its own start trigger, an earlier Add, a condition on an unknown variable, an operand that opens a page, a layer the slide does not have.
  - TramaRamo.NewProjectChecks: "The preview log words the layers a slide's start Show layer actions showed ... (round 91)".
- **Measured on a fresh scratch copy:** focused: PackageHistoryChecks 175/0 (`round12-r91a-20261206-182547`); TramaRamo.NewProjectChecks 76/0, TramaRamo.ImageResourceChecks 41/0, TramaRamo.DesktopChecks 24/0, TramaRamo.FlowChecks 18/0 (`round12-r91b-20261206-182740`); 0 compiler warnings. Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:** start shows on layers' own lists, and slides whose other start triggers the preview does not run; quiz results slides comparing built-in Results variables (not tracked by the preview).

## Round 90 on Windows: Play resumes a layer that plays past the base end (Claude Code, Windows)

- **Why:** round 84's leftover. The preview window enabled Play only before the base timeline's end, so a layer shown near the end and paused while it still played past the end could not be resumed; only Seek (which stops at the base end) or showing the layer again moved the clock.
- **Core:** `StoryPreviewSession.CanPlay`: paused, and the clock is before the session's own limit (the base end, or the end of a visible layer's timeline that still plays past it, as `Advance` already used since round 83).
- **App:** the Play button follows `CanPlay`.
- **Tests:**
  - PackageHistoryChecks: "Play resumes a layer that still plays past the base timeline's end after a pause ... (round 90)": a 3 s layer shown 1 s before the end, played 1.5 s and paused offers Play; resumed, it plays to its end (2 s past the base end), queues its end once, and Play is no longer offered; not offered while playing or at the base end with no layer.
  - TramaRamo.NewProjectChecks: "The preview window offers Play again when paused past the base end while a layer still plays ... (round 90)". With the old Play line put back, this check fails and no other does (`round12-r90revert-*`); the fix was then restored.
- **Measured on a fresh scratch copy:** focused: PackageHistoryChecks 174/0 (`round12-r90a-20261206-171909`); TramaRamo.NewProjectChecks 75/0, TramaRamo.ImageResourceChecks 41/0, TramaRamo.DesktopChecks 24/0, TramaRamo.FlowChecks 18/0 (`round12-r90b-20261206-172310`); 0 compiler warnings. Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:** the Seek slider still ends at the base timeline's end, so the part of a layer that plays past it cannot be scrubbed.

## Round 89 on Windows: the preview runs a slide's "when variable changes" Change state actions (Claude Code, Windows)

- **Why:** round 84's leftover ("when variable changes" triggers are not run). A read-only survey (`round12-scripts\survey-r89.py`, `survey-r89b.py`; outputs beside them) found 50 such triggers in the corpus, all Change state actions on the dice game's Board's own list: 44 move the piece picture to the square PiecePosition names (1 to 43, then "44plus" at 44 or more), 6 show the die face RandomNumber names. The die layers ("Die-Random Num 1" to "6") add their number to PiecePosition when they start, which the preview already ran, so the piece never moved. The same survey found 275 Next-button jumps, all unconditional and 273 of them to the next slide, so the player's Next button was left as it is.
- **Core:**
  - `GetPreviewVariableChangeStateChanges()` (`StoryPreviewVariableChangeStates.cs`): a base slide's "when variable changes" Change state actions are read when every enabled such trigger in the slide's document is on its own list, closes like a start Change state (`TryClosedStateChangeTrigger`, which now accepts a non-zero `varChangeG` on that event and nothing else new), maps its conditions, and watches a user variable the preview tracks. All or nothing per slide. Those actions change no variable, so they cannot set off one another.
  - `StoryPreviewSession` runs them, in source order and each when its conditions hold, after every action that changes a watched variable on the current slide: slide-start actions (reported with the start's state changes, before its start jump reads the states), a click (its layers' start actions included, before a conditional click jump reads the states), a value set by hand, a layer shown by hand or as quiz feedback, and a submitted answer (undone with the values when the feedback layer is refused). They run once per action with the final values; Storyline runs them as each value changes, so a value changed and changed back within one action runs nothing here. A value set to itself runs nothing. Results queue as `StoryPreviewVariableChangeResult` (at most 100; `DrainVariableChangeResults`).
  - The preview reads a Number value comparison without a leftover `strVal1` (all 44 PiecePosition conditions keep "Blue"; the Board's 3 start Change state conditions keep "Red"), as round 85 did for a leftover `boolVal`. The condition editor's own mapping stays exact.
- **App:** the preview log adds "When PiecePosition changed: Picture 3 to 5" (at most three state changes), and the status bar says how many objects changed state.
- **Corpus (read-only probe on copies, `r89varchange\logs`; originals hashed unchanged):** 50 variable-change state changes read, all on the dice Board (`corpus-r89.out.txt`). Click owners 492 and click jumps 384, unchanged; slide-start state changes 51 (battleship 48 as in round 85, the dice Board's 3 now read). Played on a copy (`dice.out.txt`): showing "Die-Random Num 3" by hand adds 3 to PiecePosition and moves the piece to square 3; RandomNumber 5 by hand shows die face 5; PiecePosition 44 moves the piece to "44plus"; 44 again runs nothing. Round 88's start jump still stays at 0 and goes to "Congratulations!" at 44 (`dice-r88-probe-on-r89.out.txt`).
- **Tests:**
  - PackageHistoryChecks: "The preview runs a slide's own "when variable changes" Change state actions ... (round 89)". Main case: the slide start's Add 1 (Score 3 to 4) makes Cell A Hit (condition with a leftover `strVal1`); a click's Add 1 (to 5) makes it Miss; Completed True by hand makes it Normal; Score 4 by hand makes it Hit; 4 again and 7 (no condition holds) record nothing; another slide runs none; project bytes unchanged. Near misses: a variable-change trigger that is not a Change state, one on an object's own list, a zero or untracked watched variable, a state the object lacks, a disabled trigger.
  - TramaRamo.NewProjectChecks: "The preview log words what a slide's "when variable changes" Change state actions did ... (round 89)".
- **Measured on a fresh scratch copy:** focused: PackageHistoryChecks 173/0 (`round12-r89b-20261206-170952`); TramaRamo.NewProjectChecks 74/0, TramaRamo.ImageResourceChecks 41/0, TramaRamo.DesktopChecks 24/0, TramaRamo.FlowChecks 18/0 (`round12-r89c-20261206-171153`); 0 compiler warnings. Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:**
  - "When variable changes" triggers of other kinds (variable actions, jumps, layers), on layers or on objects: none in the corpus. A slide with any of them runs none of its variable-change actions.
  - A change state set by a variable-change action does not set off "when state changes" triggers (1 in the corpus, not run).
  - Storyline has not confirmed that it ignores the leftover `strVal1` on a Number comparison (handoff section A, item 7).
  - The questions path and a layer shown as quiz feedback are covered by code review only, not by a check.

## Round 88 on Windows: the preview runs a slide's own start jump, with conditions (Claude Code, Windows)

- **Why:** round 87's leftover. The preview ran only OnEnd slide jumps, so the dice game's Board never reached its win slide ("Jump to next slide if PiecePosition >= 44", the last of its OnStart triggers).
- **Core:**
  - `GetPreviewSlideStartJumps()` (`StoryPreviewConditionalClicks.cs`): a base slide's start jump is read when it is the last enabled OnStart trigger on the slide's own list and the only OnStart jump there, and it closes like a click jump (`TryClosedJumpTrigger`, shared with round 85's `TryClosedClickJump`; Next, Previous or a named slide, never the slide itself; conditions on variables and object states, AND or OR). Every earlier enabled OnStart trigger must be one the preview runs (a closed Number, True/False or Text start action, or a closed state change), a Show layer whose layer has no start triggers of its own, or a Change state when the jump tests no object state.
  - `StoryPreviewSession`: with `RunStoredSlideStartActions` on, the jump's conditions are tested after the slide's start actions commit, against the values they set. A taken jump navigates (and so runs the destination's own start). After 16 start jumps in a row the next is not taken and the result says so. The result record gained `StartJump`, `StartJumpTaken` and `StartJumpNote`; the session caps start jumps at 512 (`StoredSlideStartJumpCount`).
- **App:** the preview log appends " then Next slide: X", or " (stayed: ... runs only when ...)", or the loop note; the status bar adds "Its start jump went to X." The new condition-wording overload is named `TermsPhrase`, so round 85's reflection on `ConditionPhrase` stays unambiguous.
- **Corpus (read-only probe on copies, `r88start\logs`; originals hashed unchanged):** 1 start jump in the 30 courses, the dice Board's, conditional. Visit 1 stays on the Board (PiecePosition 0); after PiecePosition is set to 44 by hand, the next visit's start takes the jump to "Congratulations!". Click owners 492 and click jumps 384, unchanged from round 85.
- **Tests:**
  - PackageHistoryChecks: "The preview runs a slide's own start Jump to slide, with conditions, after the slide's start actions ... (round 88)". Main case: Show layer, Add 1, then "Next slide if Score >= 5": Score 3 + 1 stays; set to 4 by hand, 4 + 1 = 5 takes the jump; not run without the opt-in; project bytes unchanged. Loop: two slides whose start jumps lead to each other give 17 results, the last stopped with a note. Near misses: an action after the jump, two start jumps, an earlier conditional variable action, a Show layer whose layer has its own start trigger, a disabled jump, a jump to the slide itself.
  - TramaRamo.NewProjectChecks: "The preview log words a slide's start jump ... (round 88)".
- **Measured on a fresh scratch copy:** focused: PackageHistoryChecks 172/0 (`round12-r88c-20261206-163624`); TramaRamo.NewProjectChecks 73/0, TramaRamo.ImageResourceChecks 41/0, TramaRamo.DesktopChecks 24/0, TramaRamo.FlowChecks 18/0 (`round12-r88e-20261206-164145`); 0 compiler warnings. Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:**
  - The bananas game's 13 OnClick slide-list jumps: a slide-list OnClick record does not name the clicked object (`frame actionG` is a generic stamp), so the preview cannot tell which click runs them. Needs a Storyline capture (handoff section A, item 7).
  - The dice Board's three start Change state actions are still not run: their Number conditions keep a leftover `strVal1="Red"`. The start jump is read past them because it tests no object state.
  - Start jumps on layers, and OnStart jumps that are not last on the list.

## Round 87 on Windows: conditions on slide trigger lists that mix navigation with other trigger kinds (Claude Code, Windows)

- **Why:** handoff item C5. The round 79 survey found 14 corpus slides (13 in the bananas game, 1 on the dice game's Board) whose own trigger list holds a conditional jump beside triggers of other kinds. Condition editing required a list of navigation triggers only, so all 14 stayed read-only.
- **Survey (read-only, `round12-scripts\survey-r87.py`, `survey-r87b`, `survey-r87c`; outputs beside them):**
  - The other kinds: show layer 118, change state 53, adjust variable 46, submit 13, play media 1. Thirteen of the jumps are OnClick, one OnStart.
  - Three further blockers sat under the mixing:
    - Each of the 14 jumps keeps `varChangeG` in its `other` block, naming the condition's own variable: what is left when a "when variable changes" trigger's event is changed.
    - Seven of the bananas conditions are value tests that keep a former object-state test: `varG2` and the `shapeState`'s `shapeG` name the same id, which is no variable and no object on the slide.
    - Both courses store variables in an older 7-attribute form (g, verG, name, dataType, val, type, `propPath=""`), with no random or empty-if-zero fields. The condition editors accepted only the 8- and 11-attribute forms, so no condition in those courses was ever editable.
- **Core:**
  - `SplitPassengers` (`StoryTriggerOrdering.cs`): on the condition and Else paths, triggers that are not Jump to slide or scene stay in the list as passengers. A passenger needs only one mapped user identity and one data block; it is not read further and never changed, and its ids join the uniqueness check. Ordering, renaming and deleting keep the strict list, because moving a jump past other triggers changes what runs.
  - Navigation data may carry a `varChangeG` that is a non-zero GUID; it is kept as stored.
  - `IsLeftoverStateTest`: a Number value test may keep a former state test, `varG2` equal to an Equals-Normal `shapeState`'s `shapeG`, non-zero and not the tested variable. It is kept as stored. Such a condition is not offered a variable comparison, which is refused.
  - `ClosedConditionVariables` accepts the older 7-attribute variable record as a plain non-random user variable. The record is only read.
- **Corpus (read-only probe on copies, `r87mixed\logs`; originals hashed unchanged):**
  - The dice game's Board ("PiecePosition >= 44" among 56 triggers) is now editable: the probe changed the literal and added an Else, and Undo restored the slide's bytes exactly (`edit-r87.out.txt`). Before: 0 editable conditions in the corpus (`corpus-base.out.txt`); after: 1 (`corpus-r87.out.txt`).
  - The 13 bananas slides stay read-only. Storyline duplicated those slides and kept their condition ids: each id appears five times on each of 24 slides. TramaRamo refuses a condition id shared with another owner, because whether Storyline links the copies is not known (handoff section A).
  - The dice game's 48 "Draw from Question Bank" slides are question-bank draws, not mapped slides.
- **Tests:** PackageHistoryChecks: "Conditions and Else on a slide list that mixes navigation with other trigger kinds, Storyline's leftover watch and state-test fields, and older variable records ... (round 87)".
  - Main case: list the condition, edit its literal, add a True/False condition and an Else, then Undo each exactly. Other triggers stay byte-equal and the leftovers stay; reordering is not offered; the variable comparison is refused.
  - Near misses: a non-user trigger beside the jump; a watch that is not a GUID, or is zero; a state test naming another object, or a state other than Normal; a stale `varG2` equal to the variable; an older variable with random bounds or a non-empty `propPath`.
- **Measured on a fresh scratch copy:** focused: PackageHistoryChecks 171/0 (`round12-r87a-20261206-161830`); TramaRamo.NewProjectChecks 72/0, TramaRamo.ImageResourceChecks 41/0, TramaRamo.DesktopChecks 24/0, TramaRamo.FlowChecks 18/0 (`round12-r87b-20261206-162000`); 0 compiler warnings. Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:**
  - The preview still runs only OnEnd slide jumps, so the dice Board's OnStart win jump and the bananas OnClick jumps do not run in it.
  - Storyline has not been shown an edit next to these leftovers.
  - Mixed lists on layers get the same treatment, but no corpus layer was checked for it.

## Round 86 on Windows: a screen-reader sweep of every dialog (Claude Code, Windows)

- **Why:** handoff item C4. Round 73 checked the main window and round 74 audited 34 dialogs it builds directly. Ten dialogs were never swept: CropPictureDialog, GroupPositionDialog, GroupBoundsDialog, the four recovery dialogs (selection, cleanup, trash, prior session), and the Text, True/False and variable comparison condition dialogs.
- **Sweep:** in process, through automation peers, so the real mouse, keyboard and foreground are never taken. The round 74 audit became a shared `AuditDialog` in NewProjectChecks.
  - Kept from round 74: a title, a readable name on every focusable control, and list items that read as their display text.
  - New: no two focusable controls read the same name; no focusable control has zero size; a visible Cancel or Close button answers Esc; every enabled focusable control is reached by Tab (WPF's own Tab walk, `TabSequence`).
  - `Set()` now wraps every `Func<TDialog, bool?>` dialog seam a check installs, so each dialog the checks open through the main window is swept once, in the state the check builds, before the check sees it. This covers the recovery and condition dialogs with their real fixtures.
  - Crop and the two group dialogs are built directly (a `StoryGroup` filled by reflection).
  - A final check fails if any `Window` class in the app (other than MainWindow) was never swept, or if a seam sweep found a defect.
- **Found and fixed:** the preview window had no way to close it from the keyboard: no Cancel or Close button, so Esc did nothing. It now has a Close button (Tab index 214, after Back) with `IsCancel`, named "Close preview", with help text saying it closes the preview (Esc) and leaves the course unchanged.
- **Found, not a defect:** WPF's internal Tab walk, run on a window that was never activated, skips the text part of an editable ComboBox (the state text font family box). Live Tab reaches it. The check exempts only that case.
- **Clean:** the other 43 dialogs had no unnamed or type-name controls, no duplicate names, no zero-size controls, and all answer Esc.
- **Tests:** NewProjectChecks: "Every dialog is swept for screen-reader names, duplicate names, Esc and zero-size controls, including those the checks open through their seams (round 86)". It also opens a preview and checks that its Close button is named, mentions Esc, and closes the window. The round 74 check now runs the stricter shared audit.
- **Measured on a fresh scratch copy:** focused: TramaRamo.NewProjectChecks 72/0, TramaRamo.ImageResourceChecks 41/0, PackageHistoryChecks 170/0, TramaRamo.DesktopChecks 24/0, TramaRamo.FlowChecks 18/0 (`round12-r86f-20261206-160053`), 0 compiler warnings.
  - r86a found only the preview Esc defect.
  - r86b added the Tab check. It flagged the editable ComboBox, and a seam sweep of NewProjectDialog failed inside WPF's Tab walk. Seam sweeps now skip the Tab walk when it throws; round 74 still walks that dialog directly.
  - r86c did not compile (a `\n` escape lost in a heredoc). r86d and r86e were diagnostic runs.
  - Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:** a live UI Automation run against the desktop (this sweep is in process); the first focused control when each dialog opens; whether names and help text read well aloud; message boxes from `MessageBox.Show`, which are the system's own.

## Round 85 on Windows: the preview runs object click jumps with conditions, and a slide's start Change state actions (Claude Code, Windows)

- **Why:** the 8 conditional object click jumps in the corpus were left out of the preview (handoff item C3). A read-only survey (`round12-scripts\survey-r85.py`, `survey-r85b.py`) found all 8 on the battleship game's Gameboard. Each grid cell jumps to its question only while the cell is Normal (`trigCond dataType="state"` with `shapeState op="eq" name="Normal"`). The board's own "when the timeline starts" triggers set the cells to Misfire or Hit by Number conditions (A2 equals 0 or 2, and so on), and back to Normal when Retry is True. The preview ran neither, so no cell on the board was clickable in it.
- **Core:** new `StoryPreviewConditionalClicks.cs`.
  - `TryMapPreviewConditions` reads one condition group (AND or OR, at most 8 conditions). Each condition is a variable condition the condition editor maps, or an object state condition: one object of the same slide, one of its states or Normal, `op="eq"`. A state condition on an object with Hover, Down, Selected or Visited is refused, because what Storyline sees at click time is not known.
  - Older saves leave `boolVal` on a Number comparison (all 24 Number conditions on the board's start triggers). The preview reads it without that field; the condition editor's own mapping stays exact.
  - `TryClosedClickJump` takes those conditions. It also accepts the shape fields left by a former Change state action (7 of the 8 cell jumps keep `setStateG` and `setStateName="Hit"`) and the default browser options on the operand. A conditional jump runs only as the owner's last trigger.
  - `GetPreviewSlideStartStateChanges` reads a base slide's OnStart Change state triggers, with conditions. A slide contributes only when every one of them is closed, and every slide-start variable action the preview runs comes after them in source order.
  - `IsTriggerTarget` no longer counts three kinds of reference as targeting the owner: a state condition (it only reads), a `setStateG` left on a non-Change-state action, and a slide-start Change state the preview runs.
  - `StoryPreviewSession`:
    - When slide-start actions are on, each visit runs the start Change state actions first, in source order, each when its conditions hold, then the variable actions. The start result lists the state changes.
    - A click's conditional jump is checked after the click's other actions. One that does not hold stays on the slide and is reported as `JumpNotTaken`.
    - Layer-end conditions use the same evaluator (`PreviewConditionsHold`).
- **App:** the preview window logs a slide start's state changes ("[states: Rectangle Normal to Hit]"). It logs a click whose jump does not hold as "(stayed: Jump to A2 runs only when Rectangle is Normal)". A click owner's note says "Then it jumps to A2 when Rectangle is Normal."
- **Corpus (read-only probes on copies, `r85click\logs`; originals hashed unchanged):**
  - Click owners rise from 476 to 492 and jumps from 376 to 384. Battleship goes from 4 owners to 20, 8 of them conditional, with 48 start state changes. No other course changes (`corpus-r84.out.txt` against `corpus-r85b.out.txt`).
  - On the Gameboard (`battle.out.txt`), a Normal cell jumps to its question. After A2 is set to 2 by hand, the next visit's start turns that cell to Hit, and clicking it stays on the board. An untouched cell still jumps.
- **Tests:**
  - PackageHistoryChecks: "The preview runs object click jumps with conditions on object states or variables, and a slide's start Change state actions with conditions ... (round 85)". Near misses: `neq`, an unknown state, a Hover object, a trigger after a conditional jump, an unmapped variable, a start action after a variable action.
  - NewProjectChecks: "The preview window words a click jump's conditions ... (round 85)".
- **Measured on a fresh scratch copy:** focused: PackageHistoryChecks 170/0, TramaRamo.NewProjectChecks 71/0, TramaRamo.DesktopChecks 24/0, TramaRamo.FlowChecks 18/0, TramaRamo.ImageResourceChecks 41/0 (`round12-r85c-20261206-153830`), 0 compiler warnings. Run r85a used wrong suite names and ran nothing. Run r85b failed both new checks: the Core check opened the preview on the slide it then navigated to, so no new visit started; the window check called an internal method directly instead of by reflection. Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:**
  - Else branches on click jumps; conditions on click actions other than jumps.
  - Start Change state actions on layers.
  - State conditions on objects with Hover, Down, Selected or Visited.
  - The battleship question slides that set A2 and the other cell variables are not checked here; set them by hand.
  - Whether Storyline ignores the leftover `boolVal` was read from the records, not checked in Storyline.

## Round 84 on Windows: preview controls to set a variable or show or hide a layer by hand (Claude Code, Windows)

- **Why:** round 83 read all 288 of the dice game's layer-end actions, but the game still could not play end to end in the preview: its die roll is set by a JavaScript trigger (`Math.random` into `SetVar("RandomNumber")`) and its die layers are shown by an OnMediaComplete trigger, and the preview runs neither.
- **Core:** new `StoryPreviewManualControls.cs` on `StoryPreviewSession`.
  - `ManualVariables` lists every tracked variable (Number, then True/False, then Text, each by name).
  - `TrySetVariableByHand` sets one in transient state: a finite invariant number, True or False in any case, or text up to 4,096 characters. A wrong form or an unknown name changes nothing. No trigger runs because of it.
  - `ManualLayers`, `TryShowLayerByHand` and `TryHideLayerByHand` work on the current slide's regular layers. A show hides the other layers when the layer says so, runs its closed start actions and plays its timeline, so its round 83 end actions run when it ends; shown past the base timeline's end, the clock starts. Quiz feedback layers are refused (they have their own buttons). A hide by hand runs no end actions.
  - `TryShowQuizFeedback` now shares the commit step (`CommitShowLayer`) with the show by hand.
- **App:** the preview window has a "By hand: set a variable, or show or hide a layer" panel (Tab indexes 8 and 9, after the media rows): a variable list, a value box (Enter sets it) and Set value; a layer list for the current slide with Show layer and Hide layer. Each control has a name and help text; each change is logged as "By hand: ...", and a value of the wrong form says what to type.
- **Corpus (read-only probe on a copy, `r84manual\logs\probe.out.txt`; original hashed unchanged):** on the dice game's Board, setting RandomNumber to 3 and showing "Die-Random Num 3" by hand three times runs its start actions (NumQuestionAttempted 0 -> 1 -> 2 -> 3, PiecePosition 0 -> 3 -> 6 -> 9) and, when the 3 s layer ends, hides it and jumps to the draw slide for that attempt (slide4, slide5, slide6; all 47 draw slides are named "Draw from Question Bank 1").
- **Tests:** PackageHistoryChecks "Preview controls set a tracked variable or show or hide a regular layer by hand ... (round 84)"; NewProjectChecks "The preview's by-hand panel sets a tracked variable and shows or hides a layer ... (round 84)".
- **Measured on a fresh scratch copy:** focused: PackageHistoryChecks 169/0, TramaRamo.DesktopChecks 24/0, TramaRamo.FlowChecks 18/0, TramaRamo.ImageResourceChecks 41/0 (`round12-r84a-20261206-084642`), TramaRamo.NewProjectChecks 70/0 (`round12-r84c-20261206-085303`; r84a and r84b failed on a wrong test expectation, a new layer does not block the base slide, and on a preview window the failed test left open), 0 compiler warnings. Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:** the Play button stays disabled past the base end while a layer plays and the clock is paused; "when variable changes" triggers are not run.

## Round 83 on Windows: the preview runs a layer's own timeline-end actions (Claude Code, Windows)

- **Why:** a layer's "when the timeline ends on this layer" triggers (Hide this layer, Jump to slide) were authored since round 79 but listed as not run in the preview. The corpus has 288 of them, all in the dice game: each of its six die layers ends with Hide this layer and then 47 jumps, each conditioned on NumQuestionAttempted equals k.
- **Core:** new `StoryPreviewLayerEnd.cs`.
  - `GetPreviewLayers` reads each layer's timeline length (its stored `tmCtx/@dur`, else its minimum, extended to its last object's end) and its closed end actions. Those are OnEnd triggers that hide the layer itself or jump to next, previous or a specific slide of a regular scene, in the reduced form or Storyline's native one. Conditions must be ones the condition editor maps. There is no Else branch, and no script, link or email in the operand.
  - The dice game's leftover operand fields (`time="PT2S"` on jumps; `varG`, `op`, `dblVal` on hides) are accepted only here. Its older 7-attribute variable records are read through `ClosedStoredVariables`.
  - `StoryPreviewSession`:
    - The clock runs past the base timeline's end while a visible layer still plays.
    - Layer ends are queued once each, and `DispatchLayerTimelineEnds` runs them in source order: the hide hides; the first jump whose conditions hold navigates and stops.
    - A seek past a layer's end runs nothing. A layer shown again ends again, and showing one after the clock stopped at the end restarts it.
- **App:** the preview window dispatches layer ends on each tick, logs "Layer X ended; hid it; jumped to Y", and shows "(a layer is still playing)" past the base end.
- **Corpus (read-only probe on a copy, `r83layerend\logs\probe-wt2b.out.txt`):** all 6 dice layers now read 1 hide + 47 conditional jumps (288 actions), with nothing left unrun. End to end the chain still needs the die roll, which comes from a JavaScript trigger and an OnMediaComplete show the preview does not run.
- **Test:** PackageHistoryChecks "The preview runs a layer's own timeline-end actions ... (round 83)". It covers the dice spelling, the clock past the base end, hide-only, a seek past the end, the first true jump winning, and four near misses (script, Else, disabled, a hide naming another layer).
- **Measured on a fresh scratch copy:** focused: PackageHistoryChecks 168/0, TextAuthoringChecks 44/0, TramaRamo.AuthoringChecks 8/0, TramaRamo.DesktopChecks 24/0, TramaRamo.FlowChecks 18/0, TramaRamo.ImageResourceChecks passed, 0 compiler warnings (`round12-r83c-20261205-201602 (also r83a, r83b)`). Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered yet (Storyline, only when Jason is away):** whether Storyline ignores `time` on a jump operand.

## Round 82 on Windows: new courses are written entirely by TramaRamo; the bundled Storyline-saved template is gone (Claude Code, Windows)

- **Why:** until round 81 `StoryProject.CreateNew` copied `src/TramaRamo.Core/Resources/BlankCourse.template.zip`, an empty course Storyline 3.20 had saved, and only regenerated its ids and first slide. It shipped Storyline's own masters and layouts (Clean, Classic, Modern; 17 layouts with feedback buttons), its 62 KB player settings, a feature manifest, a thumbnail and a slide image. Jason decided on 2026-12-05 that TramaRamo ships none of that.
- **Core:** new `StoryNewCourseParts.cs` authors every part: story.xml (3 built-in player variables, one scene, TOC, default question bank, defmgs), one Content master "TramaRamo" with layouts "Blank" and "Blank, cream background" (so Apply Layout has a choice), one Feedback master with a "Blank" (role Blank) layout, TramaRamo's palette as the colour scheme and Arial as the font, a "TramaRamo" theme, view properties, empty default styles, app.xml, a summary without thumbnails, and core properties. No playerProps, featureManifest, thumbnail or media. Only the format's names, "nothing set" defaults and fixed built-in ids (shared master/layout `layoutG`, the 3 player-variable ids) follow Storyline. The zip and its EmbeddedResource are removed; `StoryProjectCreation.cs` keeps the atomic write and structure check.
- **Tests:** PortableImageResourceChecks "New courses are written entirely by TramaRamo: no bundled template, images, player settings or other application's names (round 82)" and TramaRamo.ImageResourceChecks "A new course carries no images or slide thumbnails" replace the two checks that read the template's JPEGs. InitialStateChecks now plants the Hover reference that the template's feedback buttons used to supply; PackageHistoryChecks' theme-colour test skips masters a course does not have.
- **Measured on a fresh scratch copy:** full run 34/34 suites, 1,983 checks passed, 0 failed, app build 0 warnings (`round12-r82full2-20261205-193137`). Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered yet:** Storyline acceptance of a round 82 course (open, add a slide and a layer, Save As). It runs only when Jason says he is away from the machine (round 81 incident). If Storyline needs a player-settings part, the fix is a TramaRamo-written minimal one, not the old file.
- **Docs:** `docs/new-project-template-origin.md` rewritten.

## Round 81 on Windows: Change state click actions name the target object, as Storyline writes them (Claude Code, Windows)

- **Found while preparing the Storyline capture** (read-only survey `round12-scripts/survey-r81.py` -> `survey-r81.out.txt`): in all 199 corpus Change state actions (6 courses), `shape/@setStateG` is the id of the target **object** (106 rect, 73 pic, 20 char) and `@setStateName` one of its states; none names a state element. Round 52 had read setStateG as a state element's id, so the Core read none of them and wrote a form Storyline does not use. 20 of them set a picture with no stored states that starts Hidden to its built-in Normal state (multiple_dots shows its pictures that way).
- **Core** (`StoryPreviewObjectStates.cs`, `StoryObjectNumberActionAuthoring.cs`, `StoryPreviewStoredNumberActions.cs`): `TryClosedStateChange` reads setStateG as the object id (exactly one element with that id, one state list holding exactly one state of that name, any state element kind, so a character's `charState` counts); an object with no stored states accepts only Normal. `GetObjectStateChoices` offers each uniquely named state of each uniquely identified object on the slide, plus Normal for an object without states that starts Hidden or Disabled; Create and Update write the object id. The preview tracks an object without stored states when a Change state action targets it. `IsTriggerTarget` no longer drops a click owner that an enabled, unconditional click Change state names in setStateG (the preview tracks those states and stops clicks on Disabled or Hidden objects); any other reference still drops it.
- **Measured on copies of the 6 corpus courses** (`storyline-roundtrip/r81cap/logs/corpus-states-old-vs-new.out.txt`, `corpus-states-core3.out.txt`; originals hashed unchanged): Change state clicks the preview runs 0 -> 80 (multiple_dots 40, SL360-JEOPARDY 20, Sample Quiz Module 2 20); listed for editing 0 -> 88 (those plus 8 in the battleship game, whose owners also hold unmapped actions); click owners in JEOPARDY and Sample Quiz Module 2 20 -> 40 each.
- **Tests:** PackageHistoryChecks "Change state click actions name the target object in setStateG, as every corpus action does: read, listed, offered, written and run, including a character's states and a Hidden object's built-in Normal, and near misses are not (round 81)" (source `round12-scripts/t81.cs.txt`); the round 35 and round 52 Change state tests now use the object id.
- **Measured on a fresh scratch copy:** PackageHistoryChecks 167/0, NewProjectChecks 69/0 and FlowChecks 18/0 (round12-r81c-20261205-183156, no warnings). Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered yet:** Storyline 3.130's save spelling of a Change state action, and how Storyline treats round 52's state-element form (`storyline-roundtrip/r81cap/courses/R81-oldwriter.story`); the capture waits for an idle machine (the 15 s input guard). Built-in Hidden or Disabled targets on objects without stored states (no corpus evidence) stay unmapped.
- **Part 2: Storyline 3.130's own save** (`storyline-roundtrip/r81cap/`). Opening a work copy of multiple_dots in Storyline 360 3.130 showed the legacy "Upgrade / Not Now" prompt; Not Now returns to the start screen, Upgrade saves the upgraded course over the work copy (Storyline also writes a "- SL2 Backup" beside it). That upgrade save is kept as `native-saves/R81-md-upgrade-save.story` and is itself a native 3.130 save: all 40 Change state actions now carry `NavigationIntent="Unspecified" NavigationState="None"` on data, `setstateop="ass"` on the shape (with `stateLst/dropLst/intersectLst/stopIntersectLst/hoverLst` children), `positiveCompletion="true"` and the random trio at defaults on the operand, and a no-op `<SeekTimeline target="00000000-...">` before frame (`xml/changestate-3130.txt`). `TryClosedStateChange` now accepts that form (any other setstateop, or a seek with a real target, is still a near miss); reading the upgrade save: Change state clicks run 0 -> 40 (`logs/read-upgrade-save.out.txt`). The round 81 test gained the 3.130 variant and 2 near misses. Measured on a fresh scratch copy: PackageHistoryChecks 167/0, TramaRamo.NewProjectChecks 69/0 and TramaRamo.FlowChecks 18/0 (round12-r81d-20261205-190006); corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Incident (Save As):** the next step, a Save As of a second course, waited for 15 s of idle input, but Jason started typing just after Storyline took the foreground and his text reached the Save As name box. Our script read the box back, saw another app in front, and stopped before typing; the dialog was closed with WM_CLOSE, nothing was saved, and Storyline was quit without a prompt (`logs/INCIDENT-r81-saveas.md`). A 15 s idle window is not proof that the person has stepped away, so Storyline steps now wait until Jason says he is away. Round 52's old-form course (`courses/R81-oldwriter.story`) is still untested in Storyline.

## Round 80 on Windows: object click jumps and Show/Hide layer actions as Storyline 3.130 saves them (Claude Code, Windows)

- **Survey** (read-only, `round12-scripts/survey-r80.py`, `survey-r80b.py`): every OnClick Jump to slide, Show layer and Hide layer trigger in Storyline 3.130's own saves (`storyline-roundtrip/**/native-saves`) carries the 3.130 spelling: NavigationIntent/State, `setstateop="ass"` on the shape, positiveCompletion and useRandom/randomMin/randomMax at their defaults on the operand, and a no-op SeekTimeline before the frame. The Core read none of them, so a course's click actions went unmapped in the preview and read-only in the object action editor once Storyline had saved it.
- **Core** (`StoryPreviewStoredObjectJumps.cs`, `StoryPreviewLayers.cs`, `StoryPreviewStoredNumberActions.cs`): the click jump and layer action readers accept that spelling through two shared checks (`IsInertClickDataChild`, `IsInertClickOperand`); a random range, a real seek, another setstateop and a frame naming an Else action stay unmapped.
- **Measured on Storyline's saves** (`storyline-roundtrip/r80-clicks`, read-only on copies, originals hashed unchanged): the round 79 Core read 0 click jumps and 0 layer actions in the 43 native saves; this Core reads 52 jumps (all 13 jump owners in each of 4 saves) and 6 layer actions (all in 2 saves), with 0 actions left unrun.
- **Tests:** PackageHistoryChecks "Object click jumps and Show or Hide layer actions in Storyline 3.130's own save spelling are read and listed as native, and near misses are not (round 80)".
- **Measured on a fresh scratch copy:** PackageHistoryChecks 166/0 (round12-r80b-20261205-164754, no warnings), NewProjectChecks 69/0 and FlowChecks 18/0 (round12-r80-20261205-164125). Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:** Change state click actions in the 3.130 spelling (no Storyline save holds one yet, so the spelling of setstateop next to setStateG is uncaptured); no new Storyline session this round (the evidence is Storyline's existing saves).

## Round 79 on Windows: a slide layer's own timeline-end jumps, with conditions (Claude Code, Windows)

- **Survey** (read-only, `round12-scripts/survey-r79b.py`, `survey-r79c.py`): of 306 conditional triggers owned by objects or layers in the corpus, 282 are layer "when the timeline ends" Jump to slide triggers with one Number equals condition (layers that dispatch on a rolled value, up to 47 jumps each); 10 are layer start state changes on a True/False condition, 8 object click jumps and 6 object media-complete Show layer actions.
- **Core** (`StoryTriggerOrdering.cs`, `StoryTriggerNumberCondition.cs`): the trigger editors resolve a regular layer's own `trigLst` (a `sldLayer` the slide model maps) the same way as the slide's. Creating Next, Previous or destination jumps takes a `layerId` (they run when the layer's timeline ends, `OnEnd`); listing (`GetReorderableSlideTriggers(slide, layerId)`, `GetEditableNumberEqualsConditions(slide, layerId)`, null for every list) and every edit by trigger or condition id find the owning list. Number, True/False, Text and variable-comparison conditions, AND/OR groups and Else branches work on layer triggers; the layer's closed start actions keep their place. List edits (order, enable, rename, delete, add) now also work on lists whose triggers hold conditions, slide lists included, as long as every condition is in a mapped form; before, any condition made a list read-only. Each slide or layer list maps on its own, so one unmapped layer does not hide the others. Quiz feedback and result layers, and lists with unmapped conditions, stay read-only.
- **Flow map:** layer jumps were already mapped with their layer name and condition summaries. **Preview:** the base-slide timeline-end plans leave layer triggers out; the preview does not yet run a layer's timeline-end jumps.
- **Editor:** with a layer selected, the trigger panel lists, adds, orders, enables, renames and deletes that layer's jumps and edits their conditions (Add Next/Previous are named "... when this layer's timeline ends"); the base layer shows only the slide's own list.
- **Storyline:** checked both ways (storyline-roundtrip/r79rt, R79RT-RESULTS.md). Storyline 3.130 opened a TramaRamo course whose Details layer holds four conditional timeline-end jumps, an Else and a start action (courses/R79-layer-triggers.story, 2BCA20C5...), drew the layer's jumps in the story view, listed every layer trigger, condition, join and the Else in the Triggers panel (the disabled Previous struck through), and its Save As kept all of them (only its known normalizations: copiedG = layer g, NavigationIntent/State, a no-op SeekTimeline, setstateop, and four operand attributes). That save showed the Core read the layer's start action in 3.130's spelling as unmapped, which made the layer list read-only; fixed (below). TramaRamo then edited Storyline's own save (an OR Roll >= 4, Roll <= Target, a new layer jump to Welcome if Done = False); Storyline opened it, drew the new link, listed the edits, and saved them unchanged; the Core reads that second save fully. Earlier in the round one foreground switch sent keystrokes from another app into an open work copy (logs/INCIDENT-focus.md; never saved); the scripts now refuse to take the foreground unless input has been idle for 15 s.
- **Storyline 3.130 action form** (`StoryPreviewStoredNumberActions.cs`): an adjust-variable start action as Storyline 3.130 saves it (`setstateop="ass"` on the shape, positiveCompletion/useRandom/randomMin/randomMax at their defaults on the operand, a no-op SeekTimeline before the frame) is read as the native Number action, so lists holding it stay editable; a random range, a real seek or another setstateop is not. Test: PackageHistoryChecks "Slide-start Number actions in Storyline 3.130's own save spelling are read as native, and near misses are not (round 79)".
- **Tests:** PackageHistoryChecks "A regular layer's own timeline-end jumps are created, listed, ordered, renamed, enabled, deleted and given every mapped condition kind and an Else, apart from the slide's list, mapped by the flow map and undone exactly (round 79)"; NewProjectChecks "With a layer selected, the trigger panel adds, lists and deletes that layer's timeline-end jumps and conditions through accessible controls, apart from the base slide's, each change one Undo (round 79)".
- **Measured on a fresh scratch copy** (`round12-r79-focused4-20261205-135642`): PackageHistoryChecks 164/0, NewProjectChecks 69/0, FlowChecks 18/0. Corpus 30 of 30 unchanged; personal-path scan 0 lines. After the 3.130 fix (`round12-r79b-20261205-142214`): PackageHistoryChecks 165/0, NewProjectChecks 69/0, FlowChecks 18/0; corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:** running layer timeline-end jumps in the preview; object click jumps with conditions (8 in the corpus); layer start actions with conditions; corpus layers that share trigger ids across layers stay read-only; click jumps, layer actions and state changes in Storyline 3.130's save spelling still need the pre-3.130 forms.

## Round 78 on Windows: conditions that compare two variables, captured from and round-tripped through Storyline (Claude Code, Windows)

- **Capture** (Jason's go-ahead for Storyline checks this session; Storyline 360 3.130 on Screen 2; copies only; notes in `storyline-roundtrip/r78cap/R78-CAPTURE.md`): a course with six value conditions (Number = and >, True/False = twice, Text = and ≠ ignore case). In the Trigger Wizard a condition's "value" block switches to "Variable", and the chooser then offers only the user variables of the same type, without the tested one (plus built-ins). Storyline's save changed exactly two attributes per condition: `dataType="var"` and `varG2` = the chosen variable. The literal stays, stale (floatVal1, boolVal, strVal1), as do identities, op, andOr and a Text condition's empty `localizedValue1`.
- **Core** (`StoryTriggerVariableComparison.cs`, and the Number, True/False and Text mappers): a condition may compare its variable with a different mapped user variable of the same type, with that type's operators (six Number comparisons, four Text comparisons, True/False equality). Add (`AddVariableComparisonCondition`, writing the literal of an empty value test), switch a value test to a comparison the way the wizard does (`UpdateVariableComparisonCondition`), and switch back through the existing value edits, which now reset `dataType` and `varG2`. A comparison joins value conditions in the same AND or OR group. A second variable of another type, the variable itself, a random or built-in variable, or a True/False order stays read-only.
- **Storyline round trip** (`storyline-roundtrip/r78rt/R78RT-RESULTS.md`): a TramaRamo course with Number, True/False and Text comparisons (one switched from a value test, one switched back) opened in Storyline, which read every condition as written ("Score > variable Target", "Answer ≠ variable Expected") and saved all 7 unchanged. The Core then edited Storyline's save (one added comparison, one changed); Storyline read both, re-saved, and a copy reopened; the Core reads all 8 conditions in that save.
- **Preview:** comparison terms use the current value of both variables. **Flow map:** `Score > Target`, `Done == Flag`, `Answer == Expected (ignore case)`; a built-in or random second variable is summarized but not editable.
- **Editor:** "Add variable comparison..." on the selected trigger, "Add comparison to group..." (AND or OR) on the selected condition's trigger, and Edit opens `VariableComparisonDialog` for a comparison. Its operator and partner lists follow the first variable's type; variables are shown with their type, for example "Score (Number)".
- **Tests:** PackageHistoryChecks "Variable comparisons are written in Storyline 3.130's native form for every type and operator, listed, switched, edited, summarized, previewed and undone exactly (round 78)" (11 type/operator cases, 8 refusals, the captured spellings and 9 near misses); NewProjectChecks "Variable comparisons add, edit and join a group through accessible controls, the lists following the variable type, each change one Undo (round 78)".
- **Full run before the round** (`round12-r78-full-pre-20261205-122406`, the round 77 commit): 34/34 suites, 1,976/0.
- **Measured on a fresh scratch copy** (`round12-r78-focused3-20261205-130011`): PackageHistoryChecks 163/0, TramaRamo.NewProjectChecks 68/0, TramaRamo.FlowChecks 18/0. Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:** a True/False comparison with an operator other than equality (no capture); comparisons with built-in variables; conditions on slides whose lists mix trigger kinds.

## Round 77 on Windows: Text variable conditions, captured from and round-tripped through Storyline (Claude Code, Windows)

- **Capture** (Jason's go-ahead for Storyline checks this session; Storyline 360 3.130 on Screen 2; copies only; notes in `storyline-roundtrip/r77cap/R77-CAPTURE.md`): a course with 8 Text conditions in the one corpus spelling. In the Trigger Wizard a Text condition offers exactly four operators: "= (is equal to)", "= (is equal to - ignore case)", "≠ (is not equal to)", "≠ (is not equal to - ignore case)". Storyline's save stores them as `op` `eq`, `eqIgnore`, `noteq`, `noteqIgnore`, with the text in `strVal1` (XML-escaped; "(blank)" is empty) and otherwise the Number form.
- **Core** (`StoryTriggerTextCondition.cs`): `StoryTextComparison` and `StoryTextComparisons` (tokens, labels, evaluation); add, edit (variable, operator, text) and delete Text conditions on direct base-slide navigation triggers, alone or in the same AND or OR group as Number and True/False conditions (up to 8). Text is one line of at most 1,024 characters with no control characters or broken surrogates. Number-only and True/False-only edits refuse Text conditions (`IsText`, `IsNumber` on the condition item).
- **Storyline round trip** (`storyline-roundtrip/r77rt/R77RT-RESULTS.md`): a TramaRamo course with all four operators, a special-character text and a blank text opened in Storyline, which read every condition as written and saved them unchanged.
- **Found:** Storyline's save adds an empty `<localizedValue1 />` after the `shapeState` of every Text condition (only Text ones; the older corpus sample has none), which the first Core treated as outside the contract. **Fix:** it is accepted (exactly one, empty, attribute-free, after the state) and TramaRamo now writes it; on other condition kinds and in any other shape it stays read-only. The fixed Core then edited Storyline's save (one added, one changed Text condition); Storyline read both edits, re-saved, and a copy reopened; the Core reads all 8 conditions in that second save.
- **Preview:** the conditional navigation preview compares Text terms with the session's current Text values (ordinal; the ignore-case forms ignore case invariantly). **Flow map:** `Answer == "Yes"`, `Answer != "NO" (ignore case)`.
- **Editor:** "Add Text condition..." on the selected trigger, "Add Text to group..." (AND or OR) on the selected condition's trigger, and Edit opens `TextConditionDialog` (variable, comparison in Storyline's words, text) for a Text condition.
- **Tests:** PackageHistoryChecks "Text conditions are written in Storyline 3.130's native form for all four operators, listed, edited, joined, summarized, previewed and undone exactly (round 77)" (also the captured spellings and 11 near misses); NewProjectChecks "Text conditions add, edit and join a group through accessible controls, each change one Undo (round 77)". Round 71's "non-Number part" near miss now uses a Text condition with a second text, since a plain Text condition is mapped. Round 75's check adds that a `localizedValue1` on a True/False condition stays read-only.
- **Measured on a fresh scratch copy** (`round12-r77-focused2-20261205-121258`): PackageHistoryChecks 162/0, TramaRamo.NewProjectChecks 67/0, TramaRamo.FlowChecks 18/0. The first run (`round12-r77-focused-20261205-120701`) failed 2 checks, both test expectations (the round 71 near miss above, and a replace that also hit the shapeState's `op="eq"`). Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:** a full 34-suite run; Storyline's player semantics for ignore-case beyond ASCII (the preview folds case invariantly); Text conditions comparing two variables (`dataType="var"`).

## Round 76 on Windows: Storyline round trip of True/False conditions, and editing Storyline's own saves (Claude Code, Windows)

- **Storyline round trip** (Jason's yes; Storyline 360 3.130 on Screen 2; copies only; notes in `storyline-roundtrip/r76rt/R76RT-RESULTS.md`): a course written by the round 75 Core with `Completed = True AND Score = 5` and `Ready = False OR Completed = False` (one edited through UpdateTrueFalseCondition) opened; the trigger panel read both as written; Storyline's Save As kept all four `trigCond` records attribute for attribute; a copy of its save reopened. No error report.
- **Found:** the round 75 Core listed none of those conditions in Storyline's own save. Storyline's save adds (a) its 34 built-in variables, the 4 Text ones with an empty `<localizedValue />` (never on user variables, checked with a second capture); (b) `copiedG` on every trigger, equal to its owner's g (also 3,807 of 3,807 corpus triggers); (c) on navigation data `NavigationIntent`/`NavigationState`, `setstateop`, `positiveCompletion`, the random trio, a no-op `SeekTimeline` and a frame `actionG`. Any one of these closed condition editing, Else, trigger ordering or variable creation for the course.
- **Fix** (`StoryVariableCreation.cs`, `StoryTriggerNumberCondition.cs`, `StoryTriggerOrdering.cs`, `StoryTriggerElse.cs`): accept exactly those spellings (from the capture and a read-only survey of 2,066 corpus navigation blocks, `round12-scripts/dump-navdata.ps1`); state-setting shapes, variable-change watches, delays, browser options, a `copiedG` of another owner and a `localizedValue` with text or on a user variable stay read-only. Adding an Else keeps a frame's existing `actionG`.
- **Checked in Storyline:** the fixed Core opened a copy of Storyline's save, listed all four conditions, created a variable and added `Ready = True` to the AND group; Storyline read "and Ready = value True", saved it, and a copy reopened. The fixed Core reads that second save (5 editable conditions).
- **Corrects round 75:** the corpus's 253 True/False conditions gave the native form but stay read-only in TramaRamo (with either Core): corpus slides keep other trigger kinds (layers, media, states) in the same list, and condition editing still requires a closed list of navigation triggers.
- **Text conditions:** the corpus holds one Storyline-saved Text condition (`op="eq"`, the text in `strVal1`); not built this round.
- **Tests:** PackageHistoryChecks "Triggers and variable lists in Storyline 3.130's own saved form stay editable, and near misses stay read-only (round 76)".
- **Measured on a fresh scratch copy** (`round12-r76-focused2-20261205-103416`): PackageHistoryChecks 161/0, TramaRamo.NewProjectChecks 66/0 (the only suites that call these APIs). Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:** a full 34-suite run; editing conditions on corpus slides with mixed trigger kinds; Text conditions.

## Round 75 on Windows: True/False variable conditions (Claude Code, Windows)

- **Why this:** the remaining trigger work (mixed AND/OR, other Else actions, object or layer triggers) needs Storyline captures. A read-only survey of the corpus (`round12-scripts\dump-cond.ps1`) found 253 True/False conditions in 5 courses saved by Storyline itself, which TramaRamo could neither edit nor preview.
- **Native form** (from those saves): the same `trigCond` as a Number condition (13 attributes, empty `shapeState`), with `op="eq"`, `dataType="value"`, `varG` the True/False variable, `varG2` all zeros and `boolVal="True"` or `"False"`. Storyline leaves `floatVal1` stale (for example "2"); TramaRamo reads any finite value and writes "0". A lower-case `boolVal` stays outside the contract.
- **Core** (`StoryTriggerTrueFalseCondition.cs`): add, edit (variable and value) and delete True/False conditions on direct base-slide navigation triggers, alone or in the same AND or OR group as Number conditions (up to 8). Number-only edits (comparison, literal, variable change) refuse True/False conditions. The variable check is shared with Number conditions (`ClosedConditionVariables`).
- **Preview:** the conditional navigation preview evaluates True/False terms against the session's current True/False values; the flow map already summarized them ("Completed == true").
- **Editor:** "Add True/False condition..." on the selected trigger, "Add True/False to group..." (AND or OR) on the selected condition's trigger, and Edit opens the True/False dialog (`TrueFalseConditionDialog.cs`) for a True/False condition; its accessible name changes to match.
- **Tests:** PackageHistoryChecks "True/False conditions are written in Storyline's native form, listed, edited, joined with Number conditions, summarized, previewed and undone exactly (round 75)"; NewProjectChecks "True/False conditions add, edit and join a group through accessible controls, each change one Undo (round 75)".
- **Measured on a fresh scratch copy** (`round12-r75-focused2-20261204-210658`): PackageHistoryChecks 160/0, TramaRamo.NewProjectChecks 66/0 (the only suites that use conditions). Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not covered:** a Storyline round trip of a TramaRamo-written True/False condition (needs Jason's yes and Screen 2), and Text variable conditions.

## Round 74 on Windows: screen-reader names in the dialogs, and the test temp-folder leak (Claude Code, Windows)

- **Round 73 full run first** (`round12-r73-full-20261204-124141`): 34/34 suites; 1,970 checks passed, 0 failed; corpus 30 of 30 unchanged.
- **Dialog audit:** a new WPF check in NewProjectChecks opens 34 dialogs and windows and checks that every focusable control has a screen-reader name and that list items read as display text. Every control already had a name. List items of 12 types would have been read as record dumps or type names; each now returns its display text:
  - App: `AccessibleHtmlExportDialog.SlideChoice` and `.DescriptionRequest`, `FlowPortalTag`, and the `Choice` records of `RecoveryCleanupDialog`, `RecoverySelectionDialog` and `RecoveryTrashDialog`.
  - Core: `StoryAssessmentAnswerInventory`, `StoryCaptionCueTrackInventory`, `StoryApplicableSlideLayout`, `StoryPreviewQuestionChoice`, `StoryBlankSlideLayout`, `StoryNumberConditionVariable`.
- **Disk full:** the first full run of these changes failed 25 checks with "There is not enough space on the disk". `%TEMP%\StoryCanvasCourseOrganization` held 180 GB (53 run folders of fixture copies, about 3.4 GB each) because the course-organization suite never deleted its run folder; `%TEMP%\StoryCanvasHistoryChecks` held 39 GB from failed or interrupted PackageHistory runs. With Jason's yes, both folders' contents were deleted (only copies the suites made; originals untouched).
- **Fix:** `tests/course-organization/Program.cs` now deletes its own run folder when every case passes (guarded to stay under `%TEMP%\StoryCanvasCourseOrganization`) and keeps it on failure as evidence, as PackageHistoryChecks already did. After the rerun both temp folders were empty.
- **Full run** (`round12-r74-full2-20261204-141526`): app build 0 warnings and 0 errors; 34/34 suites; 1,971 checks passed, 0 failed (round 73's 1,970 plus the new dialog check; NewProjectChecks 65/0). Corpus 30 of 30 unchanged; personal-path scan 0 lines. `cases.js` still lists 800 PackageWriterChecks lines as "FAIL | undefined": a known misreading of that suite's log format, filtered by `run.sh`, also present in round 73.
- **Not covered:** real screen readers (NVDA, Narrator) on the dialogs.

## Round 73 on Windows: live UI Automation sweep of the editor (checklist L28) and its fixes (Claude Code, Windows)

- **Round 72 full run first** (`round12-r72-full-20261204-095900`): app build 0 warnings and 0 errors; 34/34 suites; 1,969 checks passed, 0 failed (round 69's 1,964 plus round 72's 5); corpus 30 of 30 unchanged.
- **Live sweep:** that build's `TramaRamo.exe` (SHA-256 `9F95237E…6642`) ran on Screen 2 on a byte copy of the round 72 round-trip course. Windows UI Automation from PowerShell 5.1 swept every on-screen control (names, duplicates, bounds) in Story View and the slide editor at 1440 × 900 and at the 1080 × 700 minimum, Tabbed through the window (40 stops, a closed cycle), and ran Save copy… to a new file. Scripts, logs, screenshots and `FINDINGS-R73.md` are in `round73-live\` in the validation folder.
- **Passed:** no duplicate names or zero-size controls; the minimum layout holds and the inspector scrolls; every enabled command was reached by Tab. Save copy… wrote a new 88,028-byte file, left the source unchanged, announced the new path and returned focus to the button.
- **Fixed:**
  - Slide tree items were announced as `System.Windows.Controls.TreeViewItem Header: Items.Count:0`. Each now has a name such as "01 Welcome", with ", changed" when the slide has unsaved edits.
  - Named the scene picker, slide tree, layer list, bottom and inspector tabs, the 8 zoom buttons (previously "-" and "+") and the 5 splitters.
  - List items whose types had no `ToString` were announced as record dumps, for example `LayerChoice { Id = …, Name = Layer B }`. These types now return their display text:
    - App: LayerChoice, ObjectChoice, RunChoice, MediaUseChoice, ObjectAccessibilityChoice.
    - Core: StoryTriggerOrderItem, StoryNumberEqualsConditionItem, StoryVariable.
  - The focusable stage and its object frames had no automation peer, so each of their 3 Tab stops was reported as the main window. New `StageAutomation.cs` adds `StageCanvas` ("Slide stage") and `StageObjectFrame` (name and stored kind, for example "Go, rect"). A re-check on the fixed build found a name on all 40 Tab stops.
  - Story View card tooltips said "Saved preview" on cards with no stored preview; they now say "No stored preview" (`FlowCardToolTip`).
  - The status-bar recovery checkboxes now Tab in on-screen order.
  - Save copy… now has help text naming what it writes and its Ctrl+S shortcut.
- **Left as is:** the recovery help text names "StoryCanvas application data", which is correct because the `%LOCALAPPDATA%` folder is still StoryCanvas. The Else route help shows the parent trigger id, from the core link summary that NavigationChecks reads.
- **Tests:** new WPF check in NewProjectChecks: "Editor lists, the slide tree, panes, splitters, zoom buttons and the stage have readable screen-reader names; recovery checks tab in visual order (round 73)".
- **Measured on fresh scratch copies:** 12 suites on fresh scratch copies, all passed (ArrangementChecks run after its ObjectArrangementChecks and GroupChecks fixtures) (TramaRamo.NewProjectChecks 64/0, PackageHistoryChecks 159/0, GroupChecks 45/0, TextAuthoringChecks 44/0, TramaRamo.AuthoringChecks 8/0, TramaRamo.CreationChecks 7/0, TramaRamo.DesktopChecks 24/0, TramaRamo.FlowChecks 18/0, TramaRamo.ImageResourceChecks 41/0, ObjectArrangementChecks 41/0, TramaRamo.ArrangementChecks 29/0). Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Checklist:** L28 is now `[x]` for the main editor. Not covered: the dialogs other than Save copy, and real screen readers.

## Round 72 on Windows: OR groups, Else branches and hiding a named layer (Claude Code, Windows)

- **What was asked:** after the Storyline capture (Jason's yes, 2026-12-04), "Yes, build them": OR groups of Number conditions, Else branches on conditional triggers, and choosing a named layer for Hide layer click actions.
- **Native spellings** (Storyline 3.130's own save, `storyline-roundtrip/r72-capture/R72-CAPTURE.md`): an OR join is `andOr="or"` on each condition after the first, which keeps `andOr="and"`; an Else branch is an `<elseTrigger>` inside the parent's `<data>`, just before its `<frame>`, which then carries `actionG`; hiding a named layer is `hideSubSlide` with `actSubType="spec"` and the layer's id in `sldLayer/@hideG`.
- **Core:**
  - OR: `StoryConditionJoin { And, Or }`. A condition group is all AND or all OR (the first condition always "and"); a mixed group stays read-only. `AddNumberEqualsCondition(..., join)`, `GetNumberEqualsConditionVariables(slide, trigger, join)` and `CanAddNumberEqualsCondition(..., join)` take the join; a two-condition group refuses the other join. Each listed condition carries `GroupJoin`. Deleting the first condition of an OR group writes "and" on the one that becomes first.
  - Else: `StoryTriggerElse.cs`: `GetTriggerElse`, `GetTriggerElseChoices`, `SetTriggerElse` (add, or change in place keeping its identities) and `DeleteTriggerElse`, each one Undo step. Only a base-slide Jump to slide trigger in Storyline's full data form whose conditions are all in the mapped Number form takes one; the branch is a Jump to slide (next, previous or a named slide). The last condition of a trigger with an Else cannot be deleted. `ValidateNavigationTrigger` reads the branch in exactly the captured form (Storyline's extra `copiedG` accepted) on the condition paths; ordering, renaming, enabling and deleting triggers still refuse any Else.
  - Hide a named layer: `StoryObjectHideLayerChoice`, `GetObjectHideLayerChoices` (the object's own layer first, then the slide's other regular layers it does not already hide), `CreateObjectHideLayerAction(target, choice)` (own layer "me", other layers "spec") and `UpdateObjectHideLayerAction`. A base object can now hide a layer. Hide layer actions are editable.
  - Preview: OR groups run when any condition holds (`AnyOf`); an Else jump to the next or previous slide runs when the conditions are false (`ElseAction`); a trigger whose Else jumps to a named slide contributes no rule. Named-layer hides run from base and layer objects.
  - Flow map: an all-OR group reads as its parts joined by " OR ".
- **Editor:** "Add OR condition...", "Add Else jump..." (relabelled "Change Else jump..." when the trigger has one) and "Delete Else" beside "Add AND condition..."; the AND and OR buttons follow the group's join. The Hide layer button is now "Add Hide layer click action..." with a layer dialog (`ObjectHideLayerActionDialog`), and Edit works on Hide layer actions. New dialog `TriggerElseDialog`.
- **Tests:**
  - Core (PackageHistoryChecks), new "OR groups of Number conditions and Else jumps ... (round 72)": the OR form, AND refused on an OR group, save and reopen, OR summary, `AnyOf` plan and preview navigation in 3 cases, deleting the first OR condition, exact Undo; Else refused without a condition, written in Storyline's form, listed, last condition kept, save and reopen, flow-map Else link, `ElseAction` plan and preview jump while the condition is false, change to a named slide in place, Storyline's `copiedG` readable, a branch without `actionG` read-only, delete and exact Undo. The round 71 read-only case is now a mixed AND/AND/OR group. The Hide layer check now expects a base object to be offered the named layer.
  - WPF (NewProjectChecks), new "A condition's trigger takes OR conditions and an Else jump through accessible buttons (round 72)"; the Hide layer check now goes through the layer dialog and expects Edit to be enabled.
  - NavigationChecks fixture (run by hand): an all-OR group reads "NumericValue == 5 OR NumericValue < 2".
- **Measured on fresh scratch copies:** 7 of 7 focused suites passed, 410 checks passed and 0 failed, 0 warnings and 0 errors, plus NavigationChecks by hand (3,345 assertions passed) (PackageHistoryChecks 159, GroupChecks 45, LayerCreationChecks 60, TramaRamo.NewProjectChecks 63, TramaRamo.DesktopChecks 24, TramaRamo.FlowChecks 18, TramaRamo.ImageResourceChecks 41; PackageHistoryChecks from round12-r72-ph2, the rest from round12-r72-focused2). Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Storyline:** a course written by TramaRamo with an OR group, an Else jump and three hides (two named-layer, one this-layer) opened in Storyline 360 3.130, whose trigger panel read all of them as written; Storyline's own Save As kept every spelling unchanged, and a copy of that save reopened (storyline-roundtrip/r72rt/R72RT-RESULTS.md).
- **Not done:** mixed AND/OR groups (no capture of how Storyline groups them); Else branches with actions other than Jump to slide; Else on object or layer triggers.

## Round 71 on Windows: compound AND Number conditions (Claude Code, Windows)

- **What was asked:** conditions: Else branches and compound AND/OR groups.
- **Evidence first** (read-only scan of the 30-course inventory, temp copies): 569 triggers hold one condition and 192 hold two; every `andOr` is "and" and there is no `elseTrigger` anywhere. Native AND is consecutive `trigCond` elements in one `condLst`, each with `andOr="and"` and the usual 13 fields. Four of the two-condition triggers use exactly our Number form (value, eq, empty `varG2`). So AND of Number comparisons is built. **OR and Else are not built:** the corpus has no OR group and no Else branch, so their native spelling is unknown. They stay read-only (the flow map keeps "Condition present (not evaluated)" for a mixed or OR group) until Storyline shows how it stores them.
- **Core:**
  - A trigger holds up to 8 Number conditions (`StoryProject.MaxNumberAndConditions`), joined with AND. `AddNumberEqualsCondition` appends to a list that already holds conditions in the exact Number form; a trigger with any other condition, an OR join or a full list takes no more.
  - The add path resolves the slide's ordered triggers with condition lists allowed (`allowConditionLists`) and checks every condition on them; ordering, renaming, enabling and deleting triggers still require empty lists. A trigger beside a conditional trigger can now take a condition too.
  - Each condition of a group is listed, edited, retargeted and deleted on its own, each in one Undo step (shared `MapNumberCondition`).
  - Preview: the plan makes one rule per trigger, with the other conditions as `AlsoRequired` terms; the evaluator runs the jump only when every comparison holds.
  - Flow map: an all-AND group reads as its parts joined by " AND " (for example "Score == 5 AND Score > 6"); mixed and OR groups stay "Condition present (not evaluated)".
- **Editor:** a new "Add AND condition..." button beside the condition list adds a condition to the selected condition's trigger through the same dialog, selects it and announces it. (Once a slide has a conditional trigger its triggers leave the order list, so the existing "Add condition..." cannot reach them.) Deleting one condition of a group says how many remain.
- **Tests:**
  - Core (PackageHistoryChecks): the single-condition check now adds a second condition in the native AND form, lists and summarizes both, and undoes exactly. New "Several Number conditions on one trigger join with AND ...": native list form, save and reopen, joined summary, one preview rule with one AND term, and preview navigation only when both hold (4 cases); the cap of 8 with a refused ninth, editing and deleting one grouped condition with exact Undo; an OR join and a text-variable part keep the group read-only; two conditional triggers on one slide are listed and planned separately and stay out of reordering.
  - WPF (NewProjectChecks), new "A condition's trigger takes a second Number condition joined with AND through the accessible Add AND condition button": hidden before any condition, named and enabled after one, adds GateLives >= 1 beside GateScore == 3, selects it, summarizes "GateScore == 3 AND GateLives >= 1", announces it, and is one exact Undo.
  - NavigationChecks fixture (not one of the 34 suites; run by hand): an all-AND group reads "NumericValue == 5 AND NumericValue >= 2"; the mixed AND/OR group still reads "Condition present (not evaluated)".
- **Measured on fresh scratch copies:** 4 of 4 focused suites passed, 262 checks passed and 0 failed, plus NavigationChecks by hand (3,344 assertions passed) (PackageHistoryChecks 158, TramaRamo.NewProjectChecks 62, TramaRamo.DesktopChecks 24, TramaRamo.FlowChecks 18). 0 warnings, 0 errors. Corpus 30 of 30 unchanged; personal-path scan 0 lines.
- **Not done:** OR groups and Else branches (no corpus spelling; needs a Storyline capture, which needs Jason's go-ahead). Storyline has not opened a course with an AND group written by TramaRamo; the corpus groups show this is Storyline's own form.

## Round 70 on Windows: click actions on objects inside groups (Claude Code, Windows)

- **What the build list said:** "click actions on objects inside groups (72 corpus grouped Show layer buttons)". Round 31 had already shown that those 72 are copies of buttons stored inside object states, not group members. The real gap was different.
- **Evidence first** (read-only probe on temp copies, `round69-group-probe`): the 35 corpus-v05 cases hold 176 top-level groups, 151 of them supported (`StoryGroup.CanMove`), with 1,452 members. Core authoring already accepted 1,433 of them as click-action targets (the other 19 are on quiz feedback layers), because group members sit in the same object list as top-level objects. But the preview listed **0** of them as click owners: since round 31 any owner whose `parentG` named a real element was left out. So an action added to a group member was written but never ran.
- **Core:** `IsClickableGroupMember` lets the preview take a member as a click owner when it belongs to a supported group and every group from its parent up to the top-level group sits in the same object list, has no OnClick trigger of its own, is named by no other trigger, starts in its Normal state, is visible, and starts no later and lasts no shorter than the member. A group's other triggers (corpus groups show a layer OnEnd, or run motion OnAnimationComplete) do not change a click, as for top-level owners. Quiz choice interactions, groups outside the object list and unsupported groups stay out.
- **Probe after the change:** a Jump added to each of 400 corpus group members became a preview click owner for 340. The 60 still refused are correct refusals: 40 battleship members whose group another trigger moves with a motion path, and 20 Call Center option buttons whose states other triggers change (the existing rule for any owner).
- **Tests:**
  - Core (PackageHistoryChecks), extended "Click owners with a stale parentG ...; real group children run only in a supported group that leaves their click alone; ...": a member of a supported group is an owner and a session runs its Set and Show layer; an Add authored on another member is written into the member's own trigger list, listed, run (3 to 5) and undone exactly; a group OnEnd trigger leaves the click alone; a group click trigger, no group timeline, a late group, a hidden group, a group starting in another state, a rotated (unsupported) group and a group another trigger names each keep the member out.
  - WPF (NewProjectChecks), new "A member of a real course group takes a click action from the editor, and the preview lists and runs it": on Call Center, a text box in a supported group is selected, Add Jump to slide goes through the real button and dialog, the editor lists it, the preview window shows an enabled "Activate ..." button for the member and runs the jump, and Undo leaves no pending change; the course file hash is unchanged.
- **Measured on fresh scratch copies:** 9 of 9 focused suites passed, 427 checks passed and 0 failed (PackageHistoryChecks 157, TramaRamo.NewProjectChecks 61, ObjectArrangementChecks 41, GroupChecks 45, TramaRamo.ArrangementChecks 29, TextAuthoringChecks 44, TramaRamo.AuthoringChecks 8, TramaRamo.DesktopChecks 24, TramaRamo.FlowChecks 18). 0 warnings, 0 errors. Corpus 30 of 30 unchanged; personal-path scan 0 lines. TramaRamo.AuthoringChecks needs TextAuthoringChecks first for its fixture.
- **Not done:** Storyline has not opened a course with a click action written on a group member (Storyline use needs Jason's go-ahead); the one corpus member with its own click trigger (on a feedback layer) shows this is where Storyline keeps them.

## Round 69 on Windows: asset-library pictures preview again (Claude Code, Windows)

- **Defect:** the round 68 full run (and the same run on round 67's commit) failed one check, TramaRamo.ArrangementChecks "Native-course picture clipboard adds target media ownership and renders after slide transfer" ("Transferred picture has no rendered image").
- **Cause:** round 60 (security review T-M1/T-M2) made the preview decoder accept a picture only under a picture file name of the same family. Pictures from Storyline's asset library are referenced as `asset:<id>`, with no extension, and only Core knew their real `story/media/...` file. So every asset-library picture on the stage showed "Image unavailable", not just the one in that check. A diagnostic run showed the pasted picture `asset:f9b8...` with 34,266 bytes of valid PNG, refused by the name rule. It came in during rounds 35-67, while only focused suites ran.
- **Fix:** `StoryProject.MediaPartName(reference)` returns the package part a media reference names, using the same resolution as `GetMediaBytes`. The app's `ReadProjectImage` judges the picture by that resolved name. The name and signature rules themselves are unchanged.
- **New check:** TramaRamo.NewProjectChecks "Asset-library pictures ... preview by their resolved media file name in a real course" opens the first corpus course with asset pictures, requires up to 8 of them to preview through `ReadProjectImage`, requires each to resolve under `story/media/` and an unknown asset id to resolve to nothing, and checks the course hash is unchanged.
- **Measured on a fresh scratch copy:** 8 of 8 focused suites passed, 367 checks passed and 0 failed (ClipboardImageChecks 45, PortableImageResourceChecks 82, TramaRamo.ImageResourceChecks 41, TramaRamo.NewProjectChecks 60, ObjectArrangementChecks 41, GroupChecks 45, TramaRamo.ArrangementChecks 29, TramaRamo.DesktopChecks 24). 0 warnings, 0 errors. Corpus: 30 of 30 hashes unchanged. Personal-path scan: 0 lines.
- **Full run, fresh scratch copy (2026-12-03):** app build 0 warnings, 0 errors; 34 of 34 suites passed, 1,964 checks passed and 0 failed. Against round 68 only two suites changed: TramaRamo.ArrangementChecks 28 passed and 1 failed became 29 and 0, and TramaRamo.NewProjectChecks went from 59 to 60 with the new check. Corpus 30 of 30 unchanged; no personal path in the scratch copy's tracked files after the run.

## Round 68 on Windows: personal paths out of tracked files, security review T-L4 (Claude Code, Windows)

- **Decision:** Jason confirmed the "ignored paths file" option on 2026-12-03.
- **Paths file:** the real folders now live only in `docs/local/corpus-paths.json`, which is git-ignored (`docs/local/`). Tracked files name them by a `{label}` prefix, such as `{cmm125-2017}\M5\Sample Quiz Module 5.story`. The labels are cmm125-2017, cmm125, articulate-projects, chatgpt-workspace, downloads, playwright-tools and book-covers, plus the computed `{temp}` and `{user-profile}`. `TRAMARAMO_CORPUS_PATHS` can name another file.
- **Shared lookup:** `tests/Shared/CorpusPaths.cs` is compiled into every test project through `tests/Directory.Build.props`. `Resolve` maps a label to its folder and fails with a clear message when the file or the label is missing. `Redact` turns real folders (raw, JSON-escaped or forward-slash) back into labels. The 13 programs that hard-coded course paths, and the 18 places that read `File` from `docs/corpus-v05-check-results.json`, now resolve through it. `TramaRamo.Checks` also resolves labelled `--corpus` inputs, and quiz-rendering resolves a labelled root argument. `docs/corpus_paths.py` does the same for `corpus_inspect.py` and `expanded-project-discover.py`.
- **No paths written back:** the 39 writers of `docs/*-check-results.*` and the native fixture files now go through `CorpusPaths.WriteAllText`, which redacts first. The two Python scripts redact their outputs too. After the full run below, the scratch copy's rewritten `docs` held no real paths.
- **Tracked text:** 132 files were relabelled: 69 docs plus results, tests and READMEs, `SOURCE_CHECKPOINT.json`, the two old handoff patches and the windows-baseline evidence logs. The project-creation leak check now derives the profile root instead of naming it. The two old patches have the same line changed, so they no longer apply byte for byte; they are archives. The review's `git grep` for user-profile, cloud-sync and D-drive document roots finds nothing, nor does a stricter scan that also matches single-backslash forms (`round12-scripts/tl4-scan.js`).
- **Not changed:** git history (older commits still hold the paths; rewriting needs Jason's separate yes), course names in file names, and the 16 screenshots under `work/`.
- **Measured on a fresh scratch copy, full run:** 33 of 34 suites passed, 1,962 checks passed and 1 failed. The one failure, TramaRamo.ArrangementChecks "Native-course picture clipboard ... renders after slide transfer" (Transferred picture has no rendered image), fails the same way on an unchanged copy of 6a771ce with identical per-suite counts, so it predates this round and is still open. Corpus: 30 of 30 hashes unchanged, all 35 corpus-v05 cases and 34 discovery entries resolve.

## Round 67 on Windows: exports in a real browser under the Content-Security-Policy (Claude Code, Windows)

- **Why:** round 62 added a CSP to every export, but no exported page had run in a browser since. Before any release the review asked for a browser or LMS run.
- **Setup:** Playwright 1.64.1 with its Chromium was borrowed read-only from another project on this machine, with Jason's yes; nothing was installed. On a fresh scratch copy, `tests/scorm12-runtime/output-generator` built (0 warnings, 0 errors) and wrote a three-slide course's static, player and SCORM runtime folders through the same Core chain as the export dialog. The static page carries the CSP exactly once.
- **SCORM runtime:** `tests/scorm12-runtime/browser-sco-check.mjs` passed all 25 assertions in Chromium inside the synthetic LMS (initialize, resume, completion, suspend, failed commit and retry, failed initialize, no API), with 0 requests outside the harness.
- **CSP violations:** a new harness, `round12-scripts/csp-violation-check.mjs` in the validation folder, loads the static page, the accessible player and the SCORM runtime from disk and records every `securitypolicyviolation` event and console error: 0 violations, 0 console errors and 0 outside requests on all three, and the player's Next button moves from "Slide 1 of 3" to "Slide 2 of 3". A negative control (an inline script and an external image added to a copy of the static page) fails with `script-src-elem inline` and `img-src https://example.net/x.png`, so the harness can fail.
- **Not covered:** a real LMS, other browsers, and assistive technology. Results are in `round67-browser-csp-*` in the validation folder.

## Round 66 on Windows: opening budgets and group lookups, security review T-L2 (Claude Code, Windows; focused suites only)

- **Recheck:** the reviewing session accepted f89ea4a as closing N3.
- **Corpus evidence first:** a read-only scan (`round12-scripts/scan-xml-size.ps1`, output beside it) found at most 16.45 MB of XML in any corpus course and at most 90 shapes in any one object list.
- **T-L2 (memory and CPU while opening):** while a project opens, the XML parts `GetPart` parses share one 256 MiB budget; past it the open fails with "more than 256 MB of XML". `Objects` refuses an object list of more than 20,000 shapes. Both caps leave more than ten times the corpus maximum. The two quadratic loops are now lookups: the group walk finds `parentG` children through a lookup built once per list, and `ReadGroups` finds each member's model through a dictionary by element index (an ambiguous index now marks the group unsupported instead of throwing).
- **Tests:** Core: the group chain check also opens a slide of 20,001 shapes, which is refused or skipped. No test builds a 256 MiB project (too heavy for a check); the budget is checked by reading only. GroupChecks reran for the lookup change; the 30 corpus snapshot checks in PackageHistoryChecks confirm every corpus course still opens.
- **Measured on a fresh scratch copy, focused suites only:** PackageHistoryChecks 157/0, GroupChecks 45/0, TramaRamo.NewProjectChecks 59/0.
- **Still open:** T-L4 (Jason's decision) and a browser or LMS run of the SCORM runtime under the CSP. Every code finding of the 2026-12-02 review is now fixed.

## Round 65 on Windows: packaging end gate removes a refused zip, security recheck N3 (Claude Code, Windows)

- **Recheck:** the reviewing session accepted 012faf7 as closing T-L5 and raised N3: `package.py` and `package-candidate-0.24.py` rewrite tracked docs before writing the zip, so their end gate refuses whenever those docs change, and the refused zip was left on disk.
- **Fix:** in all three packaging scripts the end gate now runs before the success summary, and on any refusal (dirty tree, untagged HEAD, moved HEAD) the script deletes the zip it wrote before exiting. `docs/RELEASE-GATE.md` says so and explains that a run regenerating tracked docs passes only when they equal the committed ones; otherwise commit them, tag again and package again. The scripts still write their docs over tracked files (they are the 0.23/0.24 packaging scripts and are not used by the current rounds).
- **Measured:** `round12-scripts/test-package-gate.py` takes each script's release_gate() and end-gate block verbatim and runs them in a throwaway repository (never in this one): clean and tagged keeps the zip; a tracked file rewritten after packaging, and a moved HEAD, delete it, for all three scripts (9 of 9, output beside the script). In this repository all three scripts still refuse at the start and write nothing.
- **Still open:** T-L2, T-L4 (Jason's decision), and a browser or LMS run of the SCORM runtime under the CSP.

## Round 64 on Windows: release gate, security review T-L5 (Claude Code, Windows)

- **Recheck:** the reviewing session accepted 3a5be0e as closing N2 and the CSP note, with no new findings.
- **T-L5 (the build and package scripts did not enforce the owner's release rule):** new `Test-ReleaseGate.ps1` refuses an uncommitted tree (exit 3), an untagged HEAD (exit 4) and, with `-Phase After -ExpectedCommit <commit>`, a HEAD that moved during the build (exit 6); it changes nothing. `package.py`, `package-candidate-0.24.py` and `package-primary.py` now run the same check before they write anything and again at the end. Build outputs are git-ignored, so building does not dirty the tree. `docs/RELEASE-GATE.md` describes the order: gate, build, gate again, then sign.
- **Measured:** `round12-scripts/test-release-gate.ps1` ran the gate in a throwaway repository in the scratchpad (never in this repository, which stays untagged): untagged HEAD exit 4, tagged and clean exit 0, After with the same commit exit 0, After without a commit exit 5, dirty tree exit 3, HEAD moved exit 6, ignored build output exit 0 (output beside the script). In this repository all three packaging scripts refuse with the gate message and write nothing. ReleaseInventoryChecks 30/0 on a fresh scratch copy.
- **Still open:** T-L2 (open-time parsed-XML budget and quadratic group loops), T-L4 (Jason's decision), and a browser or LMS run of the SCORM runtime under the CSP.

## Round 63 on Windows: security recheck N2 and the CSP note (Claude Code, Windows; focused suites only)

- **Recheck:** the reviewing session accepted 1431514 and raised N2: a quote inside an unquoted value (`<a a=x"y b='>' href=javascript:alert(1) onclick=z>`) could make the quote-aware tag pattern end a tag early, so its tail went unchecked.
- **N2:** `StoryHtmlExportVerifier.StartTags` now refuses the page unless, once every start tag, every end tag and the doctype are removed, the rest (encoded slide text) holds no raw `<`, `>`, `"` or `'`, and no attribute in any start tag is unquoted (quoted runs are blanked first, since the viewport's content holds `=`). The writer always quotes and HtmlEncode encodes all four characters, so good exports are unaffected. The static, player, SCO and resume verifiers all go through it.
- **CSP note:** the player, SCO and resume verifiers now each require the export's exact CSP tag once and no other http-equiv (`HasExactlyTheExportPolicy`), instead of relying on the static verifier having passed.
- **Tests:** Core: the theme colour check's tamper list adds the reviewer's exact page; the export-words check still exports and verifies with "/online=", "onclick=x", "href=elsewhere" and "style=red" in slide text.
- **Measured on a fresh scratch copy, focused suites only:** PackageHistoryChecks 157/0, TramaRamo.NewProjectChecks 59/0, ProjectCreationChecks 24/0.
- **Still open:** T-L2, T-L5 and T-L4 (Jason's decision); a browser run of the SCORM runtime with the CSP.

## Round 62 on Windows: export Content-Security-Policy and verifier hardening (Claude Code, Windows; focused suites only)

- **Recheck:** the reviewing session accepted c023528 as closing N1, T-L1 and T-L3.
- **CSP:** every exported page carries `StoryProject.ExportContentSecurityPolicyTag` right after its charset: `default-src 'none'; img-src 'self'; style-src 'self' 'unsafe-inline'; script-src 'self'; base-uri 'none'; form-action 'none'`. Inline style attributes stay allowed because the verifier already enforces their grammar; the player and SCORM runtimes load as same-folder script files, which `script-src 'self'` allows.
- **Static verifier:** the head may hold only the writer's four exact tags (charset, viewport, the CSP exactly once, the stylesheet link). Event, style and URL attributes are now checked only inside real start tags, found with a quote-aware pattern, so a quoted `>` cannot hide an attribute and words in slide text ("/online=", "href=elsewhere") no longer reject a good export. URL attributes are matched in double, single or no quotes, and srcset, poster, data, background, ping and xlink:href are refused outright.
- **Player, SCO and resume verifiers:** accept exactly the export's CSP tag and still refuse any other `<meta http-equiv`. They also check event attributes only inside start tags (shared `StoryHtmlExportVerifier.StartTags`), with `/` accepted as a separator as in the static verifier.
- **Tests:** Core: the theme colour check confirms the CSP appears exactly once and the verifier now also rejects a page without the CSP, with a refresh meta, with a single-quoted or unquoted external link, and with an onclick hidden behind a quoted `>`; the export-words check adds "/online=", "onclick=x", "href=elsewhere" and "style=red" as slide text and still exports and verifies the static page, player, SCO and resume package.
- **Measured on a fresh scratch copy, focused suites only:** PackageHistoryChecks 157/0, TramaRamo.NewProjectChecks 59/0, ProjectCreationChecks 24/0. The first run failed the export-words check: the player verifier still scanned the whole page for on...= and the new slide text "onclick=x" tripped it; the player, SCO and resume verifiers were moved to tag-scoped event checks and PackageHistoryChecks rerun. The browser-driven SCORM runtime check (tests/scorm12-runtime) was not run.
- **Still open:** T-L2, T-L5 and T-L4 (Jason's decision).

## Round 61 on Windows: security review N1, T-L1 and T-L3 (Claude Code, Windows; focused suites only)

- **Recheck:** the reviewing session accepted 4f65f63 as closing T-M1 and T-M2 and raised N1.
- **N1 (picture budget applied after decoding):** a slide's missing pictures are now decoded one at a time inside the background task against the budget that remains, and decoding stops (placeholders) once the next picture would pass it, so a slide of many large pictures never holds more than the 512 MiB budget plus one bounded (4096 x 4096) decode.
- **T-L1 (recursive OLE directory walk):** `StoryLegacyOleInventory.Visit` uses an explicit stack, so a compound file whose 16,384 directory entries form one sibling chain cannot overflow the call stack. Only reachability and cycles are checked there, so the order does not matter.
- **T-L3 (slide words blocking exports):** the SCO, resume and accessible-player writers now refuse only the attribute values they produce (`="storycanvas-player-previous"` and so on). Slide text is HTML-encoded, so the same words in text no longer block an export.
- **Tests:** Core: a new check writes slide text naming the player's control id and runtime, the SCO finish control and runtime script, and exports static HTML, the accessible player, the SCO and the resume package, each verified. LegacyOleChecks reran for the iterative walk; NewProjectChecks reran for the picture loader. No test builds a hostile OLE chain or a 100-picture slide.
- **Measured on a fresh scratch copy, focused suites only:** PackageHistoryChecks 157/0, LegacyOleChecks 8/0, TramaRamo.NewProjectChecks 59/0.
- **Still open:** T-L2 (open-time memory, quadratic group loops), T-L5 (release script checks), the CSP hardening, and T-L4 (Jason's decision).

## Round 60 on Windows: security review T-M1 and T-M2 (Claude Code, Windows; focused suites only)

- **Review:** a full security review of TramaRamo at 64490d0 (`C:\Dev\SecurityReview\REVIEW-TramaRamo-2026-12-02.md`) found 2 Medium and 5 Low issues. This round fixes the two Mediums.
- **T-M1 (crafted course crashes the app on open):** `StoryProject.Objects` followed group children (`childLst/g` references and `parentG`) recursively with no depth limit, so a chain of 50,000 groups overflowed the stack, which ends the process. The walk now uses an explicit stack in the same depth-first order and refuses a chain deeper than 32 levels with `InvalidDataException`, which the open path reports as "Could not open this project". The same function serves masters and layouts.
- **T-M2 (pictures decoded with no pixel limit, by any installed codec, then GDI+):** `MainWindow.Bitmap` now sniffs the signature (PNG, JPEG, GIF, BMP, EMF, WMF), creates only that built-in WIC decoder (`CreatePreviewDecoder`, in `MainWindow.PngCodec.cs` as the codec sweep requires), reads the header first, refuses more than 16 megapixels, decodes at most 4096 pixels on a side, and gives GDI+ only parts named .emf/.wmf that carry a metafile signature. Decoded pictures share a 512 MiB budget per session; past it a placeholder shows.
- **Corpus evidence:** a read-only scan (`round12-scripts/scan-media-magic.ps1`, output beside it) found that Storyline stores 659 PNG pictures under .jpg names and 3 JPEGs under .png names, and all 33 .emf parts are real metafiles. So any raster name admits any built-in raster decoder; only the metafile family must match.
- **Tests:** Core: a 20-level group chain keeps its leaf and full name path; a 50,000-level chain is refused or skipped without a crash. WPF: a real PNG previews under .png and .jpg names but not .emf or .tif names; a PNG whose header claims 20,000 x 20,000 pixels (valid CRC) is refused quickly; an EMF named .png, or with no name, never reaches GDI+; unknown and empty bytes are refused.
- **Measured on fresh scratch copies, focused suites only:** PackageHistoryChecks 156/0 (the 30 corpus snapshot checks included), TramaRamo.NewProjectChecks 59/0, TramaRamo.ImageResourceChecks 41/0. The first run failed ImageResourceChecks' codec sweep (a PNG decoder outside `MainWindow.PngCodec.cs`); the decoder was moved there and both App suites rerun.
- **Not done:** T-L1 to T-L5 and the CSP hardening; T-L4 (personal paths in tracked files) waits for Jason because the corpus check results double as the tests' path inventory.

## Round 59 on Windows: start actions on layers (Claude Code, Windows; focused suites only)

- **Core:** every start action method (`CanCreateSlideStartAction`, `CreateSlideStart*Action`, `GetSlideStartActions`, `UpdateSlideStart*Action`, `MoveSlideStartAction`, `DeleteSlideStartAction`) takes an optional layer id; with one, it works on that regular layer's own trigger list (`sldLayerLst/sldLayer/trigLst`), the list the preview already reads for a layer's start actions. Trigger ids are checked within the layer there, as the preview does (copied layers share ids).
- **App:** the start action controls also work while a layer is being edited, on that layer.
- **Tests:** Core: a new check gives a layer a Set Score to 3 start action and a base button that shows the layer; the action is listed on the layer only and found by the preview's layer, an unknown layer is refused, clicking the button shows the layer and sets Score to 3, and edit, delete and Undo work. WPF: the start action section creates a layer, selects it, adds a start action through the dialog, checks it is on the layer only, and undoes it.
- **Measured on a fresh scratch copy, focused suites only:** PackageHistoryChecks 155/0, TramaRamo.NewProjectChecks 58/0.

## Round 58 on Windows: slide-start Text copies (Claude Code, Windows; focused suites only)

- **Preview:** `GetPreviewSlideStartTextCopyCandidates` finds a base slide's own OnStart Text copies in the closed native copy form; the session captures them (`StoredSlideStartTextCopyCount`) and, with the existing opt-in, runs them on each visit after the Number and True/False start actions, in source order. `StoryPreviewSlideStartResult.TextChanges` reports them, and the preview window's slide-start log line includes "Copy Greeting: Nickname from \"\" to \"Hello\"".
- **Core:** `CreateSlideStartTextCopyAction` and `UpdateSlideStartTextCopyAction` (shared `ResolveTextCopyPair`); `GetSlideStartActions` lists start Text copies, so delete, move and edit work; slide trigger ordering also keeps them in place.
- **App:** "Add Text start action..." and Edit for start Text copies, through `ObjectTextActionDialog` with start wording.
- **Tests:** Core: a new check writes a start copy (native text compared), lists and edits it, refuses self and non-Text copies, then on a two-slide course the opted-in preview copies Greeting into Nickname on the return visit, and delete plus Undo restore the exact slide. WPF: the start action section adds a Text start action through the dialog and undoes it.
- **Measured on a fresh scratch copy, focused suites only:** PackageHistoryChecks 154/0, TramaRamo.NewProjectChecks 58/0.

## Round 57 on Windows: edit jump, Show layer and Change state click actions in place (Claude Code, Windows; focused suites only)

- **Core:** `UpdateObjectJumpAction` rewrites the data's `actSubType` and the `slide` element (with `jumpG` only for a named slide); `UpdateObjectShowLayerAction` rewrites only `sldLayer/@showG`; `UpdateObjectStateChangeAction` rewrites only `shape/@setStateG` and `@setStateName` (shared `PatchTriggerElement`). Each is one undoable change keeping the trigger's id and position. `GetObjectJumpChoices`, `GetObjectLayerChoices` and `GetObjectStateChoices` gain an overload that keeps the edited action's own choice available. `IsEditable` now covers every kind except Hide layer, which has nothing to choose.
- **App:** "Edit click action..." opens the jump, layer or state dialog with the action's choice preselected ("Edit Jump to slide click action" and so on, "Save action").
- **Tests:** Core: the jump check edits the named jump to Next (no `jumpG`, preview Next) and back (jumpG written), then undoes both; the Show layer check adds a second layer and retargets a Show to it; the Change state check retargets to Normal; wrong choices are refused and Undo restores each. WPF: Edit is now enabled for jump and Show layer actions, and the jump section edits Jump to slide Finish into Jump to next slide (Finish) through the prefilled dialog and undoes it.
- **Measured on fresh scratch copies, focused suites only:** PackageHistoryChecks 153/0, TramaRamo.NewProjectChecks 58/0. The first run failed one Core check: round 52's Change state check still expected the action not to be editable; that expectation was updated and PackageHistoryChecks rerun.

## Round 56 on Windows: slide trigger ordering beside start actions (Claude Code, Windows; focused suites only)

- **Core:** `ResolveSlideTriggerOrdering` leaves closed slide-start Number and True/False actions (the ones `GetSlideStartActions` lists) out of the triggers it orders, renames, enables, conditions or deletes, instead of refusing the whole slide. Because `CourseOrderPatches` rewrites slot by slot, those start actions keep their place when navigation triggers move. Any other non-navigation trigger still makes the slide read-only for ordering.
- **Tests:** Core: the start action check adds a slide with two navigation triggers and a start action, checks both navigation triggers are orderable, moves the second earlier, and confirms the start action stayed last and is still listed and found by the preview.
- **Measured on a fresh scratch copy, focused suites only:** PackageHistoryChecks 153/0, TramaRamo.NewProjectChecks 58/0.

## Round 55 on Windows: edit and reorder start actions (Claude Code, Windows; focused suites only)

- **Core:** `UpdateSlideStartNumberAction` (only `varG`, `op`, `dblVal`), `UpdateSlideStartBooleanAction` (only `varG`, `boolVal`) and `MoveSlideStartAction(slide, triggerId, earlier)`, each one undoable change that keeps trigger ids. The operand patch and the two-trigger swap are now shared with the click actions (`PatchTriggerOperand`, `SwapTriggers`).
- **App:** "Edit start action..." opens the matching dialog prefilled ("Edit start action", "Edit True/False start action", timeline-start wording); "Run start action earlier" / "Run start action later" move the selection, which follows the moved action.
- **Tests:** Core: the start action check edits the Number action to Add 2 and the True/False one to False, refuses wrong-kind edits, moves the True/False one first, refuses moves past either end, and three Undos restore the exact slide. WPF: the start action section moves the True/False action first (list, selection, status), undoes it, edits the Number action through the prefilled dialog (9 to 4), and undoes it.
- **Measured on a fresh scratch copy, focused suites only:** PackageHistoryChecks 153/0, TramaRamo.NewProjectChecks 58/0.

## Round 54 on Windows: start action controls in the editor (Claude Code, Windows; focused suites only)

- **App:** the trigger panel gains a start action list (`StartActionCombo`, "Start actions of the selected slide"), "Add start action..." (Number), "Add True/False start action..." and "Delete start action", for the selected base slide (not while a layer is being edited). They reuse `ObjectNumberActionDialog` and `ObjectBooleanActionDialog`, which take an optional slide name for start wording ("Add start action", "Adjust variable when the timeline starts", "Value for the start action"), and the existing seams.
- **Tests:** WPF: the click action check adds a Set ClickScore to 9 and a Set ClickDone to True start action through the dialogs (start wording checked), checks the list order, both preview candidate lists and the status, deletes the first, and undoes all three changes.
- **Measured on a fresh scratch copy, focused suites only:** TramaRamo.NewProjectChecks 58/0, TramaRamo.ImageResourceChecks 41/0. No Core change, so PackageHistoryChecks was not rerun.
- **Not done:** editing or reordering start actions; Text copies at slide start.

## Round 53 on Windows: slide-start variable actions in Core (Claude Code, Windows; focused suites only)

- **Core:** new `StorySlideStartActionAuthoring.cs`: `CanCreateSlideStartAction`, `CreateSlideStartNumberAction(slide, variable, op, literal)`, `CreateSlideStartBooleanAction(slide, variable, value)`, `GetSlideStartActions(slide)` and `DeleteSlideStartAction(slide, triggerId)`. They write "Adjust variable when the timeline starts" in the corpus's native `OnStart` form (no `copiedG`) to the slide's single direct trigger list, each as one undoable change, and the preview's existing slide-start discovery finds them. The click writer is now a thin wrapper over a shared `AppendNativeTrigger` (event and `copiedG` are parameters), and the variable operand is `VariableOperand`.
- **Note:** the slide trigger reorder controls (`ResolveSlideTriggerOrdering`) still accept navigation triggers only, so they stay disabled on a slide that has a start action.
- **Tests:** Core: a new check adds a Set Score to 5 and a Set Completed to True start action, compares the native text, checks the list and both preview candidate lists, refuses wrong-type and non-finite values, deletes the Number one, refuses deleting it twice, and three Undos restore the exact slide. NewProjectChecks reran because the click writer was refactored.
- **Measured on a fresh scratch copy, focused suites only:** PackageHistoryChecks 153/0, TramaRamo.NewProjectChecks 58/0.
- **Not done:** the editor's start action controls (next round); Text copies at slide start.

## Round 52 on Windows: Change state click actions (Claude Code, Windows; focused suites only)

- **Why not "add a state" first:** a stored state (`stateLst/state`) is a full native copy of the object (its own `shapeLst` copy, `tmProps`, `tmCtxLst`, `bg`) with `layoutG`, `stateG` and `defG` references. Writing one from scratch could not be checked without Storyline, which is paused, so it was not built. Courses made in Storyline already carry states (multiple_dots: Normal, Selected, Hover, Down, Visited, Disabled, Happy).
- **Core:** `GetObjectStateChoices(object)` lists every uniquely identified, named state element of a non-inherited object on the same slide (base or layer, the clicked object included) that the model also lists, leaving out states this object already sets; `CreateObjectStateChangeAction(object, choice)` writes the form all 40 multiple_dots Change state triggers use (`changeShapeState`, `actSubType="next"`, `<shape setStateG=… setStateName=… stateInclude="all" statesNot="are" stateName=""><stateLst /><dropLst /><hoverLst /></shape>`). Listed as "Change Smile to Happy" (`StoryObjectNumberActionItem.StateTargetName`/`StateName`); delete and move only.
- **App:** "Add Change state click action..." opens `ObjectStateActionDialog` (seam `_showObjectStateActionDialog`); disabled when no object on the slide has a stored state.
- **Tests:** Core: a new check with an object holding Normal and Happy states and a Go button: both states are offered, the action is written natively, listed and found by the preview, the same state is not offered twice, clicking Go in the preview makes Smile Happy, and delete plus Undo restore the exact slide. WPF: the button is disabled on a new course (no stored states) and keeps its accessible name.
- **Measured on a fresh scratch copy, focused suites only:** PackageHistoryChecks 152/0, TramaRamo.NewProjectChecks 58/0, TramaRamo.ImageResourceChecks 41/0.
- **Not done:** adding or creating states; a WPF flow through the dialog (no editor-made course has states); a Storyline round trip (paused).

## Round 51 on Windows: edit True/False and Text copy click actions in place (Claude Code, Windows; focused suites only)

- **Why not Change state yet:** objects the editor creates start with an empty `stateLst`, and the editor can only duplicate, reorder, recolour or delete existing states, so a Change state click action would have no target until states can be added.
- **Core:** `UpdateObjectBooleanAction(object, triggerId, variable, value)` rewrites only the operand's `varG` and `boolVal`; `UpdateObjectTextCopyAction(object, triggerId, variable, source)` rewrites only `varG` and `var1G` (refusing the same variable twice); both share `PatchObjectActionOperand` and are one undoable change that keeps the trigger's id and position. `StoryObjectNumberActionItem.IsEditable` covers Number, True/False and Text copy actions.
- **App:** "Edit click action..." now opens the matching dialog prefilled for each editable kind ("Edit True/False click action", "Edit Text click action", "Save action"); jumps and layer actions stay delete-and-move only.
- **Tests:** Core: the authoring checks edit the True/False Set to False (one byte longer, same id and order, preview value false) and swap the Text copy's variables, refuse wrong-type and self-copy edits, and undo each exactly. WPF: the click action check edits the True/False action through the prefilled dialog and the Text copy likewise, checks the preview and status, and undoes both.
- **Measured on a fresh scratch copy, focused suites only:** PackageHistoryChecks 151/0, TramaRamo.NewProjectChecks 58/0.

## Round 50 on Windows: click actions on layer objects, and Hide this layer (Claude Code, Windows; focused suites only)

- **Core:** `ResolveObjectTriggerTarget` now also accepts a top-level object of a regular layer (`sldLayerLst/sldLayer` with the object's layer id; quiz feedback layers stay out), so every click action factory works on layer objects. `CanCreateObjectHideLayerAction` / `CreateObjectHideLayerAction(object)` write the form 326 corpus click Hide layer triggers use (`hideSubSlide`, `actSubType="me"`, `<sldLayer hideG=…/>` with the object's own layer), one per object. Listed as "Hide layer Details" (`StoryObjectNumberActionItem.HidesLayer`). `GetObjectLayerChoices` no longer offers an object its own layer.
- **App:** the click action buttons work while a layer is being edited (actions keep the layer selected after a change); "Add Hide this layer click action" adds the Hide directly.
- **Tests:** Core: a new check makes a layer, a base Open button and a layer Close button; Close can hide its layer, Open cannot; Open's Show and Close's Hide are written natively, listed and found by the preview; clicking Open shows the layer and clicking Close hides it; Undo restores the exact slide. WPF: the click action check makes a layer object, selects it on its layer, adds the Hide through the button, checks the list, button state and status, and undoes it.
- **Measured on a fresh scratch copy, focused suites only:** PackageHistoryChecks 151/0, TramaRamo.NewProjectChecks 58/0.
- **Not done:** click actions on objects inside groups or on quiz feedback layers; a Storyline round trip (paused).

## Round 49 on Windows: Show layer click actions in the editor (Claude Code, Windows; focused suites only)

- **Core:** `GetObjectLayerChoices(object)` lists the regular (non-feedback) layers of the object's slide that it does not already show; `CreateObjectShowLayerAction(object, choice)` writes the form 72 corpus click Show layer triggers use (`showSubSlide`, `actSubType="next"`, `<sldLayer showG=…/>`) through `AppendObjectClickTrigger`. Show layer actions are listed with the others (`StoryObjectNumberActionItem.LayerName`, Display "Show layer Details"), so Delete and Run earlier/later work; Edit refuses them.
- **App:** "Add Show layer click action..." opens `ObjectLayerActionDialog` (seam `_showObjectLayerActionDialog`); disabled on a slide with no layer left to show.
- **Tests:** Core: a new check creates a layer and a rectangle, adds the action, compares the native text, checks the list and the preview owner's layer action, refuses showing the same layer twice, clicks it in the preview (the layer becomes visible), deletes it and undoes to the exact slide. WPF: the click action check creates a layer, adds the action through the dialog, checks the list, Edit and Add disabled and the status, and undoes both.
- **Measured on a fresh scratch copy, focused suites only:** PackageHistoryChecks 150/0, TramaRamo.NewProjectChecks 58/0, TramaRamo.ImageResourceChecks 41/0.
- **Not done:** Hide layer click actions on layer objects (the factory accepts base-slide objects only); a Storyline round trip (paused).

## Round 48 on Windows: security recheck note N3 (Claude Code, Windows; focused suites only)

- **Recheck:** the reviewing session accepted 02e1fd0 as closing N1 and N2 and left note N3.
- **N3 (hardening, tampered pages only):** HTML also separates attributes with a slash, so `<p/style="...">` is a style attribute to a browser. `StyleAttribute`, `UnquotedStyle` and `EventAttribute` now accept whitespace or a slash before the attribute name. The writer never produces this form.
- **Tests:** the M1 check also rejects a slash-separated style attribute and a slash-separated onclick.
- **Measured on a fresh scratch copy, focused suites only:** PackageHistoryChecks 149/0, TramaRamo.NewProjectChecks 58/0.

## Round 47 on Windows: security recheck notes N1 and N2 (Claude Code, Windows; focused suite only)

- **Recheck:** the reviewing session accepted 7fcf497 as closing M1 and left two optional notes.
- **N1 (hardening):** the export verifier now also rejects a `<style>` element (added to `ActiveElement`) and any unquoted `style=` attribute (`UnquotedStyle`), so a page edited after export cannot bypass the inline style grammar. The writer produces neither.
- **N2 (cosmetic):** `ParagraphStyle`'s summary is back above `ParagraphStyle`; `CssColor` keeps only its own.
- **Tests:** the M1 check now also rejects a tampered page with a `<style>` element and one with an unquoted style attribute.
- **Measured on a fresh scratch copy, focused suite only:** PackageHistoryChecks 149/0.

## Round 46 on Windows: security review M1, theme colours into exported styles (Claude Code, Windows; focused suites only)

- **Finding (security review of 2026-11-26, rechecked 2026-12-01):** a theme colour in a course file (`clrLst/*/srgbClr/@val`) was stored without a format check, returned unchanged by `ResolveColor` when it was not hex, and written into the exported page's inline `style` with only HTML encoding, so a value like `x;background-image:url(https://example.net/p)` could make the "no network" export contact a server. The export verifier checked `url(` only in styles.css.
- **Fix:** `StoryRendering` keeps a theme colour only as 6 or 8 hex digits (otherwise the default stays) and `ResolveColor` returns no colour for anything that is not hex. `StoryHtmlExportWriter.CssColor` writes fills and borders only as closed hex (the renderer's #AARRGGBB becomes #RRGGBB when opaque, else CSS's #RRGGBBAA order, which also corrects translucent colours). `StoryHtmlExportVerifier.VerifyInlineStyles` checks every inline style declaration against the exact property and value grammar the writer produces; the accessible player and SCORM packages are built from the verified export.
- **Tests:** PackageHistoryChecks: a new check plants the hostile value as accent1 in every slide master and fills a rectangle with that scheme colour; the plan and page carry only a closed hex fill and no `url(`, and the verifier rejects three tampered pages (an injected background-image, an unknown property, an encoded `url` in a custom property).
- **Measured on a fresh scratch copy, focused suites only:** PackageHistoryChecks 149/0, TramaRamo.NewProjectChecks 58/0, ProjectCreationChecks 24/0.
- **Not done:** L1 (personal paths in docs and tests) and the Storyline template rights decision (Jason's) are untouched.

## Round 45 on Windows: Jump to slide click actions in the editor (Claude Code, Windows; focused suites only)

- **Core:** `GetObjectJumpChoices(object)` lists the next and previous slides of the object's regular scene (when they exist) and every other uniquely identified slide of a regular scene; `CreateObjectJumpAction(object, choice)` writes Storyline's native trigger shape (the timeline-end jump factory's form on `OnClick`, with `copiedG`): `actSubType` next or prev, or spec with `jumpG`. The shared writer is now `AppendObjectClickTrigger`. Jumps are listed with the variable actions (`StoryObjectNumberActionItem.JumpKind`, Display "Jump to slide Two"), so Delete and Run earlier/later work; Edit refuses them. One jump per object: Storyline runs nothing listed after a jump.
- **App:** "Add Jump to slide click action..." opens `ObjectJumpActionDialog` (seam `_showObjectJumpActionDialog`); it is disabled on a one-slide course and once the object has a jump.
- **Tests:** Core: a new check lists Next and the named slide, refuses an absent Previous, adds an Add then a named jump, compares the native text, checks the list and the preview owner, refuses a second jump, runs the click (Score 3 → 4, then slide Two), deletes the jump and undoes to the exact slide. WPF: the click action check adds a slide, adds a jump to it through the dialog, checks the list, Edit and Add disabled and the status, and undoes both.
- **Measured on a fresh scratch copy, focused suites only:** PackageHistoryChecks 148/0, TramaRamo.NewProjectChecks 58/0, TramaRamo.ImageResourceChecks 41/0.
- **Not done:** Jump to scene; click actions on layer objects; a Storyline round trip (paused).

## Round 44 on Windows: Text copy click actions in the editor (Claude Code, Windows; focused suites only)

- **Core:** `CanCreateObjectTextCopyAction`, `GetObjectTextActionVariables` and `CreateObjectTextCopyAction(object, variable, source)` write the form all 66 corpus Text copies use (`var1G` after `varG`, `op="ass"`, `useVar="true"`, `dblVal="0"`, `boolVal="False"`) through the shared writer. `GetObjectNumberActions` lists them (`SourceVariableName`, Display "Set Nickname to the value of Greeting", `IsNumber` false), so Delete and Run earlier/later work; Edit refuses them. A fixed-text Set is not offered: no corpus record shows its spelling (round 28).
- **App:** "Add Text click action..." opens `ObjectTextActionDialog` (variable to set, variable to copy from; refuses the same variable; seam `_showObjectTextActionDialog`).
- **Tests:** Core: a new check writes a copy, compares the native operand text, lists it, runs it in the preview (Nickname becomes Hello), refuses self-copies, non-Text sources and Number edits, deletes it and undoes to the exact slide. WPF: the click action check adds a copy through the dialog (self-copy refused), checks the list, Edit disabled and the status, and undoes it.
- **Measured on fresh scratch copies, focused suites only:** PackageHistoryChecks 147/0, TramaRamo.NewProjectChecks 58/0, TramaRamo.ImageResourceChecks 41/0. A nullable warning (CS8604) from the first build was fixed and PackageHistoryChecks rerun.
- **Not done:** a fixed-text Set; editing a Text copy in place; a Storyline round trip (paused).

## Round 43 on Windows: reorder an object's click actions (Claude Code, Windows; focused suites only)

- **Core:** `MoveObjectNumberAction(object, triggerId, earlier)` swaps one listed click action (Number or True/False) with its neighbour in the listed order by exchanging the two trigger records' source text, as one undoable change. Both keep their ids; nothing else in the trigger list moves; refused at either end.
- **App:** "Run earlier" and "Run later" next to the click action list (accessible names "Move the selected click action one place earlier/later"), enabled by position; the selection follows the moved action; status "Moved click action on Score tile: Set ClickDone to False now runs first. Undo restores the order."
- **Tests:** Core: the authoring check moves the True/False Set before the Number Set (byte length unchanged, ids kept), refuses moving the first action earlier and the last later, and two Undos restore the exact slide. WPF: the click action check moves the True/False action first through the button, checks list order, selection, button states and status, and undoes it.
- **Measured on a fresh scratch copy, focused suites only:** PackageHistoryChecks 146/0, TramaRamo.NewProjectChecks 58/0.
- **Not done:** Text click actions; reordering relative to non-variable triggers (jumps, layers, states) on the same object; a Storyline round trip (paused).

## Round 42 on Windows: a WPF check for the True/False click action dialog (Claude Code, Windows; focused suite only)

- **Tests only:** the NewProjectChecks click action check now also adds a True/False variable, drives "Add True/False click action..." through `_showObjectBooleanActionDialog` (variables and accessible names checked, "False" chosen), and confirms the preview candidate, the two-item click action list ("Set ClickScore to 4", "Set ClickDone to False"), the status text, that Edit is disabled for the True/False item, and Undo.
- **Measured on a fresh scratch copy, focused suite only:** TramaRamo.NewProjectChecks 58/0.

## Round 41 on Windows: True/False click actions in the editor (Claude Code, Windows; focused suites only)

- **Core:** `CanCreateObjectBooleanAction`, `GetObjectBooleanActionVariables` and `CreateObjectBooleanAction(object, variable, value)`, written in the form all 58 corpus True/False actions use (`op="ass"`, the value in `boolVal`, `dblVal="0"`) through a shared writer (`CreateObjectVariableAction`) with the Number factory. `GetObjectNumberActions` now lists True/False Sets too (`StoryObjectNumberActionItem.BooleanValue`, Display "Set Completed to True"), so Delete works for them; `UpdateObjectNumberAction` refuses them.
- **App:** "Add True/False click action..." opens the new `ObjectBooleanActionDialog` (variable, True or False; test seam `_showObjectBooleanActionDialog`); "Edit click action..." is enabled only for Number actions.
- **Tests:** Core: the authoring check now also adds a True/False Set (native operand text, listed third, run by the preview), refuses editing it as a Number and creating one on a Number variable, deletes it and undoes both.
- **Measured on fresh scratch copies, focused suites only:** PackageHistoryChecks 146/0, TramaRamo.NewProjectChecks 58/0, TramaRamo.ImageResourceChecks 41/0. No WPF check drives the new dialog yet.
- **Not done:** a WPF check for the True/False dialog; editing a True/False action in place; Text actions; reordering; a Storyline round trip (paused).

## Round 40 on Windows: edit an object's Number click action in place (Claude Code, Windows; focused suites only)

- **Core:** `UpdateObjectNumberAction(object, triggerId, variableName, operation, literal)` rewrites only the operand's `varG`, `op` and `dblVal` of one closed Number click action, as one undoable change; its id, position and everything else stay.
- **App:** "Edit click action..." next to the click action list opens `ObjectNumberActionDialog` prefilled ("Edit click action", "Save action"); the status reads "Changed click action on Score tile: Set ClickScore to 4 is now Add 3 to ClickScore. Undo restores it."
- **Tests:** Core: the authoring check now edits the Set into "Subtract 1 from Score" (same id and position), refuses an infinite value and restores it with Undo. WPF: the click action check now edits through the prefilled dialog and undoes it.
- **Measured on fresh scratch copies, focused suites only:** PackageHistoryChecks 146/0, TramaRamo.NewProjectChecks 58/0.
- **Not done:** True/False and Text click actions in the dialog; reordering click actions; a Storyline round trip (paused).

## Round 39 on Windows: list and delete an object's Number click actions (Claude Code, Windows; focused suites only)

- **Core:** `StoryObjectNumberActionItem` (with a readable `Display`, such as "Add 2 to Score" or "Set Score to 7.5"), `GetObjectNumberActions(object)` (the closed Number click actions stored on the object, in source order, whether or not the preview can run the object's whole click) and `DeleteObjectNumberAction(object, triggerId)` (one undoable change; refused for anything else or when another attribute in the slide refers to the trigger id).
- **App:** next to "Add click action...", a "Number click actions of the selected object" list and a "Delete click action" button; the status reads "Deleted click action on Score tile: Set ClickScore to 4. Undo restores it."
- **Tests:** Core: the round 37 authoring check now also lists both actions, deletes the Add, refuses a second delete and restores it with Undo. WPF: the round 38 check now deletes the authored action from the list and restores it with Undo.
- **Measured on fresh scratch copies, focused suites only:** PackageHistoryChecks 146/0, TramaRamo.NewProjectChecks 58/0.
- **Not done:** editing an action in place; True/False and Text click actions; a Storyline round trip (paused).

## Round 38 on Windows: "Add click action..." in the editor (Claude Code, Windows; focused suites only)

- **App:**
  - New `ObjectNumberActionDialog` (Number variable, operation "Add" / "Subtract" / "Set (assign)", value; accessible names; a live validation message for a value that is not one finite Number) and `NumberOperationChoice`.
  - `MainWindow.ClickActions.cs`: an "Add click action..." button, last in the trigger panel, enabled when the selected base-slide object passes `CanCreateObjectNumberAction`; it opens the dialog (test seam `_showObjectNumberActionDialog`) and calls `CreateObjectNumberAction`. The status reads, for example, "Added click action on Score tile: Set 4 as ClickScore. The independent preview runs it; Undo removes it."
- **Core:** `GetObjectNumberActionVariables()` lists the user Number variables a click action can adjust.
- **Tests:** WPF (NewProjectChecks): new "Add click action adds an accessible Number Adjust variable click trigger to the selected object, which the preview runs, with one Undo" (enabled state, dialog names, a refused non-number, Set 4 written as the preview's candidate, one Undo removes it).
- **Measured on fresh scratch copies, focused suites only:** PackageHistoryChecks 146/0, TramaRamo.NewProjectChecks 58/0, TramaRamo.ImageResourceChecks 41/0 (its source sweep covers the new message text). The first NewProjectChecks run failed on the new check's own fixture (a rectangle needs learner text), which then cascaded to one later check; fixed and rerun.
- **Not done:** listing, editing and deleting object click actions in the editor; True/False and Text click actions; a Storyline round trip (paused).

## Round 37 on Windows: authoring Number Adjust variable click actions (Core) (Claude Code, Windows; focused suite only)

- **Core** (`StoryObjectNumberActionAuthoring.cs`):
  - `CanCreateObjectNumberAction(object)` and `CreateObjectNumberAction(object, variableName, operation, literal)`: add one "Adjust variable when the user clicks" trigger (Add, Subtract or Set a user Number variable to a finite literal) to a uniquely owned, top-level, non-inherited, non-container object of a base slide with one trigger list, appended after its existing triggers, as one undoable package change. Returns the new trigger id.
  - The record follows `CreateSlideTrigger`: fresh `g`/`verG`, `type="user" edit="all" group="none"`, `copiedG` = the object id, all 11 native `data` children with their inert defaults, and the operand in the attribute order of corpus records (battleship's replay button): `open email js varG op varVal1 useVar dblVal boolVal="False" time cuePoint="0"`, the literal in round-trip invariant form.
  - It is exactly the closed form the preview runs, so authored actions appear as click candidates immediately. **Not round-tripped through Storyline** (Storyline use is paused).
- **Tests:** Core (PackageHistoryChecks): new "Authoring a Number Adjust variable click action writes Storyline's native record, which the preview then runs, as one undoable change" (Add then Set in order, exact operand text, preview dispatch, 4 refused inputs, two Undos restore the exact slide).
- **Measured on a fresh scratch copy, focused suite only:** PackageHistoryChecks 146/0.
- **Not done:** the editor dialog for these actions (next); editing and deleting authored actions; True/False and Text actions; Storyline round trip.

## Round 36 on Windows: stale feedback references no longer block grading (Claude Code, Windows; focused suite only)

- **Evidence first:** `round12-scripts/scan-submitcond.ps1` (output beside it): all 70 slide-owned OnClick Adjust variable triggers with conditions have the shape round 34 supports (one condition "radio of a multiple-choice question is Selected"; Number Add 34, Subtract 12, True/False Set 24; all bound to the player Submit action), 60 of them in GetBananas and 10 in Module 1. Round 34 found only Module 1's: GetBananas' questions name a Correct feedback layer (`corFbG`) that no longer exists on the slide, so the whole question was refused.
- **Core:** in `GetPreviewQuestions()`, a feedback layer id that names no element of the slide is treated as a stale reference, meaning no feedback for that result (as for a stale `parentG` in round 31). An id that names another element is still refused.
- **Probe** (`round26-probe`, output `round36-probe-output.txt`): **153 gradable questions** (up from 129; 129 with feedback for every result) and **70 submit actions** (up from 10).
- **Tests:** Core (PackageHistoryChecks): the multiple-choice check now accepts a dangling Correct feedback id as "no feedback" and refuses one that names a radio.
- **Measured on a fresh scratch copy, focused suite only:** PackageHistoryChecks 145/0. No window change, so the WPF suite was not run. No full run or binary hashes.

## Round 35 on Windows: object state tracking in the preview (Claude Code, Windows; focused suites only)

- **Evidence first** (one corpus trigger inspected, multiple_dots slide 1): a Change state action (`changeShapeState`) names its target by the state element's id (`shape/@setStateG`) and the state name (`setStateName`), not by object id; there the clicked Rectangle changes its own state to "Happy".
- **Core** (`StoryPreviewObjectStates.cs`):
  - Closed Change state click action `StoryPreviewObjectStateChange` (`TryClosedStateChange`): enabled, unconditional, native spelling; `setStateG` must name exactly one state element whose name matches, on an object of the same slide (base or layer). It has no variable effect, so it may come anywhere in the click; `StoryPreviewObjectClickOwner.StateChanges`.
  - `StoryPreviewSession`: per-visit object states for every object with states (`ObjectStates`, starting from `initState`, cleared on every visit). A click applies the built-in state first (an object with a Selected state toggles Selected/Normal; otherwise one with a Visited state becomes Visited), then its Change state actions in source order, committed with the rest of the click (`StoryPreviewObjectNumberDispatchResult.StateChanges`). `IsObjectReachable` refuses an object currently in Disabled or Hidden.
  - Read from the records and Storyline's documented built-in states, not checked in Storyline.
- **Preview window:** a read-only "Object states" list; the click log adds, for example, "[states: Replay button Normal to Visited]".
- **Tests:** Core (PackageHistoryChecks): new "Object states: clicks set built-in Visited or toggle Selected, stored Change state actions set a named state, and a Disabled object stops taking clicks". WPF (NewProjectChecks): the round 26 stateful-button check now expects the Visited state in its log line.
- **Measured on fresh scratch copies, focused suites only** (the user asked to skip the full run this round): PackageHistoryChecks 145/0, TramaRamo.NewProjectChecks 57/0. No app build, full run or binary hashes this round.
- **Not done:** a full 34-suite run; states on other triggers' conditions; Hover/Down; button sets (mutually exclusive Selected); slide revisit "resume saved state"; no comparison with Storyline's own player (Storyline use is paused).

## Round 34 on Windows: the submitted choice is Selected, and its conditioned actions run (Claude Code, Windows)

- **Evidence first** (one corpus slide inspected, GetBananas slide 4): the "slide clicks conditional on object state" counted in rounds 26–32 are not clicks on the slide. They are slide-owned OnClick triggers bound to the player's Submit action (`frame actionG` naming a player action; the question has `subm="plyr"`), with the single condition "radio is Selected" (`trigCond dataType="state"`, `shapeState op="eq" name="Selected"`). They add points for the chosen answer. So the object state that matters on these slides is which choice was submitted.
- **Core:**
  - `StoryPreviewQuestion.SubmitActions` / `StoryPreviewSubmitAction`: the slide's OnClick closed Number, True/False or Text copy actions whose only condition is one of the question's choices being Selected (checked on a copy without the condition and the `frame actionG` binding). Read from the records, not checked in Storyline.
  - `TrySubmitAnswer` makes the chosen radio Selected (`StoryPreviewSession.SelectedChoices`, cleared on every visit), runs that choice's submit actions in source order, then shows the feedback layer; a refused feedback layer restores the values. `StoryPreviewGrade.SubmitChanges` lists them. The layer start actions and submit actions now share one helper (`ApplyStartAction`).
  - Probe (`round26-probe`, output `round34-probe-output.txt`): **10 submit actions** found on the 129 gradable questions. The rest of the roughly 70 state-conditioned triggers were not analysed further this round, to keep usage light.
- **Preview window:** the answer log line lists the submit actions, for example "Answer: Paris graded correct [Add 5: Score from 3 to 8] then showed layer Correct". No new WPF check this round.
- **Tests:** Core (PackageHistoryChecks): new "Submitting an answer makes its choice Selected and runs the slide's Submit-bound actions conditioned on it, before the feedback" (right and wrong answers each run only their own action; another state name, condition type or event is not a submit action).
- **Not done:** the other state-conditioned triggers; built-in Visited/Selected states on clicked buttons; Change state actions; state conditions on other triggers; conditional jumps; no comparison with Storyline's own player (Storyline use is paused).
- **Measured on a fresh scratch copy** (TramaRamo.Core `DEF1E5FA47E8CFD3C784E0C4FD13BAA02BB4275725A85BB534898D565D27BF74`, app `13228684A16F79A9E355B9068FA4D5380773ED14C6D8805E6FAD4D59A26F90B0`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1948 checks, 0 failed.**
  - Corpus: 30 of 30.

## Round 33 on Windows: the preview grades multiple-choice answers (Claude Code, Windows)

- **Evidence first** (one corpus question inspected, Module 3 slide 2): a `multiChoiceIntr` lists its choices in `childLst`; each choice is a `radio` in the same slide list with `parentG` naming the question and a `scoreData correct="true|false"` child. The question's `intrProps` holds the feedback mode (`feedbk`), the Correct and Incorrect feedback layers (`corFbG`, `incFbG`), points and attempts; with feedback by choice each `scoreData` names its own layer (`feedBkG`). Choice text can be empty (`plain`), so such choices are labelled "Choice 1", "Choice 2".
- **Core:**
  - New `GetPreviewQuestions()` / `StoryPreviewQuestion` / `StoryPreviewQuestionChoice`: base-slide multiple-choice questions with 2–10 radio choices owned by the question, exactly one correct, feedback by question or by choice, and feedback layers that are the slide's own quiz feedback layers (or none). Anything else is left out.
  - `StoryPreviewSession.Questions` and `TrySubmitAnswer(questionId, choiceId)` → `StoryPreviewGrade`: grades from the stored correct choice, then shows the feedback layer Storyline names for that result (through `TryShowQuizFeedback`, so its start actions run and its buttons become clickable). Refused while a feedback layer is visible. Points, attempts, quiz results and result slides are not recorded.
  - Probe (`round26-probe`, output `round33-probe-output.txt`): **129 gradable questions** in the readable corpus, all with resolvable feedback; a preview session opens on all 27 readable courses.
  - **Correction to round 32:** its probe ran before the change that gave pausing layers the per-layer window. With round 32's final code the corpus has **369 click owners** (not 247) and all **66 Text copies** are found (not 6).
- **Preview window:** the quiz panel ("QUIZ: ANSWER A QUESTION, OR CHOOSE A FEEDBACK RESULT") lists each gradable question with one "Answer: Paris" button per choice, ahead of the "Show feedback" buttons; all are disabled while a feedback layer is visible. Status "Graded Paris as correct; showed feedback Correct."; log "Answer: Paris graded correct then showed layer Correct".
- **Tests:**
  - Core (PackageHistoryChecks): new "A multiple-choice answer is graded from the stored correct choice and shows the feedback layer Storyline names for that result" (wrong then a refused second answer, right with a feedback start action, feedback by choice, a result without a feedback layer, 4 rejected questions).
  - WPF (NewProjectChecks): the quiz feedback check now also answers a two-choice question (a wrong answer with no Incorrect layer, then the right one showing Correct).
- **Not done:** other question types (pick-one free form, multiple response, text entry); points, attempts, Try again layers and quiz results; object state tracking (next round, as asked); no comparison with Storyline's own player (Storyline use is paused).
- **Measured on a fresh scratch copy** (TramaRamo.Core `5B5A23FCC5A02C6895996D800BC451F1170EFE0DF809E991C2C9A6C218A431E1`, app `B2882785B0CF9B9C72EE53AE4E7BC23B4F48ECC74357AD06F8AA21C72B3B55FA`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1947 checks, 0 failed.**
  - Corpus: 30 of 30.

## Round 32 on Windows: quiz feedback layers in the preview (Claude Code, Windows)

- **Evidence first:** the read-only scan `round12-scripts/scan-quiz.ps1` (output beside it):
  - 184 quiz slides carry feedback layers (`feedBackLayer`, all `modal="true"` and `pause="true"`), mostly a Correct and an Incorrect layer, usually stored with an empty name and the label in `defaultName` (8 courses' layers are in French).
  - Continue buttons on feedback layers: Hide this layer then a jump (195 Next, 55 named, 24 more), 55 more with a Number Add first; 60 text boxes copy Text; 23 feedback layers have their own start actions (2 of them use `actSubType="me"`).
  - Slide-owned OnClick triggers: 376 player Previous buttons in the newer spelling and 50 in an older one without navigation fields (both carry the player-trigger edit restriction), 125 player **Submit** buttons (`name="SubmitInteraction"`, action `submitInteraction`), and 95 real slide clicks, all conditional on object states.
- **Core:**
  - `GetPreviewLayers()` now also returns feedback layers (`StoryPreviewLayer.IsQuizFeedback`, named from `defaultName` when the name is empty). A stored click never shows one.
  - `StoryPreviewSession.QuizFeedbackLayers` and `TryShowQuizFeedback(layerId)`: shows a feedback layer of the current slide **as if the question had been submitted with that result**. The preview does not grade answers, count attempts or record quiz results; the person previewing chooses the outcome. One feedback layer at a time; it hides other layers when it says so and runs its closed start actions; its objects become click owners (Continue: variable actions, Hide this layer, then the jump).
  - Player button triggers (`IsPlayerButtonTrigger`): the older Previous/Next spelling and the player Submit trigger no longer stop clicks on slide objects. Read from the records, not checked in Storyline.
  - Layer objects on layers that pause the base slide now use the same per-layer window as other layers. Known gap: the preview does not freeze the base playhead while such a layer shows.
  - Probe (`round26-probe`, output `round32-probe-output.txt`): 345 feedback layers; **247 click owners** (up from 71); Number click candidates 63 (up from 8, including the 55 feedback Number buttons); a preview session opens on all 27 readable courses. The 60 feedback Text copies are on text boxes that start 2.5 s into their layer and are reached once that time has passed.
- **Preview window:** a "QUIZ FEEDBACK (YOU CHOOSE THE RESULT)" panel with one "Show feedback: Correct" button per feedback layer on the current slide (disabled while a feedback layer is visible). The status says "you chose the result; nothing was graded" and the log "Quiz feedback: showed layer Correct [Add 1: …]".
- **Tests:**
  - Core (PackageHistoryChecks): new "Quiz feedback layers appear only on an explicit result choice, run their start actions, and their Continue button runs its actions, hides the layer and jumps" (defaultName labels, a start Add, the Continue Add 200, Hide and named jump, one result at a time, player Submit and older Previous triggers versus another slide click, a stored click that tries to show a feedback layer). The round 30 feedback-layer variant now expects the layer to be listed but never shown by a click.
  - WPF (NewProjectChecks): new "Independent preview shows a quiz feedback layer only when a result is chosen, then its Continue button hides it".
- **Not done:** grading answers, attempts and quiz results (Results variables, result slides); question selection inside interactions; freezing the base playhead under a pausing layer; object state tracking; no comparison with Storyline's own player (Storyline use is paused).
- **Measured on a fresh scratch copy** (TramaRamo.Core `72CBB0FD169087737561FF4775E51EE3742C69488BE965F607FA68287D8FC710`, app `DFB936E5CBD596F3D661F50D82CBB6B8860021E288C91999532BF7AECDC167D0`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1946 checks, 0 failed.**
  - Corpus: 30 of 30.

## Round 31 on Windows: "grouped" click owners, state copies and a layer clock (Claude Code, Windows)

- **Evidence first:** the read-only scans `round12-scripts/scan-grouped.ps1`, `dump-parents.ps1` and `dump-dangling.ps1` (outputs beside them) show that almost no corpus click owner sits in a real group:
  - 120 are radio choices inside a multiple-choice interaction (`multiChoiceIntr`).
  - 72 sit in a `shapeLst` inside another object's **state**. Storyline stores a copy of an object's shapes, triggers and trigger ids included, in each of its states; these are those copies, not separate buttons. They were what round 30 called the "72 grouped" Show layer buttons, and the repeated ids are why the shootout start button's Show layer was refused.
  - 59 sit directly in a slide (50) or regular layer (9) list with a `parentG` that names nothing in the slide (battleship's grid cells name the same missing parent on nine slides): a stale reference on copied content, not a parent.
  - 1 is a child of a real `<group>`, on a feedback layer.
  - Of the 59, most own only quiz submit (30) or conditional jumps (8); 7 have plain Jump or Show layer clicks.
  - Of the 63 layer Text copies, 60 are on quiz feedback layers and 3 on regular layers (correcting round 30, which counted all 63 as feedback).
- **Core:**
  - A click owner may carry a `parentG` that names no element of the slide; one that names a real element (a group, a quiz choice interaction) still leaves it out.
  - Trigger id uniqueness is counted outside `stateLst`, so the state copies of an owner's triggers no longer make them ambiguous. The copies themselves never become owners.
  - **Layer clock:** objects on a regular layer no longer have to span the layer's whole timeline. Each object has a window on its layer's timeline (`StoryPreviewObjectClickOwner.LayerWindowStartMs`/`LayerWindowEndMs`; `untilEnd="true"` means open-ended), the session records when each visible layer was shown (`LayerElapsedMilliseconds`), and `IsObjectReachable` requires the layer's own time to be inside the window. Layers that pause the base slide keep the full-span rule, since the preview clock does not model the pause.
  - The session and the Number click evaluator accept such owners although the editor does not mark them editable (`CanEditBounds`); the evaluator now requires finite geometry instead.
  - Probe (`round26-probe`, output `round31-probe-output.txt`): **71 click owners** (up from 57). New: the name-entry first slides of shootout, shootout - SL2 Backup and Module 3 now run end to end (type the name, Show Layer 1, its Text Box copies the name, its Rectangle jumps to slide 2), Module 1's start button and its layer's Next button, PirateWars' first two layer buttons, and GetBananas' layer Replay button. Text copies found: 6 (3 base-slide, 3 on regular layers).
- **Tests:**
  - Core (PackageHistoryChecks): new "Click owners with a stale parentG or state copies of their triggers run; real group children do not; layer objects follow their layer's own clock" (a stale-parent owner whose two states copy its triggers; a layer button reachable only from 1 to 3 s on its layer's timeline; an until-end window; a pausing layer; a real group child). The round 23 grouped-owner variant now uses a real group.
  - WPF (NewProjectChecks): the layer check's Show button now carries a stale `parentG`.
- **Not done:** objects inside real groups and quiz choices; objects inside states (need state tracking); quiz submission and feedback layers; layer timeline-end hides and jumps; no comparison with Storyline's own player (Storyline use is paused).
- **Measured on a fresh scratch copy** (TramaRamo.Core `C2AD08E277A9E71651F58818EDCCF3A06242625D2203A4FEF8585FC6DBC23284`, app `E81051782F866C12C5CF8D3EDA79751555B16BE70395C4F669C8451CBF2D6ECB`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1944 checks, 0 failed.**
  - Corpus: 30 of 30.

## Round 30 on Windows: the preview models regular slide layers (Claude Code, Windows)

- **Evidence first:** the read-only scans `round12-scripts/scan-layers.ps1` and `dump-layerstart.ps1` (outputs beside them):
  - Layers: 278 regular (`sldLayer`: all `modal="false"`, `stop="true"`, `pause="false"`), 347 quiz feedback (`feedBackLayer`: all `modal="true"`) and 2 result layers. Core already maps `stop` as "Hide other slide layers" and `modal` as "Prevent the user from clicking on the base layer".
  - Show/hide: a Show layer names its layer in `sldLayer/@showG`; a Hide this layer is `actSubType="me"`. Unconditional object click shows: 28 on top-level base objects, 72 inside groups, 12 on layers. Hides: 352, almost all on feedback layers. All 255 slide OnStart shows carry a condition.
  - **Most of the remaining layer actions are on quiz feedback layers** (115 click and 23 start Adjust variable actions, including the 63 Text copies and 55 Number buttons). Storyline shows those only after a question is graded, so a visibility model alone does not reach them. Regular layers own 12 start and 3 click Adjust variable actions.
  - The dice game copies layers with their trigger ids, so the same ids repeat across its six die layers.
- **Core:**
  - New `GetPreviewLayers()` / `StoryPreviewLayer`: regular layers with their hide-others, blocks-base (missing `modal` counts as blocking) and hides-base-objects flags, their closed start actions (Number, True/False, Text copy on the layer's own OnStart; trigger ids checked within the layer) and the triggers not run (such as timeline-end jumps). A layer whose start triggers include an unclosed variable, script, navigation or layer action is left out. Feedback and result layers are never shown.
  - Click owners now include top-level objects of regular layers that span their layer's timeline (the preview keeps no separate layer clock). New closed click actions `StoryPreviewObjectLayerAction` (Show layer, Hide this layer; reduced or native spelling). A Show must come after the click's variable actions, since the shown layer's start actions run after them; a Hide may come anywhere.
  - `StoryPreviewSession`: `VisibleLayers` (cleared on every visit), `IsObjectReachable` (a layer object only while its layer is visible; a base object only while no visible layer blocks the base or hides its objects), `PreviewLayerCount`, `StoredObjectLayerActionCount`. Dispatch applies shows and hides after the variable actions, hides other layers when the shown one says so, runs its start actions on copies of the values, and commits everything together (`StoryPreviewObjectNumberDispatchResult.LayerChanges`, `StoryPreviewLayerChange`).
  - A modal layer no longer rules out base-slide clicks at discovery; it blocks them only while it is shown.
  - Probe (`round26-probe`, output `round30-probe-output.txt`): 277 regular layers in the readable corpus, 57 click owners (up from 23): 22 Show layer buttons, 12 buttons on layers (Next jumps in multiple_dots, PirateWars' slide 3 layer, battleship's Game Over layer with a hide and a jump), 1 hide. The dice game's six layers and their start actions are found, but the button that shows them sits in a group, so they are not reachable yet.
- **Preview window:** a read-only "Visible slide layers" list; layer buttons are labelled "Close (layer Details)" and enabled only while their layer is visible; base buttons are disabled while a blocking layer is visible. Help text says "It shows layer Details."; the log reads "Mouse activation: Show details then showed layer Details" (a click with only layer actions or a jump no longer says "0 Number actions").
- **Tests:**
  - Core (PackageHistoryChecks): new "Regular slide layers: a click shows a layer, which runs its start actions; its objects become clickable; a hide closes it; a blocking layer stops base clicks only while shown" (show with a start Add, blocked base, hide plus True/False Set from the layer button, re-show, cleared on a new visit, hide-others, a Show before a variable action, an unclosed start action, a feedback layer). The round 26 check now accepts slides with blocking layers at discovery.
  - WPF (NewProjectChecks): new "Independent preview shows a layer from a stored click, lists it, enables its buttons, blocks the base while it blocks, and hides it again", on a layer made with `CreateLayer`.
- **Not done:** quiz submission and feedback layers; object groups as click owners (would reach the dice game); layer timelines (layer OnEnd hides and jumps, layer objects that start later); conditional slide OnStart shows; no comparison with Storyline's own player (Storyline use is paused).
- **Measured on a fresh scratch copy** (TramaRamo.Core `01932D5B211B53F715507CBEC101D02CF4985574072DE454445D023B42C25776`, app `E2CB4EABE7D23C8F8E259F7BD11F9D1CD99092173B8D0C108CF4C1C241CE328D`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1943 checks, 0 failed.**
  - Corpus: 30 of 30.

## Round 29 on Windows: object clicks run stored Text copies in the preview (Claude Code, Windows)

- **Evidence first:** the read-only scan `round12-scripts/scan-copies.ps1` (output beside it) lists every Adjust variable with `useVar="true"` in the readable corpus: 66, all Text to Text, all `op="ass"` on OnClick with the source in `var1G`, in Storyline's native spelling (`dblVal="0"`, `boolVal="False"`, the default `browserOptions`). 63 are on layer buttons; 3 are on a base-slide text box (shootout, shootout - SL2 Backup, Module 3), each copying TextEntry into Username. In those courses the Text Entry box writes Username directly, so the stored click copies TextEntry, still empty, over the typed name; the preview reproduces that as stored.
- **Core:**
  - `TryClosedAdjustVariableTrigger` takes `copy: true` for a copy operand (native spelling only, `var1G` added). New `TryClosedStoredTextCopy`: `ass`, `dblVal="0"`, `boolVal` "False" or "", target and source distinct readable user Text variables.
  - Copies join the click owner contract as closed actions (`ClosedObjectClickOwners`), so a copy the preview cannot run still leaves its owner out.
  - New `StoryPreviewStoredTextCopyCandidate` / `GetPreviewObjectTextCopyCandidates()`; `StoryPreviewSession.StoredObjectTextCopyCount`. `DispatchStoredObjectNumberAdds` applies the copies for the same activations in activation then source order, each seeing the values before it, and commits them with the Number and True/False state (`StoryPreviewObjectNumberDispatchResult.TextChanges`; `StoryPreviewTextChange` gained `RuleOrder` and `SourceVariableName`).
  - Probe (`round26-probe`, output `round29-probe-output.txt`): 3 of the 3 base-slide copies found; 23 click owners; a preview session opens on all 27 readable courses.
- **Preview window:** copy buttons appear like other click owners. The log reads, for example, "Mouse activation: Greet button (Copy PreviewLearnerName: PreviewGreeting from "" to "Bo")", and the Text values list updates.
- **Tests:**
  - Core (PackageHistoryChecks): new "A stored object click Text copy sets one Text variable to another's current value, in source order, in Storyline's native form only" (two chained copies; 11 rejected variants: another operator, a Number, missing or same source, no source, `useVar="false"`, `boolVal="True"`, `dblVal="1"`, an extra attribute, a condition, the reduced spelling).
  - WPF (NewProjectChecks): the Text Entry check now also clicks a "Greet button" that copies the typed name into a second Text variable.
- **Not done:** the 63 layer copies (need a layer model); copies between other types (none in the corpus); Text conditions; no comparison with Storyline's own player (Storyline use is paused).
- **Measured on a fresh scratch copy** (TramaRamo.Core `31D9A93560614D8D048ECADE624792A4753BC5B1187F5F3465A3E99A0E72EB06`, app `B3D2133E1297DB1042C60364FD8904D26272B9480455D08B86966759AC537435`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1941 checks, 0 failed.**
  - Corpus: 30 of 30.

## Round 28 on Windows: Text Entry boxes set their Text variables in the preview (Claude Code, Windows)

- **Evidence first:** the read-only scan `round12-scripts/scan-textset.ps1` (output beside it) lists every Text Adjust variable in the readable corpus: 63 copies on layer buttons (`useVar="true"`), 3 copies on base-slide objects, and 8 with `useVar="false"`. **None of the 8 sets a fixed text.** All 8 are a Text Entry box's own trigger: a `textEntryTrig` (`type="internalEdit"`, `edit="variablename, keypresskeys"`) on `OnLostFocus`, `op="ass"`, empty `varVal1`, which stores what the learner typed. Its `varG` can differ from the box's `createVarG` (the shootout courses point it at Username). One older save (shootout - SL2 Backup) omits the `NavigationIntent`/`NavigationState` pair, and one course (Module 8) adds `useRandom="false" randomMin="0" randomMax="0"`. A literal Text Set was therefore not built: no corpus record shows its spelling.
- **Core:**
  - New `StoryPreviewTextEntryBinding` and `GetPreviewTextEntryBindings()`: top-level, not inherited, single-line, non-numeric `textEntry` or `intrTextEntryBox` boxes starting in Normal, whose one trigger is that native binding to a readable user Text variable.
  - `StoryPreviewSession.TextValues` (transient, from the stored defaults), `TextEntryBindings` and `TryCommitTextEntry(box, text)`: sets the variable when the box is bound, on the current slide, visible and active at the playhead, and the text is one line within the box's maximum length (0 means none). An empty text clears the value, as Storyline's binding does. Rejection changes nothing; the project never changes.
  - Probe (`round26-probe`, output `round28-probe-output.txt`): 8 of 8 corpus Text Entry bindings found (PirateWars 2, shootout 1, shootout - SL2 Backup 1, Module 1 2, Module 3 1, Module 8 1); a preview session opens on all 27 readable courses.
- **Preview window:** a read-only list "Transient Text variable values" (after True/False), and under "MAPPED TEXT ENTRY BOXES" one typing field per bound box on the current slide ("Type into Name entry (sets PreviewLearnerName)", Tab index 100 onward). Leaving the field, or pressing Enter, sets the variable; the status reads "Set PreviewLearnerName to "Ada" in transient preview state." and the log "Text entry: Name entry set PreviewLearnerName from "Guest" to "Ada"". Leaving without a change logs nothing.
- **Tests:**
  - Core (PackageHistoryChecks): new "A Text Entry box's stored lost-focus trigger sets its Text variable in the preview, in Storyline's native form only" (commit, over-long, multi-line, unbound, empty and other-slide commits; 3 accepted spellings; 13 rejected variants including a literal `varVal1`, `useVar="true"`, multi-line or numeric boxes, a Disabled start, a user-type trigger, a Number variable, a condition, a key press and a second trigger).
  - WPF (NewProjectChecks): new "Independent preview gives each bound Text Entry box a typing field that sets its Text variable when focus leaves".
- **Not done:** Text conditions; Text copies (`useVar="true"`, the 3 base-slide ones complete shootout's name flow); showing typed text inside on-slide text references (`%Username%`); layer actions; no comparison with Storyline's own player (Storyline use is paused).
- **Measured on a fresh scratch copy** (TramaRamo.Core `442C2C7DC08E0DE150007A03592BBB15369A4D9F56C97042AA019724A9B6DF23`, app `16DB47400C6FFE70ACF8ED8CD855968AB09EA95E84E1FDF6A3E51A05B40B0004`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1940 checks, 0 failed.**
  - Corpus: 30 of 30.

## Round 27 on Windows: object clicks run their Jump to slide in the preview (Claude Code, Windows)

- **Evidence first:** the read-only scan `round12-scripts/scan-clickjump.ps1` (output beside it) classifies every OnClick `jumpToSlide` in the readable corpus. On top-level base-slide objects without a condition: named slide (`actSubType="spec"`, `jumpG`) 47, Next 15, Previous 6. The battleship replay button ends with a named jump to Gameboard. The 377 slide-owned OnClick Previous triggers are player-button triggers (`NavigationIntent="Previous"`, `NavigationState="Button, Gesture"`).
- **Core:**
  - New `TryClosedClickJump` and `StoryPreviewObjectClickJump`: an enabled, unconditional OnClick `jumpToSlide` in the reduced or native spelling, to Next or Previous within the owner's regular scene, or to a named slide in a regular scene. It must not be the owner's own slide.
  - A closed jump ends the click. The preview runs it after the variable actions, and, as in Storyline, nothing listed after it runs, so an unsupported trigger after it no longer leaves the owner out. An owner may have only a jump. Any other jump (conditional, disabled, key press, an unresolved destination) is reported as not run, or leaves the owner out when it comes before the variable actions.
  - `StoryPreviewObjectClickOwner.Jump`; `StoryPreviewSession.StoredObjectClickJumpCount`. `DispatchStoredObjectNumberAdds` commits the variable changes, then navigates (so the destination's slide-start actions see the new values) and reports it in `StoryPreviewObjectNumberDispatchResult.Jump`. A jumping click must be the last pending activation and on the current slide; otherwise nothing changes.
  - Player Previous/Next button triggers on a slide (`NavigationIntent` Previous or Next, `NavigationState` naming "Button") no longer stop clicks on its objects. This is read from the record, not checked in Storyline.
  - Probe (`round26-probe`, output `round27-probe-output.txt`): 20 click owners in the readable corpus, up from 1. The battleship replay button runs its 9 variable actions, then jumps to Gameboard. 19 jump-only buttons: Next/Previous buttons in the two multiplechoice courses, Next buttons in Modules 1, 2 and 4, and Replay buttons (Reset results, then a named jump) in battleship, PirateWars, shootout and Module 3.
- **Preview window:** one button per click owner, including jump-only ones. The help text adds "Then it jumps to Gameboard."; after a click the status ends "Jumped to Gameboard." and the log line reads, for example, "Mouse activation: Replay button (Add 1: PreviewStateScore from 3 to 4) then Next slide: Gameboard [not run: Reset results]".
- **Tests:**
  - Core (PackageHistoryChecks): new "A stored object click runs its Jump to slide after its variable actions, and nothing listed after the jump": a Set then a native named jump (an Add after it is dropped), Back afterwards, a jump-only Next button, a jumping click that is not the last activation (rejected, nothing changes), 6 jumps reported as not run (Previous from the first slide, missing slide, own slide, conditional, disabled, key press), an unsupported jump before the actions, a skipped Adjust variable after the jump, and player-button versus plain slide click triggers. The shared click fixture's trailing jump now names a missing slide, so older checks keep reporting it as not run.
  - WPF (NewProjectChecks): the stateful-object check now adds a "Gameboard" slide and checks the Next jump, its help text, status and log line, and the destination slide.
- **Not done:** jumps to scenes or on layers; conditional jumps; object state tracking; layer actions; Text actions; variable copies; no comparison with Storyline's own player (Storyline use is paused).
- **Measured on a fresh scratch copy** (TramaRamo.Core `19D97411651D4B9B606FB39EC234A8A5EF727A2EF5A3D3C2D62AF6FF74B11AA6`, app `96FE63B002137E6ABA3EE34384C07A9C6A9E86640E81EE85DCB5B3A00C098435`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1938 checks, 0 failed.**
  - Corpus: 30 of 30.

## Round 26 on Windows: corpus object click actions run in the preview (Claude Code, Windows)

- **Evidence first:** the read-only scans `round12-scripts/scan-onclick.ps1`, `dump-click.ps1` and `dump-owner.ps1` (outputs beside them) classify all 135 literal OnClick Adjust variable actions in the readable corpus:
  - 9 on one base-slide object with no condition: the battleship results slide's replay button (5 states, starts Normal), in the order Reset results, 1 True/False Set, 8 Number Sets, Jump to slide.
  - 55 on quiz feedback-layer Continue buttons (`feedBackLayer`), which need a layer model.
  - 71 slide-owned OnClick triggers conditional on an object state ("Selected" 70, "Normal" 1), which need object state tracking.
- **Core:**
  - Click owners may have states. They must start in Normal (`initState` empty or "Normal"), and no trigger anywhere in the slide part may refer to them (`IsTriggerTarget`), so nothing the preview does not track can disable, hide or test them.
  - A slide's base objects take clicks only when every layer says `modal="false"` and the slide has no OnClick trigger of its own (`SlideAllowsBaseObjectClicks`). Storyline's internal placeholder (`type="internal"`, `name="fakeTrigger"`, on the battleship results slide) is ignored.
  - An owner runs only when its click is whole (`ClosedObjectClickOwners`): every OnClick trigger is a closed Number or True/False literal action, except actions with no variable effect that come after the last variable action (or Reset results, anywhere). Any other Adjust variable, or a Jump to slide before the variable actions, leaves the owner out, since Storyline does not run triggers after a jump.
  - New `GetPreviewObjectClickOwners()` / `StoryPreviewObjectClickOwner`: per owner, its state count, how many actions run and the OnClick actions the preview does not run.
  - New `CanReadVariableDefault`: the preview reads a variable whose `verG` other variables share (Storyline writes this when variables are copied together; all 8 battleship Number variables share one), as long as the `verG` differs from every `g`. Editing defaults keeps the strict check.
  - Probe (`round26-probe`, copies of the 27 readable courses): 1 owner, 8 Number and 1 True/False click candidate (all 9 reachable actions); a preview session opens on all 27.
- **Preview window:** an object button's help text says when its state changes are not shown and which of its click actions the preview does not run. After a click the status ends "Not run in the preview: Reset results, Jump to slide." and the log line ends "[not run: Reset results, Jump to slide]".
- **Tests:**
  - Core (PackageHistoryChecks): new "Stored object click actions also run on owners with states, in Storyline's trigger order, and report what they leave out" (a 5-state owner with a Set and a True/False Set dispatched in order; 8 rejected variants: starts Disabled, targeted by another trigger, slide click trigger, modal layer, layer without `modal`, Jump before the actions, a skipped copy, a conditional Adjust variable; 2 accepted: non-modal layer, internal placeholder; shared `verG` readable but not editable). The shared click fixture now reads Reset results, the actions, then Jump to slide, as in the corpus.
  - WPF (NewProjectChecks): new "Independent preview runs stored click actions on an object with states and says which of its actions it does not run".
- **Not done:** layer actions (feedback layers); object state tracking (state conditions, Visited/Selected); running an object's Jump to slide; Text actions; variable-to-variable copies; no comparison with Storyline's own player (Storyline use is paused).
- **Measured on a fresh scratch copy** (TramaRamo.Core `30098CC1283A3E8050CD8DC2956939E4B3022B26A6467D9CD20EAC344C3E009B`, app `73070E4AD2B29048200AF4789B16094A8F2C7DA937A2BF5CC6708EC45E904C6A`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1937 checks, 0 failed.**
  - Corpus: 30 of 30.

## Round 25 on Windows: the preview runs stored True/False Set actions (Claude Code, Windows)

- **Evidence first:** the read-only scan (`round12-scripts/scan-adjustvar.ps1`, `scan-onstart.ps1`) found 58 True/False `adjustVar` actions, every one `op="ass"` with `useVar="false"`, the value in `boolVal` ("True"/"False") and `dblVal="0"`, all in Storyline's native trigger spelling: OnClick 25; OnStart 33 (slide-owned 25 unconditional and 1 conditional, `feedBackLayer` 7).
- **Core:**
  - The shared trigger check is now `TryClosedAdjustVariableTrigger`, with separate operand checks for Number (`TryClosedStoredNumberAction`) and True/False (`TryClosedStoredBooleanAction`: native spelling only, `ass`, `boolVal` exactly "True" or "False", `dblVal="0"`, a user True/False variable). Object and slide trigger enumeration are shared helpers.
  - New `StoryPreviewStoredBooleanCandidate`, `GetPreviewSlideStartBooleanCandidates` and `GetPreviewObjectBooleanCandidates`. Probe on copies of the 27 readable courses: 25 slide-start candidates (all of the unconditional slide-owned ones), 0 click candidates (the owners have states, layers or conditions, as for Number), and a preview session opens on all 27.
  - `StoryPreviewSession.BooleanValues`: transient values of the mapped user True/False variables, from their stored defaults. Slide start runs Number and True/False actions together; a blocked Number action blocks the whole visit, so neither kind changes. Object click dispatch applies True/False Sets for the same activations and commits them with the Number state (`StoryPreviewObjectNumberDispatchResult.BooleanChanges`).
  - Renamed for the wider scope: `RunStoredSlideStartActions`, `DrainSlideStartResults`, `PendingSlideStartResults`, `StoryPreviewSlideStartResult` (now with `BooleanChanges`).
- **Preview window:** the opt-in reads "Run stored slide-start Number and True/False actions". A new read-only list "Transient True/False variable values" (Tab index 6; media moves to 7). Log lines merge both kinds in source order, for example "Slide start: One (Subtract 1: Score from 3 to 2; Set True: Done from False to True)". Object buttons also appear for True/False click actions.
- **Tests:**
  - Core (PackageHistoryChecks): "Stored True/False Set actions follow Storyline's native form on slide start and object click" (Set False, Add 2, Set True in order; 12 rejected variants including lowercase "true", `toggle`, a Number or built-in variable and the reduced spelling; a blocked visit changes neither kind; a click Set with a rejected then accepted dispatch).
  - WPF (NewProjectChecks): the slide-start case now also covers a True/False Set, the new list and the merged log line; the Tab-order case expects the new indices.
- **Not done:** Text actions; variable-to-variable copies (`useVar="true"`); layer actions; object owners with states; no comparison with Storyline's own player (Storyline use is paused).
- **Measured on a fresh scratch copy** (TramaRamo.Core `342CA2D4518EF14D5D9DA16FFA040E312210D8B31E434A0874CBF7AFDC1B8429`, app `6F2C3B55FF47A898335AC2B52CFB21A7117D348688B6B45C2F49DACC78CB586D`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1935 checks, 0 failed.**
  - Corpus: 30 of 30.

## Round 24 on Windows: the preview runs stored slide-start Number actions (Claude Code, Windows)

- **Evidence first:** a read-only scan (`round12-scripts/scan-onstart.ps1`, `dump-trig.ps1`) of the readable corpus found 75 Number `adjustVar` actions on `OnStart`:
  - on the slide's own `sld/trigLst`: add 40, ass 7, all unconditional;
  - on layers (`sldLayer`, `feedBackLayer`): add 20, minus 8. The preview does not run layers.
  - Every corpus record uses Storyline's native spelling: trigger `verG`, `edit="all"`, `group="none"`, `copiedG`; all 11 `data` children (`slide showNav="false"`, a `shape` with or without the intersect lists); an 11-attribute `other` with `cuePoint="0"`, sometimes with the default `browserOptions`.
- **Finding about round 23:** its closed form accepted only a reduced spelling (no `verG`, `positiveCompletion`/`useRandom` on `other`), which no corpus record uses. A probe on copies of the 27 readable courses confirmed 0 object OnClick candidates before and after this round: with the native spelling now accepted, the remaining blockers are the owners (states, layers, conditions).
- **Core:**
  - One shared closed-form check (`TryClosedStoredNumberAction`) for a given event, accepting the reduced and the native spelling; anything else, including any condition, key press, state, media or unknown field, is rejected. Object OnClick discovery uses it too.
  - New `GetPreviewSlideStartNumberCandidates` (`StoryPreviewStoredSlideNumberCandidate`): base-slide `OnStart` actions in source order. Probe: 47 of the 47 slide-owned corpus actions (Add 40, Set 7).
  - `StoryPreviewNumberAddRule` and `StoryPreviewNumberChange` carry an `Operation` (default Add, so earlier callers are unchanged); the timeline evaluator applies Add, Subtract and Set and rejects an undefined operation or a non-finite result.
  - `StoryPreviewSession`: `RunStoredSlideStartNumberActions` (off by default). While on, every later visit (navigation, Back, a dispatched route) runs that slide's actions when its timeline starts, before timeline-end conditions read the values. Switching it on does not re-run the current visit. The TimelineStart observation stays queued for the other dispatchers. A blocked visit changes no value and is reported (`DrainSlideStartNumberResults`).
- **Preview window:** new checkbox "Run stored slide-start Number actions" (Tab index 4; the value and media lists move to 5 and 6). It is independent of the three exclusive timeline-end modes. Each visit is logged once, for example "Slide start: One (Subtract 1: Score from 3 to 2)".
- **Tests:**
  - Core (PackageHistoryChecks): "Stored slide-start Number actions follow Storyline's native OnStart form in source order" (Set 10, Subtract 0.5 and Add -2 around a navigation trigger; opt-in off by default and not retroactive; Back re-runs from the current value; 25 rejected variants; overflow blocked without a change) and "Stored object Number actions also accept Storyline's native trigger form".
  - WPF (NewProjectChecks): "Independent preview runs stored slide-start Number actions only after explicit opt-in and logs each visit". The Tab-order case now expects the new indices.
- **Not done:** layer OnStart actions; object owners with states; True/False and Text actions; authoring UI; no comparison with Storyline's own player (Storyline use is paused).
- **Measured on a fresh scratch copy** (TramaRamo.Core `F04ECE9F8744C8E05CC9BE42D3D1FFE4D01E60673EE84C43DA51B1CEF7AEEEA2`, app `AF9E80D8765AFA37796C05218F2AECD5C96A93C6A303C9C050A78CABAB1323E8`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1934 checks, 0 failed.**
  - Corpus: 30 of 30.

## Round 23 on Windows: the preview runs stored Number Subtract and Set actions (Claude Code, Windows)

- **Evidence first:** a read-only scan of the 27 readable corpus courses (`round12-scripts/scan-adjustvar.ps1`; three files are not ZIP archives) found Number `adjustVar` actions with `op="add"` (150), `op="minus"` (21) and `op="ass"` (15), all with `useVar="false"` and the literal in `dblVal`. Corpus hashes stayed 30 of 30.
- **Core:**
  - New `StoryNumberOperation` (Add, Subtract, Assign) with `StoryNumberOperations`: exact tokens `add`/`minus`/`ass`, the verbs Add/Subtract/Set, and `Apply`.
  - Stored object candidate discovery accepts the three tokens in the otherwise unchanged closed form; any other token (`mult`, `div`, `subtract`, a different case) still contributes nothing.
  - The candidate, rule and change records carry an `Operation` that defaults to Add, so earlier callers are unchanged. The object evaluator applies it, rejects an undefined operation, and rejects a non-finite result without changing state or dropping the observation.
- **Preview window:** the wording now says Add, Subtract and Set. Each activation's log line names every change, for example "Subtract 1: Lives from 3 to 2" (at most three, then "and N more"). The three read-only lists wrap long rows instead of clipping them at the minimum window size.
- **Tests:**
  - New Core case (PackageHistoryChecks): "Stored object Number Subtract and Set actions follow the native minus and ass tokens in source order". It covers minus 0.5, Set 10 and Add -2 in one trigger list, the token and verb set, rejected tokens, and subtraction overflow.
  - New WPF case (NewProjectChecks): "Preview log names each stored Number operation with its values and bounds long batches". The existing object-action case now also checks the log text.
- **Not done:** no authoring UI for these actions; timeline-event Number actions (`OnStart` and others) are still not run from stored triggers; not compared against Storyline's own player (Storyline use is paused).
- **Measured on a fresh scratch copy** (TramaRamo.Core `34ECB49F20F38950BF26D1E64AE727989885BC133C7FC206055900A155699C0F`, app `1F9B76F70C4CF62AB83A69D6EBA435D5090B42BB5AA93186891F4EB379DA7716`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1931 checks, 0 failed.**
  - Corpus: 30 of 30.

## Round 22 on Windows: the code is renamed TramaRamo (Claude Code, Windows)

- **Scope (the user's choice):** rename the code. Keep the working folder `C:\Dev\StoryCanvas-295` and the stored identifiers.
- **Renamed:** every `StoryCanvas.Core`, `StoryCanvas.App` and `StoryCanvas.*Checks` code name, 577 replacements in 344 files:
  - namespaces and `using` lines, XAML `x:Class` and `clr-namespace`, and `app.manifest`;
  - project references and embedded-resource names;
  - the runner's suite list and `Build.ps1`/`Verify-SignedRelease.ps1`;
  - the Node checks' resource paths and the test READMEs.
- **Files and folders:** 34 renames. `src/TramaRamo.App` and `src/TramaRamo.Core` with their `.csproj` files, and the 15 `tests/TramaRamo.*Checks` projects.
- **Assembly:** the Core library is now `TramaRamo.Core.dll`, so the release names follow: the dependency file, SBOM component `TramaRamo.Core/0.24.0` and `Verify-SignedRelease.ps1`.
- **Unchanged on purpose:** the working folder; the `StoryCanvas.Objects.v1` and `StoryCanvas.PngResources` clipboard formats; `%LOCALAPPDATA%\StoryCanvas`; the export script globals and `storycanvas-*.js` resource file names; the `storycanvas-…-v1` schema identifiers; the course `identifier`; the installer UpgradeCode and user-data root; the `StoryCanvas.ico` asset; and history (`docs/`, handoff folders, patches, evidence logs, `Validate-0.23.ps1`, the stale root `manifest.json`).
- **Fixed during the round:** `Validate-0.24.ps1` chose the WPF output folder by `$name.StartsWith('StoryCanvas.')`. After the rename the WPF suites were looked for in `net10.0` and failed with "dotnet-<path> does not exist". The check now uses `TramaRamo.`.
- **Node checks** (on a scratch copy, against the renamed resource paths): player runtime 22, SCORM adapter 40, bootstrap 21, integrated 14, location 22, resume bootstrap 9, and browser player 30 in Chromium. All pass with the same counts as before. The remaining Node checks read only generated output, not source paths.
- **Snapshot before the rename** (the folder is not a git repository): `C:\Dev\StoryCanvas-validation\2026-11-25-checkpoint-295\round22-pre-rename-snapshot` (855 files).
- **Session guidance:** `C:\Dev\StoryCanvas\CLAUDE.md` now points at `src/TramaRamo.App/LiveTextBlock.cs` and the `TramaRamo.exe` process.
- **Published payload:** ReleaseInventoryChecks --inspect on the freshly published dist/v0.24/app passed (5 files: TramaRamo.exe, TramaRamo.dll, TramaRamo.Core.dll, deps and runtimeconfig; SBOM TramaRamo 0.24.0 and TramaRamo.Core 0.24.0).
- **Measured on a fresh scratch copy** (TramaRamo.Core `49E70588FC9569EA284866B0FFA22BA4932F026892D04E3488EBB871511AF9F0`, app `7D8B0257F0D0C5848EA6B4DC8DB4A93602AC16B1B961860884E8275E01B3A709`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1929 checks, 0 failed.**
  - Corpus: 30 of 30.

## Round 21 on Windows: the installer family is renamed TramaRamo too (Claude Code, Windows)

- **The user asked for the installer family to be renamed as well.**
  - **Renamed:** the installer policy's product name (`TramaRamo`) and per-user install folder (`Programs/TramaRamo`). The component-manifest verifier and the identity-ledger product check use the same names through `StoryProductNames`.
  - **Kept on purpose:**
    - the UpgradeCode `e6d17f93-2b57-4426-943d-3bb7775fdf60`, which is the family Windows Installer upgrades, so a TramaRamo MSI would upgrade an earlier StoryCanvas one;
    - the preserved user-data root `LocalAppDataFolder/StoryCanvas`, because round 20 kept the app's data in `%LOCALAPPDATA%\StoryCanvas`;
    - the `storycanvas-…-v1` schema identifiers;
    - the component-GUID derivation seed. The renamed files already derive new component GUIDs; no MSI has ever been built or shipped.
  - **Consequence:** an identity ledger must name the current product. A ledger written with `"product_name":"StoryCanvas"` would now be rejected. No real ledger exists yet.
- **Tests:**
  - **New ReleaseInventoryChecks case (now 29):** "The TramaRamo installer keeps the original upgrade family and the StoryCanvas user-data folder". It checks the product name, install folder and entry point, the exact original UpgradeCode, and the preserved StoryCanvas data root.
  - **Updated:** the installer policy assertions and the two identity-ledger fixtures use the new names.
- **Docs:** `installer-policy-plan-contract.md` and `installer-component-plan-contract.md` now state the TramaRamo names and why the UpgradeCode and data root are unchanged. They were edited after the full run's copy was taken; no suite reads them.
- **Published payload:** ReleaseInventoryChecks --inspect on the freshly published dist/v0.24/app passed (5 files; the installer policy reads TramaRamo, Programs/TramaRamo, UpgradeCode e6d17f93-2b57-4426-943d-3bb7775fdf60, user data LocalAppDataFolder/StoryCanvas).
- **Measured on a fresh scratch copy** (Core `7F50A9D0B7D637BA45CBB89F6E62BC5A91304BAB1A878297113E58B7252BD11E`, app `48BAE17226635A74D774BC1B3724C5D9ACA67C6B597AB25A12DD8396A184926E`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1929 checks, 0 failed.**
  - Corpus: 30 of 30.

## Round 20 on Windows: the product is renamed TramaRamo (visible name and exe) (Claude Code, Windows)

- **Scope (the user's choice):** the visible name and the exe are renamed; code names and stored identifiers are not. "Trama" means plot and "ramo" means branch.
- **Renamed:**
  - **Visible text:** 54 strings in the app and Core:
    - window and dialog titles, the header text and logo name, the preview window title;
    - help text and error and status messages;
    - the diagnostics report heading;
    - the default file names " - TramaRamo.story", "TramaRamo diagnostics.txt" and "TramaRamo-course".
  - **Exe:** the app assembly is now `TramaRamo` (`TramaRamo.exe`, `TramaRamo.dll`, `TramaRamo.deps.json`, `TramaRamo.runtimeconfig.json`), with Product and AssemblyTitle set to TramaRamo.
  - **Release code:** the new `StoryProductNames` holds these names. The release inventory, security review, dependency, deployment and SBOM evidence, plus `Build.ps1` and `Verify-SignedRelease.ps1`, use them.
- **Kept as StoryCanvas (stored identifiers and code):**
  - namespaces, `StoryCanvas.Core.dll` and the source folders;
  - `%LOCALAPPDATA%\StoryCanvas\{Recovery,Session,RecoveryTrash}` and the messages that name those folders;
  - the clipboard formats `StoryCanvas.Objects.v1` and `StoryCanvas.PngResources`;
  - export player and SCORM script globals and resource names;
  - the `identifier` written into new courses;
  - the SCORM identifier prefix and temp-folder prefixes;
  - the installer family (product_name, `Programs/StoryCanvas`, UpgradeCode and ledger).
- **Exported courses:** their visible text never named the product, so exported HTML and SCORM output is unchanged.
- **Tests:**
  - **New WPF guard (NewProjectChecks):** "People see the TramaRamo name in the window, header, assembly and release files, while stored StoryCanvas identifiers stay unchanged". It checks the assembly, Product attribute and DLL name, the live window title and header, that the clipboard format and app-data folder names are unchanged, and runs a source sweep that fails on any visible StoryCanvas text. Putting "StoryCanvas diagnostics" back into a title makes it fail.
  - **Updated:** release-inventory fixtures use the new file names. Three title assertions in NewProjectChecks use the new titles.
  - **Fixed during the round:** my test edit had also renamed the installer policy's ProductName, so the release suite stopped at 10 of 28. Those two assertions are back to "StoryCanvas", and the suite passes 28 of 28.
- **Real payload check, and two release defects found by it:** `ReleaseInventoryChecks --inspect` had only ever run against fixtures. Pointed at the real published `dist/v0.24/app`, it found two defects that predate the rename; round 19's payload, with the old names and the old checker, fails the same way (`round20-inspect/r19-control.*`):
  - **The Core library had no version,** so it was published as `StoryCanvas.Core/1.0.0` against product 0.24.0, and SBOM creation threw "unexpected project component". Fix: `<Version>0.24.0</Version>` in `StoryCanvas.Core.csproj`.
  - **`Build.ps1` published `.pdb` debug files,** which the release security review rejects. Fix: publish with `-p:CopyOutputSymbolsToPublishDirectory=false` (the app's own symbols) and `-p:AllowedReferenceRelatedFileExtensions=none` (the referenced Core project's `.pdb`; the first property alone still left it in).
  - These are build-script changes only. The 34 suites ran on this source with the first property; afterwards `Build.ps1` was rerun on a fresh copy with both properties (0 warnings) and its `dist/v0.24/app` was inspected (`round20-inspect/inspect-buildps1.json`).
  - **After both fixes,** inspecting the freshly published payload (TramaRamo.exe, TramaRamo.dll, StoryCanvas.Core.dll, deps and runtimeconfig): **passed (5 files: TramaRamo.exe, TramaRamo.dll, StoryCanvas.Core.dll, deps and runtimeconfig; security review, dependencies, SBOM with TramaRamo 0.24.0 and StoryCanvas.Core 0.24.0, PE architecture and native-absence all pass)**.
- **Measured on a fresh scratch copy** (Core `7FA1C6A82262540C7DC3F6B8854ED135411B653EEEFDC632C642D5CDC5B99601`, app `94CE7DC1E088C3BFFCFE4770A13F03E4C536C11DA1D7E3588587220D3C2EE7C2`, which is now TramaRamo.dll):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1928 checks, 0 failed.**
  - Corpus: 30 of 30.
- **Not changed:** the earlier live UI Automation scripts in the validation folder look for `StoryCanvas.exe`. They are evidence from older builds; new live runs must target `TramaRamo.exe`.

## Round 19 on Windows: Number conditions with all six comparisons (Claude Code, Windows)

- **Feature:** a Number condition can now compare its variable with a value using any of six operators. Before, only "is equal to" was available.
  - The six operators: is equal to (==), is not equal to (!=), is less than (<), is less than or equal to (<=), is greater than (>), is greater than or equal to (>=).
  - **Add condition** has a new Comparison list; Equal is the default.
  - **Edit condition** (renamed from "Edit condition literal") changes the comparison and the literal together, in one Undo step.
  - The condition list, the flow map summary, status messages and preview evaluation all use the stored comparison.
- **Where the tokens come from (read-only research, no Storyline run):**
  - The 27 readable corpus courses store `eq` (608), `gte` (6), `lte` (3) and `lt` (2) for Number-versus-value conditions.
  - Storyline 360's own player (`player/*/html5/lib/scripts/slides.min.js`) labels exactly `lt`, `gt`, `lte`, `gte`, `eq` and `noteq` (plus the text-only `iceq`/`icneq`).
  - `Articulate.Bridgewater.dll` contains the same names. So greater-than is `gt` and not-equal is `noteq`; `ne`/`neq` are rejected.
- **Contract kept closed:**
  - The editable form is unchanged apart from `op`: 13 fields, empty `varG2`, `dataType="value"`.
  - Storyline's own `lt`/`lte`/`gte` records carry a leftover `varG2` variable reference. They stay read-only, and the flow map shows them as "Condition present (not evaluated)".
  - Unmapped spellings (`ne`, `neq`, `GTE`, `iceq`, `icneq`, empty) are neither editable nor run in preview.
- **Core API:** `StoryNumberComparison` and `StoryNumberComparisons` (token, symbol, words, evaluation).
  - `AddNumberEqualsCondition` takes an optional comparison, and `UpdateNumberCondition` edits the comparison and literal.
  - The condition records and preview rules carry `Operator`, which defaults to Equal, so existing callers are unchanged.
  - Variable rename and delete reuse the same resolver, so conditions with any comparison count as references.
- **Wording:** "equality" in the editor, dialogs, Data tab and preview window now reads "Number condition" or "comparison". Ten name and wording strings in existing WPF assertions were updated to match; their behavior checks are unchanged.
- **New tests:**
  - **Core (PackageHistoryChecks, now 131):** all 6 operators × 3 literals. Each stores the exact token in the 13-field form, reopens with its operator, display and flow-map summary, and evaluates and navigates correctly in preview and in the session with Score = 3.
  - Also covered in Core: an operator-only edit changes only `op`; operator plus literal is one Undo; an unchanged pair keeps Redo; the literal-only edit keeps the operator; unsupported values are rejected; unmapped spellings and the native leftover-`varG2` form stay read-only.
  - **WPF (NewProjectChecks, now 50):** the Add dialog lists the six comparisons by name with Equal first. Adding "less than 4" stores `lt`, shows "CompareScore < 4" and is announced in words. Editing to ">= 2.5" keeps the identities and variable, and one Undo reverts it.
  - **Mutation control:** making "less than" inclusive fails the Core case.
- **Measured on a fresh scratch copy** (Core `9CF54E3B2665299031C9D44CF04F2DB0905E9D91C66A97C41A44CD2DFE955095`, app `92D9C8AE5A96C4EB8730D767CC37D3BB2179ADD9BBA21118ACF0CE8B1003B306`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1927 checks, 0 failed.**
  - Corpus: 30 of 30.
  - The full run's NewProjectChecks build had one test-only nullable warning (CS8602) in the new case. It was fixed, and NewProjectChecks was rebuilt and rerun: 50/0, 0 warnings (`round14-r19warn-*`). The app build had 0 warnings throughout.
- **Not checked:** whether Storyline 360 opens and runs a course with `noteq` or `gt` written by StoryCanvas. The tokens come from Storyline's own player and model, but no round trip was run because Storyline use is paused.

## Round 18 on Windows: decoder errors shown as one short line, and the authoring, JPEG, metadata and runner items reconciled (Claude Code, Windows)

- **Defect: image decoder failures reached the error banner raw.** The JPEG item claimed "bounded decoder-error diagnostics", but a Windows imaging (WIC/COM) or file-format exception went straight to the banner: any length, several lines.
  - **Fix:** `DescribeImageFailure` (in `MainWindow.PngCodec.cs`) turns those failures into one line, "Windows could not decode this image: …", capped at 240 characters of the original message. Import, crop, rotate and flip use it. The editor's own validation messages pass through unchanged.
- **New WPF test (ImageResourceChecks, now 41):** "Image import states its limits in help text and shows a decoder failure as one short line without changing the package".
  - A 5,000-character, three-line COM failure shows as one line under 300 characters.
  - "Choose a JPEG file no larger than 1 MiB." passes through unchanged.
  - The import command's name and help still state baseline JPEG support, 1 MiB, 16 million pixels and that the original file is unchanged.
  - The package and history are untouched.
- **Runner check (line 17's stale-timestamp item):** in an already built scratch copy, a failing probe case was added to a test file backdated to 2020. The runner (`-t:Rebuild`) compiled and ran it and exited nonzero (`round18-timestamp-*`).
- **Reconciliation:** 15 items marked tested, each against named passing cases:
  - initial states, triggers and variables;
  - the November 25 repairs, the superseded v244 record and the runner items;
  - NewProjectChecks failure context;
  - the four JPEG items and the three metadata items.

  Native-only parts the items already set aside stay out of scope (JPEG families, native metadata reading).
- **Still `[~]`:** the notes dialog item (real screen reader review).
- **Measured on a fresh scratch copy** (Core `C28FC154829D6BF0E1FDFE671DAB1A81D813FA2655E6DB4400362E236B8900DA`, app `CDC9E6DDAE4D2FCA61CECB0413CC0DEB5A088FBF30F99FEB5721F7B7C617A4B7`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1925 checks, 0 failed.**
  - Corpus: 30 of 30.

## Round 17 on Windows: preview checklist reconciled with its tests (Claude Code, Windows)

- **Reconciliation:** 9 preview items were still `[~]` ("Windows tests remain") although their Core and WPF cases already pass on Windows. Each was checked against what its case asserts before it was marked:
  - the preview clock, bounded seek and navigation history;
  - relative Next/Previous evaluation, stored-trigger projection and dispatch;
  - typed Number Add Literal evaluation, the unified planner and the atomic session commit;
  - automatic advance;
  - synthetic object-activation evaluation.
- **Gap closed, new Core test (PackageHistoryChecks, now 130):** "Stored automatic advance stops at its scene's end and ignores question-bank and unassigned slides". The automatic-advance item claimed these boundaries, but only the single-scene last-slide case was tested.
  - A two-scene control captures both automatic slides and advances within the second scene.
  - The last slide of the first scene doesn't cross into the next scene.
  - The same automatic slide inside a question bank, or in no scene, is not captured and never advances.
  - **Mutation control:** removing the question-bank/unassigned filter fails the case.
- **No product change this round.**
- **Left `[~]` with notes:** object `OnClick` dispatch (a live check with real mouse and keyboard input remains) and base-object activation observations (native rendering, hit testing, hover and states remain).
- **Measured on a fresh scratch copy** (Core `B5F6A7552C5007EB72410D1F27E5B71F1D296A63F6E49167C1E4552DF724457E`, app `0E9C570F54B49255E90A8ED9FFC84B41003CC8A39E9CEB8824C4AD93B32E85A2`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1924 checks, 0 failed.**
  - Corpus: 30 of 30.

## Round 16 on Windows: preview window Tab order, layout and Number values (Claude Code, Windows)

- **Defect: Tab ran out of visual order in the preview window.** After Play, Tab jumped back up into every row of the three read-only lists (Number values, media timeline, event log): one extra stop per row.
  - **Fix:** list rows are no longer Tab stops. Each list stays one Tab stop, and its rows stay focusable for the arrow keys.
- **Change: the preview window opens with focus on the timeline slider,** its first Tab stop. Before, nothing had focus.
- **New WPF tests (NewProjectChecks, now 49):**
  - **Tab order:** walked with WPF's own internal Tab algorithm (`KeyboardNavigation.GetNextTab`), so no foreground window is needed. The order must run top to bottom and left to right on screen: timeline, opt-ins, Number values, media, object action, log, destination, Play.
  - **Minimum size (500 × 520):** no control's right edge passes the content width, and scrolling to the bottom brings the transport buttons into view.
  - **Number values:** under a de-DE culture the rows read "PreviewRate = 2.5" and "PreviewOffset = -1250.75", with no comma. The list keeps its name and read-only help, isn't editable, and is in Tab order.
  - **Before the fix,** the Tab-order case failed with the four list rows after Play.
- **Checklist:** the Number values item is marked tested; the action-log and preview-accessibility items get progress notes and stay `[~]`.
- **Measured on a fresh scratch copy** (Core `87DDFC709D19AC109355FAEDE6B694FA041C5181A4DFE6B296DFEADDADD1870A`, app `7FE18BEEEDD693F2226E6488F7BE1B4A313B3E3AA087E335F54C2550CCA6C147`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1923 checks, 0 failed.**
  - Corpus: 30 of 30.
- **Not covered:** screen-reader announcement of the lists, and keyboard focus in an activated foreground window.

## Round 15 on Windows: one bounded PNG codec, and a stricter pixel-transform gate (Claude Code, Windows)

- **Defect: crop, rotate and flip were offered for a `.png` resource that wasn't a PNG.** The gate checked only the file extension and size, so a mislabeled image enabled the buttons and then failed with an error.
  - **Fix:** `CanTransformPicturePixels` also requires the PNG signature. File replacement keeps its own, separate gate, so it stays available for JPEG, oversized and mislabeled images.
- **Refactor: one PNG codec.** The new `src/StoryCanvas.App/MainWindow.PngCodec.cs` holds `DecodeBoundedPng` and `EncodePicturePng` (with its bounded stream, renamed `BoundedPngStream`).
  - PNG file import, JPEG normalization, crop, rotate and flip all go through it: 1 MiB, 16 million pixels, container and scanline validation, one static frame, every row decoded.
  - Before, file import and transforms each had their own decoder; the transform copy skipped the frame-count check and the full row decode.
  - Each caller keeps its own pixel-limit message ("PNG file import currently supports…", "Picture transforms support…").
- **New tests:**
  - **Core (PortableImageResourceChecks, now 82):** transform eligibility at exactly 1 MiB (allowed), 1 MiB + 1 (refused), non-PNG bytes in a `.png` (refused) and a JPEG resource (refused). Replace from file stays available in every case.
  - **WPF (ImageResourceChecks, now 40):**
    - a JPEG-bound picture keeps Replace from file while all five pixel buttons are disabled;
    - import and transforms agree on all 9 PNG stream vectors; transforms accept exactly 16 million pixels and refuse 4001 × 4000; a source sweep fails if PNG is encoded or decoded outside the codec file.
  - **Mutation control:** without the signature check, the mislabeled case fails.
- **Checklist:** 3 items marked tested (the transform gate, shared encoding, shared decoding).
- **Measured on a fresh scratch copy** (Core `00F8B2E341CAEA3CAA1E8B8AAA7D403720C386416733092E75B8313D210C91EB`, app `36E6EC44232D4EFA93A296B2CF1209A61FCB98A9D0AF1A2AF4583DB653917073`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1921 checks, 0 failed.**
  - Corpus: 30 of 30.
- **Incident, fixed the same round:** a mutation command's `cd` failed, and PortableImageResourceChecks ran inside `C:\Dev\StoryCanvas` (the older ChatGPT checkpoint, not ours to edit). It created four `bin`/`obj` folders and `.dotnet-cli`, and rewrote `docs/portable-image-resources-check-results.json`. All five folders were new (no item older than the run) and were removed. The JSON was restored from `Downloads/StoryCanvas_0.24_RECONCILED_CONTINUATION_UNTESTED_SOURCE (1).zip`, and the tree now matches that zip 835 of 835 (plus the existing `CLAUDE.md`). Only folder modification times changed. Mutation runs now check the directory first.

## Round 14 on Windows: focus returns after the crop and caption dialogs (Claude Code, Windows)

- **New WPF test (ImageResourceChecks, now 38):** "Shown editor returns focus to Crop after the crop dialog cancels or commits, and the empty caption viewer focuses Close then returns to Inspect".
  - The editor window is shown off screen and never activated, so the product's `IsVisible` focus-return paths run. Before, the test window was never shown and those paths were skipped.
  - Checks: focus returns to Crop after Cancel (package unchanged) and after a committed crop; the empty caption viewer opens with focus on Close; closing it returns focus to Inspect caption tracks.
  - **Test technique:** in a window that is not active, `UIElement.Focus()` sets only logical focus, and only while nothing in the window has focus. The test clears logical focus before each dialog, so the focused element afterward is the one the product chose.
  - **Mutation control:** removing the Crop focus call fails the case ("focused none"), and so does removing the empty-viewer Close focus.
  - Recovery preference reads during the shown window go to the test's temporary folder, not the user's profile.
- **No product source change.** Both behaviors were already in the source; they were untested.
- **Checklist:** 2 items marked tested (empty caption dialog focus on Close; focus return to Crop).
- **Measured on a fresh scratch copy** (Core `A9F88AFB27FD4D1F48A469A5C6A256FE19BA32C8E7CA2D54F716363CBCEEA86A`, app `9F352BA070E2251DC229B65CBB70FF504AA45AC902C9FE4953200BFB2DF734CE`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1918 checks, 0 failed.**
  - Corpus: 30 of 30.
- **Not covered:** keyboard focus in an activated, foreground window. That needs a live UI Automation run, which takes the foreground.
- **Scripts:** `round12-scripts/run14.sh` (run.sh pointed at this session's scratchpad) and `docs14.js`.

## Round 13 on Windows: singular counts in messages, and tests for the remaining image items (Claude Code, Windows)

- **Defect:** about 20 editor messages put a count before a plural noun, so a count of 1 read "1 slides", "1 objects", "1 matches" or "1 compatibility notices".
  - **Fix:** a new `Counted.Of(count, singular, plural)` formats the count and chooses the noun. It is now used for status, dialog, flow map, timeline and find/replace messages. "N of M slides match" also agrees at 1.
  - **Left alone:** group-member and multi-selection counts, which are always two or more.
  - **Test fix:** NewProjectChecks expected "1 slides selected"; it now expects "1 slide selected".
- **New tests:**
  - **Core (PortableImageResourceChecks, now 81):** six cases:
    - restore needs a nonempty, still-matching version GUID;
    - lower-case checksum hex verifies;
    - the same asset GUID in other letter case is a no-op that keeps Redo;
    - default size fits the canvas with a one-pixel minimum (3000×1 → 640×1, 1×2000 → 1×460);
    - the lowest free positive picture ID is taken;
    - duplicate slide relationship IDs leave the image unresolved for editing.
  - **WPF (ImageResourceChecks, now 37):**
    - a file replacement is refused when the picture's image changes while the file picker is open;
    - count messages use the singular for one item, with a source sweep that fails on new "{count} slides"-style messages.
  - **Note:** the in-flight rule lives in the editor, not in Core. Core identifies a picture by ID, and the editor compares the image binding before committing.
- **Checklist:** 10 more image items are marked tested. Three were already asserted inside existing cases and are now named.
- **Measured on a fresh scratch copy** (Core `42F3E7ABF9F8FA770BF224F60BAD4EEFFC260DC9AF27089B1B23222EF5F97478`, app `BC13096B410AD0E842AF7F1AFC84F44B67FE00E97EBB3AFCE5965887E4CA049A`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1917 checks, 0 failed.**
  - Corpus: 30 of 30.
- **Storyline (round 6 course check):** started on Screen 2, then paused at the user's request before any box value was read. See `storyline-roundtrip/d5/D5-RESULTS.md`.
- **Product name:** the user is renaming the tool to TramaRamo. Nothing in the code is renamed yet; that will be its own round once the scope is decided.

## Round 12 on Windows: screen-reader announcements, a testable crop dialog, and reconciled image checklist items (Claude Code, Windows)

- **Defect: no message in the app was ever announced to a screen reader.** WPF's `AutomationProperties.LiveSetting` does nothing by itself. The element must also raise UI Automation `LiveRegionChanged`, and nothing did. The status bar wasn't a live region at all, so results such as "Cropped the picture…" or "Saved copy…" and every error were silent.
  - **Fix:** a new `LiveTextBlock` raises the event once layout settles, whenever its text changes to something nonempty while it and its containers are visible.
  - **Where it's used:** the status bar, 33 dialog validation, warning and status messages, the crop dialog and the find/replace match count.
  - **Quiet background updates:** automatic recovery snapshot results update the status bar without being announced.
- **Defect: six live messages had fixed accessible names.** In the HTML export, diagnostics, preview, prior-session, course metadata and slide notes dialogs, a screen reader would have read the fixed name, such as "Slide notes validation", instead of the message. Those labels are now help text.
- **Defect: the find/replace Find and Replace with fields had no accessible name.** They are now labelled, with Alt access keys. The match list is named, and Find all is the default button.
- **Crop dialog:** it is now a class behind a test seam, so the real dialog is tested.
  - Left gets focus when it opens.
  - Every field is announced by its label.
  - Invalid input is announced and returns focus to the first field.
  - A whole-image rectangle explains that there is nothing to crop; before, it closed silently and did nothing.
  - Input is parsed with the invariant culture.
- **Tests:** three new WPF cases in ImageResourceChecks (now 35 cases):
  - the real crop dialog, from focus to one-Undo commit;
  - all four routed rotate and flip commands, each named, focusable, pixel-exact and undone in one step;
  - status and validation announcements, with a source sweep that fails if a message becomes a plain or fixed-name text block again.

  NewProjectChecks now asserts help text, an empty name and `LiveTextBlock` for the metadata and notes messages.
- **Out-of-process check** (`round12-live/live-region.ps1` in the validation folder): a UI Automation client listens only to the StoryCanvas process, against the built app and a scratch copy of a corpus course. Result: passed: pass — open course: status bar announces the result; pass — find/replace: the match count is announced by its own text. The first status message after launch can come before WPF learns that a client is listening, so that step is reported but not required. Control: the round 3 build fails the same check, with no events and an unnamed Find field (`round12-live/old-build-control.json`). Seen during the check: the find/replace status says "1 matches".
- **Checklist:** 41 `[~]` image, caption and media items are now marked tested, each naming the passing Windows case. Items with no matching case stay `[~]` with the reason, for example returning focus to Crop after closing, empty-caption focus on Close, and checksum, casing and ID-allocation details.
- **Measured on a fresh scratch copy** (Core `AFE47172556E7F78506F907A9D84338C17B604197FD35EAAB08DA8E80AAAEE35`, app `EA8D34BA6DDCABAC85229ACEC1BED7AC3F81E51B3431EDF1469FA8D16AFEDC2D`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1909 checks, 0 failed.**
  - Corpus: 30 of 30.
- **Not covered:** NVDA, JAWS and Narrator listening; focus return after closing modal dialogs in a shown window; native Storyline acceptance.

## Round 11 on Windows: screen-reader structure checks for exported courses (Claude Code, Windows)

- **New harness:** `tests/html-player/browser-aria-check.mjs` reads Chromium's accessibility tree (what a screen reader is given) for the accessible player and the SCORM runtime. It checks:
  - page language and title;
  - skip link as the first Tab stop;
  - exactly one banner, navigation and main landmark, and the course title as the one level-1 heading;
  - one navigation list entry per slide, matching the manifest;
  - each slide is a region named by its own level-2 heading, which comes first;
  - authored bullets announced as a list of items and the subscript announced;
  - every image named, and one nonempty status message.

  In the player it also checks Next: the status message says "Slide 2 of 3: Second slide", `aria-current="page"` moves to the second link, only the second region stays exposed, and focus lands on its heading.
- **Result:** 46 of 46 on the current output, so no announcement defects were found. Against the round 8 output it fails 4, all on lists and subscripts. The earlier impression that `aria-current` was missing came from Playwright's snapshot format, which omits it; the DOM has it.
- **Node and browser:** 10 scripts, all pass (accessibility 218, accessibility tree 46). No Core change, so the round 10 full-suite result stands (Core `3E1232D8062D05979F0205BFB29C30328637AE2976FBDCAE5CC4FF7AC4D86585`, 34 of 34, 1,906 checks).
- **Not covered:** this is Chromium's tree, a proxy. Announcements in NVDA, JAWS or Narrator still need a person or a screen-reader harness.

## Round 10 on Windows: exported lists, subscript/superscript and paragraph spacing (Claude Code, Windows)

- **Lists:** authored bullets and numbering now export as real `<ul>`/`<ol>` lists. Consecutive list paragraphs share one list, and the browser draws the markers.
  - Screen readers announce them as lists.
  - The marker is never added to the text, so the exported text still equals the authored text exactly.
  - Bullet characters map to a closed set of list styles: disc, circle, square, dash, check and arrow, covering the common Wingdings bullets. Anything else becomes a disc.
  - Numbered lists count from 1 per list. The editor's running count across a whole text box is an approximation and is not copied.
  - The list indent is 1.5em of each item's own scaled size, so markers always fit inside the box. A first attempt indented by the page's 16 px; the browser check caught it at 1280 px.
- **Subscript and superscript** (Storyline `Elevation`) export as `<sub>`/`<sup>` at 65%, as the editor draws them.
- **Paragraph spacing before and after** exports in the same units as run sizes. It scales with the slide, and in the reading column it is proportional to 1rem.
- **Tests:**
  - **New package-history case:** a course carrying Storyline's own `ListStyle` and `Elevation` records. It checks two real lists with no marker text, `sub`/`sup`, 12/6 pt spacing (16/8 canvas px), and exact text.
  - **Browser fixture:** the generator now writes a bulleted checklist with a subscript.
  - **Accessibility harness:** 218 assertions, including that list markers have room at every zoom level.
- **Measured on fresh scratch copies** (Core `3E1232D8062D05979F0205BFB29C30328637AE2976FBDCAE5CC4FF7AC4D86585`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1906 checks, 0 failed.**
  - Node and browser, 9 scripts, all pass: player 22, Chromium player 30, accessibility 218, SCORM 106, real-browser SCORM 25.
  - Corpus: 30 of 30.
  - Screenshots are in `round10-node-182045/shots` in the validation folder.
- **Not covered:**
  - Line spacing within a paragraph (not read by the editor either).
  - Embedded fonts.
  - List nesting levels.
  - Storyline's own numbering formats (letters, roman numerals): these export as 1, 2, 3.

## Round 9 on Windows: exported text keeps each run's authored size and formatting (Claude Code, Windows)

- **Gap closed:** exported HTML, the accessible player and SCORM output drew all slide text at one size (16 px). Each text run now carries its authored formatting:
  - size, in the units of Storyline's Font Size box (the same units the editor draws: points × 4/3 slide-canvas px);
  - font family, with a system fallback;
  - bold, italic, underline and strikethrough;
  - paragraph alignment.
- **How sizes scale:**
  - **Wide screens:** sizes scale with the slide through a container query (`--fs × 100cqw / --canvas-w`), never below 0.75rem.
  - **Reading column at 900 px and below:** sizes keep their proportions around 1rem (24 canvas px, 18 pt), clamped to 0.875–2.5rem.
- **Safety:**
  - **Exact text:** runs are exported only when they reproduce the mapped text exactly. Otherwise the plain text is written as before.
  - **No CSS injection:** inline styles carry only closed values (a number, a whitelisted family name, fixed keywords, `#RRGGBB`), so authored data cannot inject CSS.
  - **Readable color:** authored colors are kept only at 4.5:1 or better against the object's own fill (or white, since slide backgrounds are not exported). On a solid fill that fails, the more readable of near-black and white is used.
- **Tests:**
  - **New package-history case:** checks size, font, emphasis, color contrast and font-name injection.
  - **Accessibility harness:** now 164 assertions. It measures every run's computed size at 1280, 200% and 400%, and checks that larger authored text renders larger. Against the round 8 output it fails (0 sized runs).
- **Measured on fresh scratch copies** (Core `BFC7DB259AA0B32B9F39D281C00AB7CCE69106AAB1D3EB07A296A974739180D8`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1905 checks, 0 failed.**
  - Node and browser, 9 scripts, all pass: player 22, Chromium player 30, accessibility 164, SCORM 106, real-browser SCORM 25.
  - Corpus: 30 of 30.
  - Screenshots are in `round9-node-final-175417/shots` in the validation folder.
- **Not covered:**
  - Bullets and numbering, superscript and subscript, line spacing.
  - Fonts are named, not embedded: a reader without the font sees the system fallback.
  - Exact Storyline line breaks.

## Round 8 on Windows: zoom, text-spacing, high-contrast and focus checks for exported courses (Claude Code, Windows)

- **New harness:** `tests/html-player/browser-a11y-check.mjs` runs real Chromium against generator output (`STORYCANVAS_EXPORT_ROOT`) for both the accessible HTML player and the SCORM runtime. At 1280, 640 (200% zoom) and 320 × 256 (400% zoom, WCAG 1.4.10) it checks:
  - no horizontal scrolling;
  - every link and button on screen;
  - slide-navigation entries not overlapping;
  - no text hidden by overflow, also under WCAG 1.4.12 text spacing;
  - a visible focus indicator on every Tab stop.

  It also checks forced colors (no opt-outs, button borders, focus rings) and reduced motion. The generator now also writes the player folder and a paragraph-length text box.
- **Defects found and fixed in the export CSS** (`StoryHtmlExportWriter.BuildHtmlStyles`, shared by static, player and SCORM output):
  - **Text cut off:** `.object{overflow:hidden}` cut off text at 200% and 400% zoom and under text spacing, in up to 4 boxes per page. Text boxes now never hide text. At 900 CSS px and below, slides become one reading-order column (objects `position:static`, no fixed size), so text reflows.
  - **Navigation overlap:** in the flex slide navigation, list markers were drawn over the previous link ("Slide 12. Second slide3."). They now sit inside each item.
- **Proof:** the new output passes 128/128. The earlier output fails: 8 clipping failures before the fix, then 6 navigation-overlap failures. Screenshots of the 100% and 400% player are in `a11y-browser/course-3` in the validation folder.
- **Measured on fresh scratch copies** (Core `E8176A839983448BEA8CF58C43B9C41EE3B19F09CED5C327A1A4CEBD572EC1B5`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1,904 checks, 0 failed.**
  - Node and browser, 9 scripts: player 22, Chromium player 30, accessibility 128, SCORM 106, real-browser SCORM 25.
  - Corpus: 30 of 30.
- **Not covered:**
  - **Font sizes:** exported text is rendered at one size (16 px), not each run's authored size. This is a fidelity gap, separate from accessibility.
  - Screen-reader announcements and a real LMS.

## Round 7 on Windows: real-browser SCORM 1.2 check against a synthetic LMS (Claude Code, Windows)

- **New:** `tests/scorm12-runtime/output-generator` is a small console project that is not a validation suite. It builds a three-slide new course and writes the resume-enabled SCORM runtime folder through the same Core chain as the HTML export dialog, then verifies it with `VerifyResumeOutput`.
- **New harness:** `tests/scorm12-runtime/browser-sco-check.mjs` loads that real output in Chromium inside a synthetic SCORM 1.2 LMS frame. Everything is served through Playwright request routing under `http://lms.test/`; there is no listening port, and any other request is aborted and counted.
- **25 assertions:**
  - no LMS call while the course document is still loading;
  - one initialization, then the stored location is read;
  - keyboard completion runs exit-clear, `lesson_status=completed`, commit, finish, in order, with no repeated finish on leave;
  - incomplete page hide writes `suspend_data` for the current slide and `exit=suspend`, then commit and finish, and never sets a status;
  - a valid stored location is restored by hash, and an out-of-range one is reported without navigation;
  - a failed commit shows the LMS diagnostic, withholds finish and allows a retry, and the retry finishes once;
  - a failed initialization disables completion and makes no writes;
  - with no API, the course stays readable with no script errors;
  - the status region is a polite live region;
  - 0 requests outside the harness origin.
- **Checks that the harness can fail:** two altered output copies fail as expected. One sets completion on page hide and is caught at the page-hide check; the other initializes before DOM-ready and is caught at the first assertion.
- **Measured on fresh scratch copies:**
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1,904 checks, 0 failed.**
  - Node: player 22, Chromium player 30, SCORM 106, real-browser SCORM 25.
  - Corpus: 30 of 30.
- **Not covered:** a real LMS or LMS test suite, PIF/XSD schema validation, and assistive-technology, zoom and high-contrast inspection of the completion control.

## Round 6 on Windows: D5, font sizes in Storyline's units and modern scaling for new courses (Claude Code, Windows)

- **Measured in Storyline 3.130** by the live-inspection session (`storyline-roundtrip/d5/D5-RESULTS.md` in the validation folder). "Box" means the value in Storyline's Font Size box:
  - **Modern** (`UseNewFontScaling="true"`): box = FontSize × 4/3. Storyline itself stores a typed 24 as FontSize 18 with `resize fontSz` 24, and keeps that on save.
  - **Native legacy** (flag "false" or absent): box = FontSize at 900 and 960 wide.
  - **The upgrade:** Storyline's legacy-to-modern upgrade multiplies FontSize by 4/3 and keeps the box value. Glyph pixels follow the box.
- **The defect:** new courses came from a Storyline 3.20 template with legacy scaling, so Storyline upgraded them and rewrote every size. StoryCanvas ignored the flag, so after a Storyline save it drew text about a third larger than before.
- **Fix:**
  - `StoryProject.FontScale` is 4/3 when `UseNewFontScaling` is true and 1 otherwise.
  - Text runs report the shown (box) size.
  - Text formatting and object creation store shown ÷ FontScale. Creation writes `resize fontSz` = the shown size, which is Storyline's own pattern.
  - New courses start with `UseNewFontScaling="true"`.
  - The object clipboard records `fontScale` (an optional JSON field), and paste between projects with different scales converts rich-text FontSize so the shown size is kept. Older clipboards without it paste unchanged.
  - Legacy courses read exactly as before.
- **Regression case (PackageHistory):** a new course is modern; a shown 24 is stored 18/24; formatting to 30 stores 22.5; a legacy copy reads stored sizes; modern-to-legacy paste keeps a shown 30; a clipboard without a scale is not converted.
- **Measured on fresh scratch copies** (Core `E282BDFF098F676B5B8A892502688E16FC51FB8298B9E636911971172619BEDC`):
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1,904 checks, 0 failed**, exit code 0, 0 test-build warnings.
  - Node: player 22, Chromium 30, SCORM 106.
  - Corpus: 30 of 30.
- **Open:**
  - **Course A anomaly:** under legacy scaling, StoryCanvas-authored Course A (1280 × 720, from the 3.20 template) shows box = FontSize × 16/9, unlike native legacy courses. Isolation ruled out the text object's attributes, the story autofit/render flags, the text Document format, styles, masters, layouts, theme and the app version. Still untested: the rest of `story.xml`, `playerProps.xml` and the slide attributes. This affects only courses created by StoryCanvas before this round; new courses are modern.
  - **Storyline check of a course built with this Core:** not run yet. Screen 2 was handed to another session, so this needs the user's go-ahead.

## Round 5 on Windows: Storyline 360 accepts new variables, triggers and conditions (Claude Code, Windows)

- **The round trip that found the defects:** the live-inspection session ran a Storyline 360 3.130.39111.0 round trip of newly authored structures (`storyline-roundtrip/FINDINGS.md` in the validation folder). Storyline rejected every new course with a created variable, slide trigger or Number condition as "invalid or corrupt". It found four record-format defects; this round fixes them:
  - **D1:** variables were written with `dataType` "number" and "string". Storyline accepts only "num", "text" and "bool".
  - **D2:** the variable had no `propPath`. The course opened, but Storyline's own Save crashed in `Variable.CreateXElement`. That crash made Storyline post an error report to Articulate itself.
  - **D3:** created triggers lacked `verG`, `edit="all"`, `group="none"` and the full native `<data>` children.
  - **D4:** a self-closing `trigCond`. Every native condition (953 of 953 in the corpus) has an empty `<shapeState>` child.
- **Fixes (Core):**
  - The variable writer emits Storyline's record: `g verG name dataType(num|text|bool) val type propPath="" isRandom randomMin="0" randomMax="0" defaultEmptyIfZero`.
  - `IsNumberVariableType` accepts "num" and "number" in the condition, preview and stored-action readers. Before this, native Storyline Number variables (`num`) were never recognized.
  - The trigger factory writes the native shape.
  - The closed trigger model (`IsMappedUserTriggerElement`, `ValidateOrderedNavigationData`) now also accepts the native shape. Each non-target child must equal Storyline's default exactly, so triggers with key, state, media or other settings stay read-only. The condition resolver shares the same rule.
  - Created conditions carry the `<shapeState>` child, and stored ones with it are editable.
- **Tests:**
  - PackageHistory and NewProjectChecks expectations now assert the native shapes.
  - New PackageHistory case: native trigger, variable and condition records can be reordered, enabled, renamed, deleted and given conditions, with exact Undo. A native trigger with a key setting or a state list stays read-only.
- **Measured on fresh scratch copies:**
  - App build: 0 warnings, 0 errors.
  - **34 of 34 suites, 1,903 checks, 0 failed**, exit code 0, no stderr output, 0 test-build warnings.
  - Node: player 22, Chromium 30, SCORM 106.
  - Corpus: 30 of 30.
- **Storyline 360 re-check** (Core `F3107CA150551FA068C9A6E89F12F9A788BC4219D29B2F09B4D0DA77C1C1DDF0`; courses rebuilt unpatched by the inspection session's builders): **all 9 open**, Storyline's own Save As succeeds, and each reopens.
  - Independent compare: Course A has 176 checks, differing only in the 10 text-size rows (D5 below); everything else is exact, including variables, triggers, order, disabled state, the specific jump and Score == 5.
  - Course B: the edited button is exact. The 40 other differences are Storyline recomputing content that was not edited.
  - V14–V20 have 0 differences.
  - No save failures and no error reports.
- **Still open:**
  - **D5:** Storyline turns on `UseNewFontScaling` and saves new-course text sizes at 4/3 of the stored value.
  - RGB state fill has no fixture.
  - Preview and publish were not run in Storyline.
  - Installer and signing.

## Round 4 on Windows: Node and Playwright checks, player follows fragment changes (Claude Code, Windows)

- **Environment:**
  - Node v24.22.1.
  - The existing shared install of Playwright 1.64.1 at `{playwright-tools}` (read only, nothing downloaded), with its Chromium 156.0.8078.4 headless shell (revision 1248).
  - Set `STORYCANVAS_PLAYWRIGHT_MODULE` to that `node_modules/playwright`, and leave `STORYCANVAS_CHROMIUM` unset.
- **First real-browser run of `tests/html-player/browser-check.mjs`:** Chromium launched; on earlier hosts it never did. 23 assertions passed, then the check failed at "Valid initial fragment was not honored".
  - The check navigated from `index.html` to `index.html#slide-2`. That is a same-document fragment change, not an initial load, so the player never re-initialized.
  - **Harness fix:** go to `about:blank` first, so the check measures a real initial load, as intended.
  - **Product gap found:** a probe (`round4-node-browser/hash-probe-result.json` in the validation folder) showed the player ignored `#slide-N` changes after load. An address-bar edit, an in-content link or Back left slide 1 showing while the URL named another slide.
- **Player fix** (`storycanvas-html-player.js`, now 3,573 bytes, SHA-256 `C662C85D…6583`):
  - The player listens for `hashchange` when `window.addEventListener` exists and moves to that slide, focusing its heading.
  - Invalid or out-of-range fragments are ignored.
  - The initial-load behavior is unchanged: the URL's slide is honored and focus is not taken.
  - No forbidden tokens were added; the Core load boundary still accepts the file.
- **New assertions:**
  - Node: the post-load fragment change moves and focuses; invalid fragments do nothing; the player still works where window events are unavailable.
  - Browser: an address-bar fragment change shows and focuses slide 3, and Back returns to slide 2.
- **Measured on fresh scratch copies:**
  - Node player: 22/22.
  - Real Chromium: **30/30**, with 0 network requests.
  - SCORM 1.2: adapter 40, bootstrap 21, location 22, resume bootstrap 9, integrated 14, for **106/106**.
  - .NET: 34 of 34 suites, 1,902 checks, 0 failed; 0 warnings in the app and test builds; exit code 0.
- Corpus: 30 of 30 SHA-256 values match.
- **Still open:** the integrated SCORM sequence in a real browser against a local synthetic LMS API (no harness yet), zoom, high contrast and assistive-technology checks, the native Storyline 360 round trip, installer and signing.

## Round 3c on Windows: accent set to brand forest (Claude Code, Windows)

- The user's official palette:
  - #2F3B33, the darkest color;
  - #F2EFE6, the lightest color;
  - other choices: #D9C9A8, #A3B5A0 and #5E7A62.
- **Accent:** asked directly, the user chose forest #2F3B33 as the accent, and kept the warm cream and sand panels and borders. Accent, the code-side `Teal` brush, the default flow-route color and the marquee fill (alpha 24) are now #2F3B33. White on forest is 10.2:1, and forest on cream is 10.2:1.
- **Marquee fill:** `MainWindow.ObjectSelection.cs:134` was still the old teal, which the earlier pass missed because it is a `FromArgb` call. It is now forest. No old teal or navy values remain.
- **Edit made without the lease:** the live-inspection session edited these four lines at 10:03:40 without the lease and converted `MainWindow.xaml.cs` to LF. Its values were replaced by the user's choice, and CRLF is restored. Only the three intended lines of that file differ from the pre-round-3 snapshot.
- **Measured on a fresh scratch copy:**
  - App build: 0 warnings, 0 errors.
  - Full run: **34 of 34 suites passed, 1,902 checks, 0 failed**, exit code 0, no stderr output, 0 warnings in test builds.
- Corpus: 30 of 30 SHA-256 values match.

## Round 3b on Windows: zero build warnings (Claude Code, Windows)

- Lease claimed 2026-11-26T14:15:36Z.
- Changes:
  - `StateTextDialog.TextInput` and `StateTextStyleDialog.Style` are marked `new`, with a comment saying the hiding is intended: callers and tests use these names. This fixes CS0108 ×2.
  - `StoryTriggerOrdering` writes `E("slide")` or `E("slide", jumpG)` explicitly instead of passing `null` to a `params` argument. The XML is identical. This fixes CS8604.
  - Test code: `StoryCanvas.NewProjectChecks/Program.cs` lines 347–350 add `!` to dialog output paths that the preceding `Require` already checks for null. This removes 5 CS8604 warnings from test builds.
- Measured on fresh scratch copies:
  - App build: **0 warnings, 0 errors**.
  - Full run: **34 of 34 suites passed, 1,902 checks, 0 failed**, exit code 0, no stderr output.
  - After the test-code change, NewProjectChecks 47/0, InitialStateChecks 10/0 and FlowChecks 18/0, with 0 warnings in those test builds.
- Corpus: 30 of 30 SHA-256 values match.

## Round 3 on Windows: brand icon and palette, live re-inspection of round 2 fixes, runner fix (Claude Code, Windows)

- Lease claimed 2026-11-26T13:42:23Z. Source snapshot before this round: `C:\Dev\StoryCanvas-validation\2026-11-25-checkpoint-295\source-snapshot-before-round3`. From this round on, Claude owns the source; there are no ChatGPT handoffs.
- **Live re-inspection** (UI Automation and real keyboard input, scratch build of the round 2 tree, disposable course copies). All of D1–D11 are fixed live:
  - The native course lists 11 tracks and 76 cues.
  - Track and media items have readable names.
  - Tab order runs selector → cue text → Close.
  - The cue text is top-aligned and shows a caret (both seen on screen).
  - The heading says "1 cue".
  - Only one viewer can open.
  - After Replace and Restore, focus stays on "Replace picture from file…".
  - At 1080 × 700 the media list is 131 px.
  - Inputs are named.
  - The empty-state message is the Close button's HelpText.
  - Results are in `live-editor-inspection-round2/FINDINGS.md` in the validation folder.
- **Branding** (the user's SVGs, stored in `docs/branding/`):
  - `Assets/StoryCanvas.ico` has 9 sizes (16–256), rendered from the icon geometry, and is set as `ApplicationIcon`. The .exe, the main window and the dialogs show it.
  - The title band is forest `#2F3B33` and carries the inverse mark as a vector `DrawingImage` (`BrandMarkInverse`, named "StoryCanvas logo"). It replaces the teal "S" square.
  - Chrome colors moved from blue-gray to cream `#F2EFE6`, sage `#A3B5A0` and sand `#D9C9A8` tints: 82 replacements in App.xaml, MainWindow.xaml and 35 code files. Text is `#1F2A22`, muted text `#56625A` and the accent `#3D5C46`. Each is at least 4.89:1 on white, cream and sand.
  - Warning, error and status colors and course content rendering are unchanged. No test asserts a color.
- **Runner fix:** `Validate-0.24.ps1` now hashes `StoryCanvas.Core.dll` only when it exists. PackageWriterChecks and SaveReliabilityChecks compile `PreservingZip.cs` directly and have no Core DLL. Before, that hash raised the six `Resolve-Path` stderr lines. In this round's full run it made both suites "failed" even though their checks passed (800/0 and 9/0).
- **Measured on fresh scratch copies:**
  - Full run of the branded app source: 34 suites, **1,902 checks passed, 0 failed**. 32 suites were marked passed; the other two failed only at the runner's Core-hash step, with all their checks passing.
  - With the runner fix: PackageWriterChecks 800/0, SaveReliabilityChecks 9/0 and ReleaseInventoryChecks 29/0, all marked passed, with no stderr output and exit code 0.
  - Build warnings: CS0108 ×2 and CS8604 remain.
- Corpus: 30 of 30 SHA-256 values match after the inspection and after the suites.
- Not done: the native Storyline 360 round trip, Node/Playwright on Windows, installer and signing. `manifest.json` was not regenerated.

## Round 2 on Windows: caption owner projection, native WebVTT headers, live-inspection fixes (Claude Code, Windows)

- Lease claimed 2026-11-26T04:30:08Z. Same machine, SDK and serial build settings as the round below. Source snapshot before this round: `C:\Dev\StoryCanvas-validation\2026-11-25-checkpoint-295\source-snapshot-before-round2\`.
- Live editor inspection (UI Automation, scratch build of the tree below, disposable courses only): results in `live-editor-inspection/FINDINGS.md` in the validation folder. Passed: track switching, selectable/copyable cue text, Escape and focus return, empty state, Restore opened image (eligibility, help text, frame kept, one-step Undo/Redo), Media keyboard reach at 1080 × 700. Defects D1–D11 found; all but D4/D5 visual confirmation are fixed below. Visual-only checks (text clipping, contrast, the fixed dialog's appearance) remain open.
- Changes:
  - **D1 (high):** `StoryWebVttInventory` rejected every native Storyline track because native files carry `Kind:`/`Source:`/`Source Version:` header lines before the first blank line. Header lines (no `-->`, at most 64, each at most 1,024 characters) are now accepted and retained exactly as `HeaderLineSourceValues`. PackageHistory fixture: BOM + CRLF native-shaped track, plus rejection of a timing line inside the header block.
  - **New read-only Core projection** `StoryProject.GetCaptionOwnerProjection()` (`StoryCaptionOwnerProjection.cs`): `<sound>/<sndProps @ccG>` → `story.xml` `<media type="Vtt">` → unique `.vtt` member by MD5 and `@bytes`, cross-checked by the same-slide relationship and the `theme.xml` media-list copy. Each failure reports one reason and no owner. PackageHistory case covers the resolved chain and all ten reasons.
  - **Caption viewer:** "1 cue"/"N cues"; track items announced as "<file>, <FORMAT> · N cues" (D2); Tab order selector → cue text → Close (D3); cue text top-aligned with a visible read-only caret (D4, D5); re-entrancy guard against a second viewer (D7); empty-state message as Close's HelpText (D11). Routed fixture asserts each.
  - **Media panel and inputs:** media items announced as "name, size" (D2); focus returns to "Replace picture from file…" after Restore and after Replace (D8); `MediaList` MinHeight 96 and the uses list sized 48–130 px instead of a fixed 130 px row (D9); names for the media list, X, Y, Width, Height and Search (D10).
  - CS0649 on the three reflection-set test seams removed (explicit `= null`).
- Measured on fresh scratch copies:
  - Tree with the owner projection, before the inspection fixes: full run **34 suites, 1,902 passed, 0 failed** (PackageHistory 125/0).
  - Final tree: full run 33 suites passed with 1,777 checks; PackageHistory did not compile in that run because of a broken string literal in the new WebVTT fixture, which was then fixed. PackageHistory re-run on the fixed final tree: 125/0. **All 34 suites, 1,902 passed, 0 failed**, from two runs of the same final source.
  - Build warnings: CS0649 gone; CS0108 ×2 and CS8604 remain.
- Native evidence (disposable byte copy of `call-center-source.story`; original hash unchanged): 11 cue tracks, 76 cues, all with BOM and retained header lines; 11 of 11 owner records resolve, and every cue track has a resolved owner. Before D1, the same course produced 0 cue tracks.
- Corpus: 30 of 30 SHA-256 values in `docs/corpus-inventory.json` match after all runs.
- Not done: visual confirmation of the fixes, native Storyline 360 round trip, Node/Playwright, installer and signing. `manifest.json` is a release-layout manifest (binaries and checkpoint ZIPs) and was not regenerated.

## Windows validation of checkpoint 295 and routed caption-dialog fixture (Claude Code, Windows)

- Lease claimed 2026-11-25T21:04:02Z. Windows 11, .NET SDK 10.0.404, Windows Desktop runtime 10.0.15. Builds were serial with shared compilation disabled; every run used a scratch copy and a fresh results directory under `C:\Dev\StoryCanvas-validation\2026-11-25-checkpoint-295\`.
- Checkpoint 295 as received (ZIP SHA-256 `457BA367FD1B1D86C79B16CCDBF2D399C8E80CE6FF383D74297F424DE2EE211B`, 837 files):
  - Focused run (`Validate-0.24.ps1 -Only PackageHistoryChecks,PortableImageResourceChecks,StoryCanvas.ImageResourceChecks`): PackageHistoryChecks 124/0, PortableImageResourceChecks 75/0, StoryCanvas.ImageResourceChecks 31/0.
  - Full run: **34 suites, 1,900 passed, 0 failed**.
  - `Build.ps1` (clean rebuild and publish): 0 errors, 6 warnings. The one new warning is CS0649 on the unassigned test seam `MainWindow._chooseCropRectangle`.
- Caption viewer refactor, no behavior change:
  - The inline dialog in `MainWindow.CaptionTracks.cs` moved to `CaptionTracksDialog` (`src/StoryCanvas.App/CaptionTracksDialog.cs`), which exposes `Heading`, `TrackSelector`, `CueText` and `CloseButton`. Text, names, sizes, focus and IsCancel/IsDefault are unchanged.
  - MainWindow shows the dialog through the seam `_showCaptionTracksDialog`, which defaults to `ShowDialog()`.
- New routed fixture in `StoryCanvas.ImageResourceChecks`: `Routed caption-track viewer switches tracks, exposes copyable cue text, closes, and shows an empty state`.
  - Uses a disposable package with one WebVTT and one SRT track, plus the caption-free fixture for the empty state.
  - Checks accessible names, read-only cue text, track switching, selection with Copy availability (through the command system, so the system clipboard is not touched), Close/Escape wiring, the empty state, and that package bytes and history are unchanged.
  - Passes; the suite is 32/0.
- Full run with the fixture: **34 suites, 1,901 passed, 0 failed**.
- Native caption-to-media reference, located read-only (all originals unchanged; see `docs/caption-owner-reference-evidence.md`): `<sound>/<sndProps @ccG>` -> `story.xml` `<media type="Vtt" g=ccG>` -> the unique `.vtt` member whose MD5 equals `md5Checksum/stream` and whose length equals `@bytes`. A same-slide `media` relationship targets the same member. This held for 11 of 11 tracks in the one retained captioned course. All captioned objects are audio; video remains unverified.
- Not done: live editor inspection (Tab order, screen-reader output, focus return, compact Media panel, picture restore), native Storyline 360 round trip, Node/Playwright, installer and signing. `SOURCE_CHECKPOINT.json` and `manifest.json` were not refreshed; per-file hashes are in the validation folder's `changed-files.json`.

## Caption viewer and Claude handoff

- Start 20:51:26 UTC. Released at `2026-11-25T20:52:23Z` after 57 seconds.
- Advanced elapsed-time formatting, multiline cue display, track summaries, the keyboard-accessible empty state, and the transcript regression fixture.
- Passed 124 Linux HTML player and SCORM assertions. Windows compilation, PackageHistoryChecks, focused editor checks and native acceptance are queued.
- Saved the full source handoff with before/after hashes. Stopped to transfer ownership at the user's request. Resume from HANDOFF-FOR-CLAUDE.md.

## Caption track viewer

- Started 20:16:57 UTC. Released at `2026-11-25T20:17:39Z` after 42 seconds.
- Added a read-only caption track selector and selectable timestamped cues. Source archive check queued with the save. Windows editor and focus checks remain pending.
- Next add a focused cue formatting fixture covering multiline text and timestamps beyond 24 hours.

## Layer image restore

- Started 19:38:45 UTC. Released at `2026-11-25T19:39:25Z` after 40 seconds.
- Added layer isolation, Undo and Redo, reopen and new-picture fixtures, and rejected ambiguous source lists.
- Passed 124 Linux HTML player and SCORM assertions. Windows image suite pending. Next add a focused duplicate source shape-list negative fixture.

## Routed image restore follow-up

- Started 19:26:47 UTC and released at `2026-11-25T19:27:31Z` after 44 seconds.
- Added version identity validation and a reopened-picture editor fixture for cancellation, restore and Undo. Source checkpoint carries before/after hashes. Windows execution remains queued.
- Next source item is layer-scoped restore coverage, followed by the next media checklist workflow.

## Restore opened picture image

- Start 19:13:15 UTC. Released at `2026-11-25T19:14:22Z` after 67 seconds.
- Advanced original picture lookup, asset-only reset, accessible routing, draft revalidation and exact Undo coverage. Windows build and image checks are queued for checkpoint 290.
- Next exercise routed reset and inspect transform command layout in the focused editor fixtures.

## Crop frame fit batch

- Start 19:04:58 UTC. Released at `2026-11-25T19:05:49Z` after 51 seconds.
- Advanced the frame-fit control, default and anchor preservation, aspect math, atomic history and routed regression fixture. Packaged source with before/after hashes. Windows checks are queued.
- Next source step is picture reset ownership and measuring command layout with a large command list.

## Crop dialog workflow batch

- Start 18:59:08 UTC. Released at `2026-11-25T19:00:01Z` after 53 seconds.
- Advanced keyboard focus, accessible field labels, commit-time rectangle validation, routed crop and Undo, and cancellation with a pending draft.
- Checked source package integrity. Windows compilation, routed image fixtures and live focus and screen-reader checks are queued for checkpoint 288. Next source item is aspect-preserving crop placement options.

## Picture editor workflow batch

- Start 18:53:11 UTC. Released at `2026-11-25T18:54:12Z` after 61 seconds.
- Advanced routed transform Undo, compact command layout, accessible names, draft cancellation, and mapped PNG eligibility. Saved the five source items together.
- Windows compile and focused image suite checks are queued for checkpoint 287. Checkpoint 285 evidence remains scoped to 285. Next source work can extend crop dialog coverage and keyboard navigation.

## Checkpoint 285 Windows evidence and transform continuation

- Start 18:46:35 UTC. Released at `2026-11-25T18:47:21Z` after 46 seconds.
- Recorded Dotbert's scoped 285 Windows evidence. Added vertical flip, then counterclockwise rotation. Extended the pixel fixture to compare all channels and both pixels.
- All 124 Linux HTML player and SCORM Node assertions passed. Windows compilation and focused image suites for checkpoint 286 are queued. Full regression and native testing for 285 remain pending.
- Next source step is to exercise routed transform Undo and minimum-height Media panel layout with fixtures.

## Picture transform batch

- Start 18:11:48 UTC. Released at `2026-11-25T18:13:03Z` after 75 seconds.
- Advanced six source slices covering shared encoding, shared decoding, crop bounds, rotation, flip and transform pixel fixtures. Saved them together with before/after hashes.
- Source archive integrity checked. Windows compilation and image suite execution are pending. Next validate the routed controls, minimum-height layout and pixel output on Windows.

## Picture crop source increment

- Start 18:07:01 UTC. Lease released at `2026-11-25T18:07:55Z` after 54 seconds.
- Added a pixel rectangle crop dialog, input and output limits, target revalidation and the existing atomic image replacement route.
- Checked source package and ZIP integrity. Windows compilation, codec and actual editor tests are queued.
- Next extract focused crop fixtures and continue picture transform source work. The prior ten-item batch remains incomplete.

## Image ownership follow-up

- Start 18:01:41 UTC. Released at `2026-11-25T18:02:42Z` after 61 seconds.
- Advanced three checklist items covering GUID-owned part resolution, relationship ID ambiguity, and checksum casing. Authored duplicate-relationship and identical-byte replacement fixtures.
- The guarded source package carries before/after hashes. Windows compilation and focused image checks remain pending. The ten-item batch is incomplete. Next map picture crop and transform ownership from existing fixtures.

## Picture authoring and preservation batch

- Started at 17:55:19 UTC and released at `2026-11-25T17:56:04Z` after 45 seconds.
- Advanced default geometry, picture ID allocation, equivalent-asset no-op, stale replacement binding protection, and Save Copy/reopen coverage. The five source slices were packaged together with before/after hashes.
- Source package and ZIP integrity checked. Windows compilation and the focused image suites are pending. Picture crop and transform ownership remain open.

## File replacement routed regression

- Start 17:53:07 UTC. Lease released at `2026-11-25T17:53:34Z` after 27 seconds.
- Added the routed picker target-change, retry and Undo fixture. Source package integrity checked, with Core and WPF execution queued.
- This turn saved the source fixture. Picture crop and transform ownership are open, and the full build remains incomplete.

## 2026-11-25 picture replacement from file

- Start 17:31:49 UTC. End `2026-11-25T17:33:02Z`. Elapsed 73 seconds through lease release.
- Added atomic import and rebinding, editor routing, and a Core Undo/Redo fixture. Updated the checklist as source-only.
- Guarded source checkpoint follows with before/after hashes and ZIP checks. Windows build and focused suites remain pending.
- Next expand routed coverage for file replacement, then continue through the open media authoring items.

## 2026-11-25 picture replacement

- Started at 17:25:43 UTC and released at `2026-11-25T17:27:06Z` after 83 seconds.
- Advanced the picture replacement checklist with a guarded lexical edit and Media panel action. Added exact XML, no-op, selection and Undo fixtures.
- Packaged the source-only delta with before/after hashes. ZIP and preservation checks are available here. Windows Core and WPF execution is queued.
- Stopped at the response execution boundary. Next source slice is a file-to-replacement route using the existing bounded decoder and one package transaction. The focused image suites remain first for Windows validation.

## 2026-11-25 atomic image import and placement

- Lease acquired at `17:19:11 UTC` and released at `2026-11-25T17:20:44Z`. Elapsed 93 seconds through release.
- Added one-action import and placement, guarded the destination across picker, draft and decoder boundaries, and authored rollback and routed regressions. Checklist remains [~].
- Checkpoint follows as a guarded source-only replacement with before/after hashes. Packaging and archive checks are available here. Windows Core/WPF checks are queued.
- This response reached its execution budget. Next source slice is replacement of an existing independent picture under a closed ownership contract. Run the focused image suites when Windows becomes available.

## 2026-11-25 picture placement follow-up

- Started at 12:15:40 PM EST (17:15:40 UTC). Released at `2026-11-25T17:17:21Z` after 101 seconds.
- Advanced picture placement ownership, draft handling, package preservation, and layer isolation. Corrected fixture expectations for checksum-backed image references.
- Source-only guarded checkpoint follows this log. The HTML player and SCORM Node checks passed 18 and 106 assertions respectively. Core and WPF execution are deferred.
- The turn ended at its execution boundary. Next run the two picture suites on Windows or continue with atomic import-and-place in isolated source.

## 2026-11-25 owned-PNG picture creation continuation

- Start: 11:35:48 AM EST (`2026-11-25T16:35:48Z`). End: 11:42:56 AM EST (`2026-11-25T16:42:56Z`). Elapsed: 00:07:08.
- Checklist advanced: selected project-owned canonical PNG media can create one independent picture on the current mapped base slide/layer. The closed operation revalidates declaration/relationship/target ownership, allocates collision-safe identities/name/order and aspect-preserving geometry, changes only the target object list, and keeps placement as a separate exact Undo/Redo action after import. The accessible capability-gated editor route and focused Core/routed fixtures are marked `[~]`.
- Checkpoint saved while work continued: Library version 275, SHA-256 `92CB50BB8B3F2BBEA0C3446CF5BDEFBB217A5549E6808C330685DC7EBA7A7916`, under the unchanged artifact identity. Documentation, additional ownership guards and focused tests continued after that save.
- Checks run: checkpoint 274 SHA-256 verified before editing; prior lease confirmed released; strict UTF-8, JSON, project/XAML XML and changed-C# lexical audits passed. No compiled C# result is claimed.
- Tests deferred: the new Core/WPF source and existing metadata/JPEG continuation require the fresh serial Windows build and focused suites; actual editor, native Storyline, browser/LMS, installer and signing remain open.
- Preservation: the supplied 796-file measured baseline and its 1,847/0 evidence remain the tested authority; stale docs result JSONs and original evidence/template bytes are protected by the continuation packager. No original `.story`, tested binary/report or shared Windows output was changed.
- Stop reason: execution/context handoff margin after the active checkpoint and subsequent hardening, with time retained for the final guarded save/re-download verification. No irreversible/cost-bearing action or user input blocked further source work.
- Next: on Windows, compile serially with shared compilation disabled and run PortableImageResource plus ImageResource UI first; otherwise claim a fresh isolated lease and continue the next closed media-authoring slice without inventing native JPEG ownership.

## 2026-11-25 incoming Windows baseline reconciliation (same active run)

- End: 11:22:44 AM EST (`2026-11-25T16:22:44Z`); elapsed 0:52:44 from the recorded 10:30 AM start through lease release; final save/re-download verification follows.
- Checkpoints: 268 `8C060FF64346F6D9E6F94A714DDC79D3D0DB0C1F6CED9CC79FE16714D38AE16C`; 269 `4BF6EA64E464133D8AAA587ACE92F7F184B63BE77AD0448676E49D0A6330E597`; 270 `D23B2186047B4CE5DBA9C037A9FE9037B90BF79585BFAABCFF684DFBC511F109`; 271 `4136D831C4B4B0956649CAB6D4A16679623E770B846D1EF9A74F2AEBA18E8025`; 272 `DF640B00A25C35DD9F28F195D463A69925942B903D1397AE8E03E6CA9E5D7DC9`; 273 `B7F1A6914223C9F34BC663C1E9045BF19214265BFAADAFB55548564CEB102575`; final log-bearing continuation follows under the same version guard.
- Final checks: all 796 incoming manifest files and seven fix hashes verified; exact immutable evidence/report/capture/template preservation; before/after source hash manifest; exact new-baseline patch reconstruction; UTF-8/JSON/project-XAML XML and changed-C# lexical/build-flag audits. Five incoming fixed files remain exact; NewProject and PackageHistory retain their fixes plus clearly delimited continuation. Fresh 18+106 synthetic Node and independent JPEG fixture evidence are separate from the incoming measured 1847/0.
- Deferred: every newer C#/PowerShell execution, actual Windows codec/editor/focus/AT, full regression of this new source, native Storyline, browser/LMS, release/installer/tagged-provenance/signature acceptance. Binaries were not supplied in the incoming handoff; reported hashes are labeled accordingly.
- Stop reason: execution-run/context budget approaching with time reserved for final durable save verification. Feature/checkpoint completion was never the stop condition; work continued after each saved increment. No cost-bearing/irreversible action, external message or course publication occurred.
- Exact next: use the new Windows-baseline delta on a fresh source copy, preserve newer work, run the focused PackageHistory/ProjectCreation/PortableImageResource/NewProject/ImageResource suites serially, then all 34 suites with measured counts/exact hashes. If Windows is still unavailable, claim a new isolated lease and advance another closed authoring/preview gap without repeating completed clipboard/media/empty-assets fixes.

- Run start remains 10:30:00 AM EST (`2026-11-25T15:30:00Z`); lease owner `offline-jpeg-import-20261125T153000Z` remains active through `16:30:00Z` after transferring the isolated source to the reconciled tree. No second build was started and no Windows output was touched.
- Received the supplied Windows-tested handoff during the active build. Extracted it fresh and read HANDOFF first. Verified archive SHA-256 `FCEEACC8E3CFAF642749684E7B3BDBFC640187F70ED3D0E7A924EA558D391D18`, every one of the 796 manifest entries and all seven before/after fix hashes. Used that complete source as the baseline, not the older source plus a reapplied repair patch.
- Incoming measured result: 34/34 suites pass, 1,847 checks, zero failures; PackageHistory 123/0. Actual logs and negative controls are retained unchanged. The source's old docs result JSONs remain byte-identical but stale; no result is inferred from them. App/Core hashes are reported evidence because binaries were not in the handoff.
- Reconciled the later metadata/JPEG/cancellation/comment/keyboard work: one clean three-way merge in NewProject UI retains EnsureHandle; the three Core verifier fixes and both state fixtures remain exact; the existing zero-asset regression remains and is extended in place for export-title propagation. Added actual dialog validation text to the WPF export failure diagnostic. All later C# changes remain uncompiled.
- Saved active checkpoint 270 before the handoff, SHA-256 `D23B2186047B4CE5DBA9C037A9FE9037B90BF79585BFAABCFF684DFBC511F109`; continued immediately with bounded opaque JPEG comments, reachable header-limit cases and Escape/focus cancellation. Current input corpus has 43 vectors, plus the large output-bound fixture and two real retained JPEG byte assets.
- Correction: prior direct literal Check-name counts were not runtime Core suite totals because several call sites are parameterized. Five Core/five WPF JPEG additions are authored and queued; no continuation aggregate is claimed. The incoming measured totals above are authoritative for its exact source only.
- Fresh checks after reconciliation: all six exact-resource Node VM harnesses passed 18 player and 106 SCORM assertions. Hash-bearing raw results are in docs/node-runtime-reconciled-source-20261125.json. These are new Linux synthetic checks, not browser/LMS/native/Windows C# evidence.
- Next within this run: produce a new source-only delta against the verified Windows tree with before/after hashes and immutable incoming evidence; continue any smaller useful work while budget remains. Next Windows step is a fresh serial compile and focused PackageHistory/ProjectCreation/PortableImageResource/NewProject/ImageResource run, then all 34 suites and separate manual/native gates.
- Saved reconciled active checkpoint 271 at SHA-256 `4136D831C4B4B0956649CAB6D4A16679623E770B846D1EF9A74F2AEBA18E8025` after exact new-baseline delta reconstruction, immutable evidence and source/lexical audits. Continued immediately with a deterministic stale-selected-slide import case, bounded actual decoder-error evidence in failed WPF checks and accessible file-import limit/cancellation help. Five Core/six WPF JPEG additions are now queued; no new suite aggregate is inferred.
- Saved active checkpoint 272, SHA-256 `DF640B00A25C35DD9F28F195D463A69925942B903D1397AE8E03E6CA9E5D7DC9`. Continued with the incoming stale-timestamp/redirected-banner build follow-up: explicit serial Rebuild in validation, App/Core rebuild before no-build publish, and DOTNET_NOLOGO in both scripts. Current PowerShell changes remain unexecuted; fresh Windows success/failure/older-timestamp checks are queued.
- Fresh independent fixture verification after reconciliation checked all 43 JPEG vector SHA-256 values, decoded nine positives plus the two actual template byte assets with Pillow, and reconfirmed the 293,832-byte JPEG / 3,542,188-byte decoded PNG output-bound example. Exact inputs/results are saved separately; no C# or Windows codec result is inferred.
- Saved active checkpoint 273, SHA-256 `B7F1A6914223C9F34BC663C1E9045BF19214265BFAADAFB55548564CEB102575`. Continued the retained zero-asset case in place with explicit title checks in player/resume archives, retaining all original inventory/identity/hash and negative controls. Final preservation/delta save and deferred Windows instructions follow.

## 2026-11-25 JPEG import continuation

- Start: 10:30:00 AM EST (`2026-11-25T15:30:00Z`); end/elapsed will be recorded when actually stopping.
- Lease: `offline-jpeg-import-20261125T153000Z`, isolated source only through `2026-11-25T16:30:00Z`; exact saved 267 verified against SHA-256 `B262A8DCE31D37F260DE0F0C7CCB47D78A9AF3A73EE6872AB4FB1BDE84C5EF1B`, prior lease released, Windows branch untouched.
- Advanced `[~]`: baseline JPEG external-file import as new PNG media, immutable bounded input, full Huffman/MCU/run/padding preflight, WPF opaque pixel normalization, bounded PNG encoder output, existing atomic package history, original-input preservation and three Core/three routed WPF cases. Direct JPEG package/clipboard ownership and unmapped source families remain separate.
- Read: book printed 71–72/PDF 89–90, picture-file and media-library preloading; primary T.81/JFIF syntax references. No native source declaration was guessed.
- Fixture checks: five real positive grayscale/YCbCr vectors independently decoded with Pillow; 32 malformed/unmapped vectors crafted independently; deterministic JPEG 293,832 bytes produces 3,542,188-byte PNG through Pillow. These are fixture checks, not C# execution.
- Deferred: all new C# compilation, 34-case Core/18-case WPF focused suite execution, Windows codec/encoder/error/layout/AT, full 34-suite rebaseline and disposable native acceptance. No new product pass count is claimed.
- Save/next: guard and verify this source checkpoint with exact patch/hash handoff and unchanged parent evidence, then immediately implement bounded import cancellation and stale-result behavior while the lease remains active. Checkpoint completion is not a stop reason.
- Saved checkpoint 268 while active, SHA-256 `8C060FF64346F6D9E6F94A714DDC79D3D0DB0C1F6CED9CC79FE16714D38AE16C`. Strict UTF-8/JSON/project-XAML XML, changed-C# lexical smoke, unique case names, exact source/delta reconstruction and unchanged parent evidence passed; no compilation claimed. Owned temporary patch extraction cleaned.
- Continued without releasing the lease: real cancellation/close path for image imports, captured readers/tokens, bounded Core JPEG cancellation and stale decoder success/error rejection across a subsequent operation. Added one Core/one deterministic WPF lifecycle case; four Core/four WPF additions now queued, all new execution deferred. Next: entropy/DC predictor review, then continue any smaller unblocked slice.
- Saved active checkpoint 269, SHA-256 `4BF6EA64E464133D8AAA587ACE92F7F184B63BE77AD0448676E49D0A6330E597`, after exact delta reconstruction and lexical/encoding/XML/preservation checks; temporary extraction cleaned. Continued directly with bounded component DC accumulation, thumbnail consistency, 40 vectors and Core/routed tests for two real retained template JPEG assets. Read-only template inspection found no mapped direct registry declaration for those JPEG bytes; native JPEG clipboard ownership was not guessed. Both actual assets and the constructed DC-bound positive independently decode with Pillow. Five Core/five WPF additions are queued; continuation still uncompiled.

## 2026-11-25 stored course metadata continuation

- Start: 9:44:09 AM EST (`2026-11-25T14:44:09Z`); end: 10:16:38 AM EST (`2026-11-25T15:16:38Z`); elapsed 0:32:29 through lease release, final durable-save verification follows.
- Lease: `offline-project-metadata-20261125T1444Z`, bounded through `2026-11-25T15:44:09Z`; prior lease released, no local compiler/build process observed, exact saved checkpoint 264 restored to a separate source directory.
- Advanced `[~]`: stored course title and paired native author/core creator editing, closed package relationship/content-type ownership, atomic lexical Undo, accessible dialog/command route and eight Core/three initial WPF cases.
- Verified parent: checkpoint 264 archive SHA-256 `BCDB7F154682972857066872B45584DD5E4647AD21B103771DBDE5445053005B`; existing Windows reports/captures and template remain unchanged. Patch and before/after hash handoff are generated for reconciliation with the ongoing Windows branch.
- Checks: strict UTF-8/JSON/XML, patch reconstruction, template/ZIP and unchanged-evidence audits run before save; C#/.NET/WPF/native checks deferred because this runtime has no Windows/.NET compiler. No new Windows pass counts are credited.
- Next: immediately continue with stale-dialog/capability-route coverage and any uncovered metadata ownership edge; retain Windows rebaseline as the first gate when access returns. Saving this increment does not end the run.
- Saved while active: guarded checkpoint 265, SHA-256 `0C0677A255560E0228A95558A5955590A7ED6F2D8072641B39958DD9BCDDB75F`; all 800 source files reconstructed exactly from the checkpoint-264 delta in an owned temporary extraction, then cleaned. Changed C# lexical delimiter smoke and unique case-name checks passed; this is not compilation.
- Immediate next increment: shared/aliased metadata target/content-type rejection, UTF-16 LE/BE/prefix source coverage, stale accepted dialog and disabled-capability/fallback tests; separately editable accessible HTML export title, stored-title default/filename fallback, invalid-title pre-picker validation, detached Core title-plan case and explicit static/player output-title verification. Ten Core/six WPF additions are authored and queued; original tested evidence remains unchanged.
- Saved while active: guarded checkpoint 266, SHA-256 `C70ACC093FCA2F9AF6B3DFFA8BA04C1478F4EBA15D757B6D0164DFD56668452D`, after strict encoding/XML/JSON, lexical smoke, exact patch reconstruction and unchanged-evidence audits. Immediately continued with raw-input/control-part/output-byte limits, atomic rejection at the exact metadata bound, model-version capability caching, retained two-argument export method-group compatibility and successful-run temporary course cleanup. Thirteen Core/six WPF additions are now queued; final audit/save follows.
- Final checks: exact ZIP integrity and source/delta reconstruction, strict UTF-8/JSON/project-XAML XML, unique 24/47 authored suite names and changed-C# lexical smoke. All 165 retained parent evidence/capture/template entries and the corrected layer-test SHA-256 remain byte-identical. These are source audits, not compiled product test passes.
- Deferred: new C# compilation, 13 Core/6 WPF additions, actual editor/keyboard/focus/AT, Save Copy/native Storyline separate-save/reopen and final binary-hash report binding. Windows folders were never written.
- Stop: execution-turn context/handoff budget approaching after metadata editing, independent export-title authoring and bounded payload/API review. Finishing a feature/checkpoint was not the stop condition; work continued after both active saves. No cost-bearing or irreversible action occurred; no user decision is needed.
- Exact next Windows step: reconcile the checkpoint-264 delta after Claude's newer repairs without overwriting that branch, run ProjectCreationChecks/NewProject UI serially in a fresh external results directory, rebaseline the prior 38 failures, then all 34 suites and actual/native inspection. Exact next offline step: inspect the current portable-image/picture/PNG contracts and retained JPEG bytes/relationships before defining one closed non-PNG clipboard subset; do not repeat the completed PNG transfer path.


## 2026-11-25 empty-notes continuation

- Start: 8:46:37 AM EST (`2026-11-25T13:46:37Z`); end: 8:51:15 AM EST (`2026-11-25T13:51:15Z`); elapsed 00:04:38 through lease release, final save verification follows.
- Lease: `offline-empty-notes-authoring-20261125T1346Z`, isolated checkpoint-262 copy; no Windows build outputs touched.
- Checklist: first plain notes on new slides advanced `[~]` using the existing direct self-closing note and lexical append path. Core/WPF tests authored for first entry, escaping, save/reopen, no-op/clear/Undo/Redo and unchanged guards.
- Checkpoint: exact 262 parent SHA-256 `B08619532095143A3B07C64E4C374A23498F6EBD975D34049864228D8D478324`; guarded 263 `D3D98408C4A0CA11C7A3E57E5A3C44540A0B027B67C2EC539371C68E72B1EA5C`; final guarded log-bearing save retains the subsequent dialog/prefix work and released lease.
- Tests: 18 unchanged player Node assertions passed; all project/XAML XML and checkpoint JSON parsed; changed C# structural smoke check and unique focused case-name checks passed. Generated patch applied cleanly to an owned temporary checkpoint-262 extraction and reconstructed the source byte-for-byte; owned temporary output was cleaned after success. All existing reports/captures/template and prior repair-handoff bytes match 262. These are not C# compilation or Windows/WPF execution.
- Deferred: compile this delta after reconciling any newer Windows repair changes, run PackageHistory/NewProject UI, inspect the real Notes dialog and disposable native separate-save/reopen.
- Stop: execution-turn token/handoff budget approaching after the saved authoring increment, immediate accessibility/prefix continuation and preservation checks; no irreversible/cost-bearing action caused the stop.
- Next: reconcile this separate delta after any newer Windows fixes, compile serially and run PackageHistory/NewProject UI on a fresh scratch copy; inspect Notes keyboard/error announcements and disposable native separate-save/reopen. Earlier checkpoint-262 repairs retain their own measured-rebaseline gate.

## 2026-11-25 defect repair continuation

- Start: 8:23:44 AM EST (`2026-11-25T13:23:44Z`).
- End: 8:38:24 AM EST (`2026-11-25T13:38:24Z`); elapsed 00:14:40 through lease release, with final save verification following.
- Lease: `offline-windows-defect-repair-20261125T1323Z`, isolated restored version-259 source only; previous lease released, no overlapping build outputs.
- Checklist advanced: retained incoming version-259 compile/29 release checks/1080px layout/layer-26-of-26 evidence; authored null-parent scan, state path, variable-preserving fixture, SBV length, corrupt recovery diagnostic/canonical quarantine-restore, manifest whitespace, notes fixture and captured-history assertion repairs. All new changes remain `[~]` pending Windows.
- Checkpoint: exact parent 259 SHA-256 `A6C6DB61A598CBB39D23E43FCF9ABD5CA4FFE7A73E799D727EE767083201B940`; guarded 260 `8D3D637BE5ECE70ACBAD61243B82EA5A1800F5B62AAA20B3DD988D3D68B2F0B6`; guarded 261 `3022CB9666180EBD360F55C1F5A06186317DA5EF10081884823081058981E9AC`. Final log-bearing browser-diagnostic/preservation checkpoint follows under the same artifact identity and version guard; its self hash is retained by the save receipt.
- Checks: 18 player and 106 SCORM Node assertions pass, including a final repeat after the browser diagnostic change. Parent/archive/template ZIP integrity, unchanged reports/captures/template bytes, strict UTF-8, JSON/project/XAML parse, changed-C# structural smoke check, unique focused check names, all 34 serial project paths, compiler-pattern scan and full-tree patch application/reconstruction passed. Owned temporary patch-check extractions were removed after success. Incoming corrected layer-file SHA-256 matches `905AB6614DEE2212F703CF49D720D1EF0D6434D54C08A7EC46CEA165C26BBFE2` exactly. Browser startup failed with missing executables (zero assertions); no installation/download was attempted.
- Deferred: current C# compilation and 34 Windows suites, actual editor, native Storyline, browser/AT, installer/signature. This Linux environment has no .NET compiler or access to C:\\Dev.
- Stop: execution-turn handoff/context budget was approaching after the defect repairs, immediate runner/diagnostic continuation, saved checkpoints, browser retry and final reproducibility audit. No irreversible or cost-bearing operation caused the stop. Remaining failures need a measured Windows rebaseline; none are counted as newly passing here.
- Next: complete the final save/preservation audit and release the lease; first Windows step is the fresh scratch focused rerun in `windows-defect-repair-20261125.md`, followed by all 34 suites.

## 2026-11-24 resumed Codex continuation

- Start: 2026-11-24 9:26:30 PM EST (`2026-11-25T02:26:30Z`)
- End: 2026-11-24 9:44:29 PM EST (`2026-11-25T02:44:29Z`)
- Elapsed: 00:17:59
- Checklist items advanced: verified exact version-254 archive SHA-256 `f67f2a2944abd96d1957bbf4ef573d86a7165aa602c9c2316deaa089d5be6106` and full ZIP integrity with no active prior lease; integrated bounded x64/ARM64 PE evidence and the conservative non-authoring runtime-prerequisite plan into the explicit read-only release-inspection command after the closed payload/dependency/SBOM gates; added exact current-payload zero-RID-native-surface proof with fail-closed portable/matching-RID/mismatch/nonzero boundaries and integrated it into the command; added strict external installer identity history evidence blocking downgrade/equality and ProductCode/PackageCode reuse/crossing; added an explicit Windows installer-planning command; verified and reconciled Claude's compiled v244 branch without overwriting newer work, retaining its 1,795-pass/40-fail result; implemented the minimum-width command-bar wrap source fix. Items remain `[~]` pending current Windows validation.
- Checkpoint saved: guarded version 255 SHA-256 `2d238be5413f8b316051ae10016ed4a6f7f3785885261a7081a7f5927cd5af6b`; guarded version 256 SHA-256 `eba0b06214783b180c3a2f1c4348130c90c9406eea0cf6f193588749b4847d1d`; guarded version 257 SHA-256 `ce73a09578e1336a2dcc58a4851de0b9f21af8b6484b12c0c94c66813c2990fd`; guarded version 258 SHA-256 `805f0b7a3826073cd8e71b5e821f008d30c9e8a1011a3835fb3e4c9b0025ba88`; final log-bearing guarded version 259 is being prepared under the unchanged primary artifact identity.
- Tests run: strict UTF-8/no-BOM, JSON/project XML parse, release evidence-order/read-only boundary, authored C# delimiter balance, zero-native fail-closed/read-only boundary, installer identity reuse/downgrade/read-only boundary, explicit-identity/serial-build/no-authoring/no-network PowerShell boundary, scoped focused-check/public-record/private-static uniqueness, SDK-default project placement, full source/doc UTF-8/conflict scan and embedded blank-template SHA-256/ZIP integrity pass. One initial overbroad global private-field uniqueness audit found unrelated pre-existing nested-type duplicate names and was narrowed to the new field without changing source.
- Tests deferred: current post-v244 C# compilation; exact 1080x700 command-bar rerun; routed layer-properties divergence capture; the remaining 38 Windows failures; actual `Inspect-Release.ps1`/`Inspect-InstallerPlan.ps1`; editor/native/browser/AT/installer/signature gates. This environment exposes no .NET or Windows toolchain.
- Stop reason: the run handoff/context edge was approaching after the user supplied a concurrent Windows branch; its evidence, compiler fixes and defect queue were fully reconciled and saved before releasing the lease. No irreversible or cost-bearing action caused the stop.
- Next: refresh the current guarded artifact version and claim a new lease. On Windows, compile the entire current continuation first, then rerun the command-bar and layer-properties regressions in isolation. Without Windows, diagnose the layer-properties result by adding field-specific evidence only if it does not weaken product guards, then work the earliest non-native deterministic failure.

## 2026-11-25 active Codex continuation

- Start: 2026-11-25T01:04:55Z
- End: 2026-11-25T01:52:27Z
- Elapsed: 00:47:32
- Checklist items advanced: recovery verified exact durable version 237 after a stale workspace remount; completed deterministic exact SBOM/closed distributed-license evidence, strict offline vulnerability evidence, exact per-file offline malware evidence, manual SmartScreen/downloaded-launch evidence, a nonpromoting pre-acceptance aggregator, deterministic blocked JSON renderer, atomic fresh report writer and independent exact-schema verifier; completed a focused source-consistency audit/streaming hash hardening; added a pure collision-safe exact-file installer component identity plan, deterministic planning-only manifest and independent exact-schema verifier; closed exact entrypoint x64/ARM64 PE evidence, a conservative exact runtime-prerequisite input plan, external exact installed-runtime evidence, consented offline runtime-package trust evidence and a non-authoring readiness review. All remain `[~]` pending Windows validation.
- Checkpoint saved: restored 237 SHA-256 `6e3c5c744b57357de11df0b3cbbf113e099fdbb4c7e36daff8adcfc7f8088284`; guarded 238 `36b214bb6fefe42387daceee53040724af99f89d2bad849a9e08f9fa448e1cc8`; 239 `7d93ce4cfd514bc4934e78e81e3dc729316e2fa1509f5796146886e4eb7908aa`; 240 `a2662baa35babb4e4e8131f902d3f81da041ab6817ccfe5f04d02bba335db57e`; 241 `8d1d75c44a6595b3cb8dbd31414694ad291ee9e4aeb05946e6b14ca9092d09ac`; 242 `24c5361e299cb3badd01c5bef454654d450b74733c88cf91e8785b44db802f74`; 243 `4670ba115329cd6664f703396b4286e9ce6c43b9801a5bcda77d59185355186d`; 244 `c3b16eae7a1762fe32a78544ba95169bc8f7c6c274ec7c4fe42e04310b1192e7`; 245 `34c36c3e69166e165ac34fe1cbfe82d61db0dee017f6f08cbed8fb19a1e0515c`; 246 `23dc023b4271f0a0f6567ed6804c55a917992a07467e7474d88bbeccb668af40`; 247 `8166b57e0a952492f9ac4c5fdc95c1143cf26210f784435e2a0b64f08124f6f2`; 248 `2d6d94e4dcd44ab89726c28990d7255062aa915635f0879477f7df484d3f7629`; 249 `3dba66f89f103a0c1f0a2e13c0ae8e3b4bdbbd031c43b53b4ecd4342a3b363fa`; 250 `59d16efef4ce3219949dae2f180be6a80886d89cabd938fe943c7f33a99dba5b`; 251 `7013fc221fce837f1eebe67519fab34feaa3204bf83799271eaff73344eef4d3`; 252 `23113a01e6558804b2ca586e5648480584c209d18e2f0636d11a1ac77e837d36`; and 253 `5797aea4cc27fca4f468c187537443ba990c6bb6b9e7cf77d5069b201d6e9313`. The final log-bearing guarded replacement is version 254.
- Tests run: restored archive SHA-256/full ZIP integrity; authored strict UTF-8, JSON/project XML, C# delimiter, read-only/no-network/no-launch/no-bypass/nonpromotion/atomic-writer/no-attestation-verifier boundary, conflict-marker and embedded-template SHA-256/ZIP gates passed for all eight new increments. Unique non-partial public type, new private-static field, focused-check name and project-placement audit gates also passed.
- Tests deferred: C# compilation and every Windows/editor/native/browser/AT/installer/signature gate remain deferred because this environment has no Windows/.NET toolchain.
- Stop reason: the execution-turn handoff edge was approaching after sixteen source files and twenty-eight focused release checks were advanced; the final consistency/archive/version-guard save completed before releasing the lease. No irreversible, cost-bearing or feature blocker caused the stop.
- Next: on Windows, compile the entire continuation serially with shared compilation disabled, start with expanded `ReleaseInventoryChecks`, fix source/compiler failures, then run the full regression/editor/native/browser/AT gates before any installer authoring.

## 2026-11-24 resumed Codex run

- Start: 2026-11-24T17:05:29Z
- End: 2026-11-24T21:55:07Z
- Elapsed: 04:49:38
- Checklist items advanced: all earlier items recorded in this entry remain; this continuation additionally completed the exact-runtime Playwright browser-smoke source/deferred evidence, bounded standalone release inventory, strict runtimeconfig deployment evidence, permanent installer family/per-user policy, conservative framework-dependent security/package-limit review, exact deps catalog/edge/runtime-asset closure, source-backed user guide, explicit release-acceptance matrix, Windows-only serial release-inspection command/JSON mode and read-only exact-subject Authenticode/timestamp/signtool verification command. Every new distribution item is marked `[~]`, not validated.
- Checkpoints saved: versions 154 through 236 are preserved under the unchanged artifact identity and guarded replacements. Version 228 browser-smoke source is SHA-256 `fcebedad56ae76c42156c6c5cc23225694d71e02fe4a54e91ab829f8a538fbff`; 229 release inventory `1056fac1a1c46eb1714a2412c7dda82f0f32fa8fa0fc4f518e4b1c38923f01e5`; 230 deployment evidence `797b604fd10f69604ee11544ddf74e2978e951a8372cf21787950267237ae39b`; 231 installer policy `5560c7b8ada2d9f7badc1ae3504b6b32ad4d3693968664832d38d99f7519361a`; 232 security review `ebe112587e3f3d76e77316de82206590b183ecfc3033f74260f0cb23f76ffa86`; 233 dependency evidence `421873c78de0fa5299f8d0edd4e1c25461a09394f92834e4caf48d7f35b9a21b`; 234 user guide/matrix `17ea24c098ad6c78f60e9570117c4e5e1f935619017c4ccfe67879deea296dbb`; 235 release inspection command `90bac8d346fa71aa852a2c9a46777cf2b4a026b9b40eacdb6c54f354ddfc1115`; and 236 signed-release verifier `f17e4f16f33f1293d3dbfd82c2d15c51fbdc88450f7225304c97aee4c1532a90`.
- Tests run: 18 exact-player Node DOM assertions and 106 exact-resource SCORM Node assertions passed repeatedly. Strict UTF-8, JSON, project/XAML XML, JavaScript syntax, authored C# delimiter, PowerShell no-write/no-sign/serial-build boundary, source-control-label, conflict-marker, exact embedded-template SHA-256/ZIP and every checkpoint ZIP-integrity gate passed. The Playwright harness attempted Chromium but the container denied its process-singleton socket before page creation; it failed with bounded evidence and zero browser assertions credited.
- Tests deferred: every isolated C# addition and PowerShell command remains uncompiled/unrun because this environment has no .NET/Windows toolchain. Windows WPF/editor/failure behavior, native Storyline 360 disposable open/separate-save/reopen, official SCORM XSD/PIF, real browser/LMS/AT, final publish/deps/security command, MSI behavior and Authenticode/timestamp execution remain pending.
- Preserved: the last Windows-tested 0.24 App/Core reports and hashes; every original `.story`; unknown package data/source ownership; the blank template at SHA-256 `F47606B0CC6F2B9CCE85D4F1536264A9EDE314E929AFD28C04F6559209194800`; and all saved source checkpoints under the unchanged artifact identity.
- Stop reason: the run handoff window was approaching after completing and saving nine additional reversible increments; Windows-only validation is the next active gate. No feature failure, cost-bearing action or irreversible action caused the stop.
- Next: on Windows, compile the entire isolated source serially with shared compilation disabled; run `ReleaseInventoryChecks` fixtures and the full regression/corpus suites; inspect the actual editor; perform disposable native Storyline acceptance; run `Inspect-Release.ps1` against the final framework-dependent publish; then build/test/sign the installer only after those gates pass and run `Verify-SignedRelease.ps1` on final bytes. If Windows remains unavailable, continue source work only from the next unblocked checklist item without changing tested binaries/reports.

## 2026-11-24 active Codex run

- Start: 2026-11-24T12:27:47Z
- End: 2026-11-24T13:08:49Z
- Elapsed: 00:41:02
- Checklist items advanced: Stage 9 screen-capture frame and mouse resource evidence; Stage 4 exact theme/master/layout ownership inventory; structurally empty same-master Apply Layout Core action and accessible editor route; direct plain slide-notes Core action and accessible editor route; direct stored slide menu-visibility Core action and accessible editor checkbox; direct stored slide-count Core action and accessible editor checkbox. All source-only increments remain `[~]` pending Windows validation.
- Checkpoints saved: versions 133 through 152 under the unchanged primary Library identity. Version 152 is the completed slide-count property/UI source checkpoint at SHA-256 `68676C4E6B3EF2296AA8393411CD6088B949EDD194C5092AC15332C6A212BF8C`; the final log-bearing replacement is version 153.
- Tests run: strict UTF-8 source/docs reads, JSON parse, project/XAML XML parse, XAML handler resolution, authored-source delimiter checks, conflict-marker scan, exact embedded-template SHA-256 and ZIP integrity, plus checkpoint ZIP integrity after each completed increment.
- Tests deferred: C# compilation, all Windows WPF execution/editor inspection, actual Save Copy/native Storyline comparison and corpus checks. This runtime has no `dotnet`, `csc` or `mcs` and no retained `.story` corpus.
- Preserved: the last Windows-tested 0.24 App/Core binaries and all hash-bearing reports; original `.story` files; unknown package data; the unchanged blank template at SHA-256 `F47606B0CC6F2B9CCE85D4F1536264A9EDE314E929AFD28C04F6559209194800`.
- Stop reason: run limit approaching after six completed source increments; the bounded lease was released only after the final feature gate, and the exact next Windows/source step is recorded below.
- Next: compile the complete isolated source serially on Windows with shared compilation disabled, run the expanded PackageHistory/NewProject WPF checks, inspect the actual editor controls and perform disposable native open/separate-save/reopen comparison. If Windows remains unavailable, continue the next closed slide-property or transition-evidence slice without changing tested outputs.
