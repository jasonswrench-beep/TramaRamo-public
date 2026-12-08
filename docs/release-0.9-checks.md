# StoryCanvas 0.9 release checks

Validated on Windows on November 22, 2026. All current report hashes match the published Core/app DLLs or exact preserving-writer source. Builds ran serially with shared compilation disabled. Source inputs predate their final compiled assemblies.

| Suite | Passed | Failed |
| --- | ---: | ---: |
| group-geometry-v09-check-results.json | 42 | 0 |
| text-authoring-v09-check-results.json | 44 | 0 |
| object-arrangement-v09-check-results.json | 41 | 0 |
| package-history-v09-check-results.json | 48 | 0 |
| object-structure-v09-check-results.json | 45 | 0 |
| package-parts-v09-check-results.json | 10 | 0 |
| arrangement-ui-v09-check-results.json | 22 | 0 |
| authoring-ui-v09-check-results.json | 8 | 0 |
| desktop-v09-check-results.json | 24 | 0 |
| flow-v09-check-results.json | 18 | 0 |
| save-reliability-v09-check-results.json | 9 | 0 |
| package-writer-v09-check-results.json | 800 | 0 |

The editor now has working Duplicate/Delete buttons and Ctrl+D/Delete for supported independent text, shape and picture objects. Copies preserve their source formatting, unknown payload, timing and shared media while receiving new object/version/timeline GUIDs. Exact owned attribute references remap across a batch. Copies move 20 px and stack above the current top item, preserving order and flips. One Undo restores the complete action. New copies become selected, can be edited independently and retain IDs through Redo. Text editors keep text shortcuts; busy/drag/marquee and empty-selection guards prevent unintended structural actions.

Deletion checks remaining XML/encoded references before removing exact declarations. Referenced objects reject atomically with the original selection, applied edits and Redo intact. Original source projects, shared resources and unknown parts remain untouched. Stateful/grouped/inherited/animated/linked/source-locked/unmapped composite content remains read-only for these commands. See object-structure-contract.md for supported ownership paths and limitations.

The object suite passes 13 focused scenarios plus all 32 supported ZIP/XML projects. It inventories 1696 supported current root objects and samples 63 duplicate/save/reopen/delete cycles across those 32 projects. Focused cases inspect fresh owned GUIDs, zero sentinels, root and timeline references, source stacking ties, geometry flags/flips, unknown XML, cross-object references, inherited namespace aliases, UTF-16/BOM, layers, source locks, mixed/foreign/invalid selections, exact Undo and reference-failure rollback. The raw structural inventory counts a different scope including state records; it is not interchangeable with this model inventory.

The existing group/text/arrangement suites retain 127 passing checks. Structural history adds 48 and object actions add 45, for 220 Core editing/model checks. Ten package-part scenarios, nine Windows save-reliability scenarios and 800 package-preservation assertions also pass. The four WPF suites pass 72 checks, including real routed Duplicate/Delete, selected new IDs, Undo, referenced-delete error/retained state, focused keyboard handling, active-input guards and disabled unsupported controls. Actual arranged editor captures of duplication and blocked deletion were reviewed. No OS pointer/key injection is claimed.

Large disposable corpus copies used owned OS temporary directories and were cleaned after successful checks. The earlier native/shared-desktop launch limitation remains; no native course acceptance or interaction-runtime equivalence is certified. Opaque non-XML reference semantics and native accessibility/focus-order integration need further validation. Full group/state scaling, grouping/ungrouping, object clipboard/new object factories, scene/slide/project authoring controls, independent preview, assessment, media authoring, accessible publishing and recovery/distribution remain unfinished. Continue the next incomplete workflow without repeating these tested milestones.

App SHA-256: `1F575E63627942D6D0C4653D0AF8FC88F9E529C3A1CF629804BE9400342E4936`

Core SHA-256: `77B99F85D14777D9F8C06A28304D863867EC3132EFE7CE9EFCB7B7EE14E4BD3B`

Launcher SHA-256: `FCC9C4EDE6C496C2FD4EAAE6D4A3A682ACF1C22B8DB96000EFDE67F1C4DFF105`
