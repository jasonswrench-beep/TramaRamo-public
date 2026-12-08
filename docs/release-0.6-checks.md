# StoryCanvas 0.6 release checks

The final published app and Core DLLs match the exact hashes recorded in every current report.

| Suite | Passed | Failed |
| --- | ---: | ---: |
| object-arrangement-v06-check-results.json | 41 | 0 |
| text-authoring-v06-check-results.json | 44 | 0 |
| arrangement-ui-v06-check-results.json | 9 | 0 |
| authoring-ui-v06-check-results.json | 7 | 0 |
| desktop-v06-check-results.json | 24 | 0 |
| flow-v06-check-results.json | 18 | 0 |

The arrangement suite includes nine focused scenarios and 32 real ZIP/XML projects, sampling 96 moved/arranged/ordered objects. It independently inspects stored bounds and stacking order, preserves nested child metadata and unknown XML, checks mirrored bounds and rotated-alignment rejection, validates all-or-nothing rejection, and proves that undo can restore every starting package byte. Original project hashes remain unchanged. A reference-only group-child fixture rejects stacking edits when parent ownership is ambiguous.

The text suite includes twelve focused scenarios and the same 32 supported projects, sampling 179 text objects including 83 state-backed labels. It checks rich/plain text, paragraphs, fonts, matched and distinct state labels, XML/Unicode content, replacement, invalid/foreign objects, transactions, save/reopen, untouched members and source preservation.

The four desktop suites total 58 passing component checks. They exercise actual WPF resources and controls, additive and extended selection, stable Timeline ranges, primary/size references, selected outlines and resize handles, group commands, stage/list order, draft handling, source-backed saves, layer isolation, course flow and route navigation. An arranged client capture of the multi-object panel was reviewed. These checks do not inject OS pointer/keyboard events or establish native pixel equivalence.

Large corpus copies now use unique OS temporary run directories and are deleted after successful checks. An initial desktop save/reopen test in the synced workspace encountered an external file lock during temporary-file cleanup. Its disposable target now uses a unique OS temporary filename and the functional test passed on rerun. This does not certify cloud-sync lock handling: cleanup can still mask an underlying save exception, so Windows sharing-violation handling is recorded as a follow-up before extending structural package operations. Applied edits remain in memory if saving fails.

Native Storyline acceptance remains unverified; the earlier native launch timed out. Playback, scoring, independent publishing, new object/slide creation and complete group/state transforms remain unfinished. Grouped, inherited, interaction-owned or ambiguous stacking content stays restricted instead of being partly rearranged.

Published app SHA-256: `0801C473391CEFCF11284267E4F32465837D03C6480146A5CD3DEA8C2473776D`

Published Core SHA-256: `3C0352EAE0EED464EA920FA182F68220DDBB7EC99DE7F4D217EBA57DD2E41105`
