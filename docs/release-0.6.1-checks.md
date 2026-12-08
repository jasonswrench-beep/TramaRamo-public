# StoryCanvas 0.6.1 release checks

Validated on Windows on November 22, 2026. The final app and Core hashes below match every current Core/WPF report and the published app directory. Builds ran serially with shared compilation disabled. This increment completes the recorded save-cleanup follow-up before structural authoring.

| Suite | Passed | Failed |
| --- | ---: | ---: |
| save-reliability-v061-check-results.json | 8 | 0 |
| package-writer-v061-check-results.json | 800 | 0 |
| text-authoring-v061-check-results.json | 44 | 0 |
| object-arrangement-v061-check-results.json | 41 | 0 |
| authoring-ui-v061-check-results.json | 8 | 0 |
| arrangement-ui-v061-check-results.json | 9 | 0 |
| desktop-v061-check-results.json | 24 | 0 |
| flow-v061-check-results.json | 18 | 0 |

The eight save-reliability scenarios compile the actual package writer. Deterministic deletion faults preserve the original exception identity/stack; access-denied deletion cannot mask archive failure; absent files and successful cleanup are harmless; unexpected programming errors still surface. Actual copies preserve source bytes. An invalid promotion preserves existing data. Real Windows locks cover both destination replacement and owned temporary-file deletion, including successful retry/cleanup after releasing the handles. Windows replacement can report access denied (5), sharing violation (32), or lock violation (33); the fixture checks these codes and independently verifies unchanged source/destination bytes. The first run exposed the access-denied variant, and the fixture was corrected before the final passing run.

The package-writer suite passed 800 preservation assertions over synthetic ZIP cases and the real assessment fixture. It checks raw compressed records, central metadata, unknown members, names, comments, descriptor variants, source protection and rejected unsupported archive formats. Its disposable large copies now live under an owned unique OS temporary directory and are removed after successful checks. These linked-writer suites report their test-assembly and writer-source hashes; they do not label those assemblies as the desktop Core DLL.

The editor save path is exercised through the same asynchronous method used after destination selection. With a real locked destination, applying a text draft and attempting to save retains visible text, dirty state, Undo, original/destination hashes, error guidance and enabled retry controls. Releasing the lock permits save/reopen, clears the error, records the saved copy and retains Undo. Existing source protection and atomic promotion remain intact. Saving still never overwrites the opened original.

The text and arrangement suites passed 85 checks, each covering all 32 supported ZIP/XML projects: 179 sampled text objects (83 state labels) and 96 arranged objects. Source hashes remain unchanged. Four WPF suites passed 59 component checks. Actual arranged client-area captures of the save-failure editor and the real Quiz Module 5 label editor were reviewed. These are in-process component checks; OS pointer/keyboard injection and native Storyline acceptance were not performed.

Cleanup is best effort: a locked temporary may remain until its external handle closes. This fix preserves the primary save error; it does not implement autosave/recovery, automatic stale-file scavenging, or certify every cloud-sync provider. Native reopen/playback remains an independent validation gate. Group/state transforms and structural object creation remain incomplete.

App SHA-256: `E9369A306AB80326A15F3AA79504C23FEC17E48AF91760C299C43BFDCF0A321C`

Core SHA-256: `A190DF46074C3156C1558D275BE746588D1A4D551039FBAA37B2F525FFC797C5`

Launcher SHA-256: `42495C17E985090F5D2841A93D5EFF5B2F1FE7D96C9E72B53664DECBB1949D4A`
