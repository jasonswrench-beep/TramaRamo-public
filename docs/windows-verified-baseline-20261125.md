# Windows-verified baseline and isolated continuation

The supplied `StoryCanvas_0.24_EMPTY_NOTES_WINDOWS_CHECKED_HANDOFF_FOR_CHATGPT.zip` is now the baseline. Its SHA-256 is `FCEEACC8E3CFAF642749684E7B3BDBFC640187F70ED3D0E7A924EA558D391D18`. All 796 source files match its manifest, and all seven changed-file before/after hashes were verified against the exact prior empty-notes archive. The original handoff, patch, manifest and raw evidence are retained unchanged in `windows-baseline-evidence/`; that uploaded archive is preserved separately.

The measured Windows result is **34 of 34 suites passing, 1,847 checks, zero failures**, including PackageHistory 123/0, NewProject UI 41/0, InitialState 54/0 and 10/0, Groups 45/0, layer UI 26/0 and ReleaseInventory 29/0. Core/App and all 34 test projects built with zero errors; the handoff records five existing warnings. This result applies only to the supplied tested source. `docs/*-check-results.json` in that source are stale scratch-run leftovers; use `windows-baseline-evidence/evidence/final/run-summary.txt`, the build summary and handoff instead. Earlier failing/derived aggregates are superseded.

The handoff reports `StoryCanvas.exe` SHA-256 `925D215CA7398E78FD4266492DCA8292EF6D47884DE54FA18D0A5D022FE1539C` and Core DLL SHA-256 `B29C3BBEEAE6C484424486EB1A9E707B050946B01872811AA1EB49EE5A0BBF02`. Those binaries were not included in the archive; these are reported hashes, not locally reverified binary files. Build-path-dependent hashes must not be mixed across scratch builds or paired with older reports. The 30 original-course recorded hashes and all 35 original-course modification times are reported unchanged by the incoming Windows evidence.

## Seven fixes retained

- Both state fixtures retain the exact owner/name corrections and whitespace tests.
- The NewProject UI fixture retains `WindowInteropHelper(window).EnsureHandle()`; a clean three-way merge adds the later metadata tests without removing it.
- The three asset-directory verifiers remain byte-identical to the Windows-fixed baseline. Empty asset inventories can omit the directory; declared/physical inventory checks remain closed.
- The PackageHistory zero-asset regression and negative controls remain. The continuation extends that same case for the separate explicit export title through static/player/SCO/resume output; no parallel zero-asset case was added.

The older repair/notes patches were not reapplied. Later metadata, export-title, JPEG normalization, cancellation, comment/header limits and keyboard-focus source were merged onto the tested tree. The later continuation has not compiled or run on Windows. It includes the suggested actual export-dialog status in the WPF failure message.

Further continuation extends the same zero-asset case to verify the explicit export title in both the player and resume archives as well as their folders. Build/validation scripts explicitly rebuild, suppress the first-run banner, and publish from the same rebuilt Release configuration. Those script changes remain source-only and require Windows/PowerShell reruns; the incoming measured result does not validate them.

## Fresh checks and pending gates

After reconciliation, the six exact-resource synthetic Node harnesses were run here: 18 player assertions and 106 SCORM assertions passed. Script/resource SHA-256 values and raw results are in `node-runtime-reconciled-source-20261125.json`. These are new Linux synthetic-VM results, separate from the measured Windows run; they are not browser/LMS/WPF/native or release acceptance.

Compile and run this complete continuation on a fresh Windows scratch tree, serially with shared compilation disabled. Start with PackageHistory, ProjectCreation, PortableImageResource, NewProject UI and ImageResource UI, then all 34 suites with exact logs and binary hashes. Parameterized checks make literal `Check` call-name counts different from runtime suite totals; no derived continuation aggregate is claimed.

Native Storyline 360, actual editor/focus/AT, Playwright/browser/LMS, release/installer inspection, actual installer and signing remain unverified. Release provenance/tagged source and final binary/report binding remain open. Do not install, sign, publish or promote this source as a tested app.
