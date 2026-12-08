# StoryCanvas 0.7 release checks

Validated on Windows on November 22, 2026. Published app/Core hashes match every current report below. Builds ran serially with shared compilation disabled; no build outputs were compiled concurrently.

| Suite | Passed | Failed |
| --- | ---: | ---: |
| group-geometry-v07-check-results.json | 42 | 0 |
| text-authoring-v07-check-results.json | 44 | 0 |
| object-arrangement-v07-check-results.json | 41 | 0 |
| arrangement-ui-v07-check-results.json | 15 | 0 |
| authoring-ui-v07-check-results.json | 8 | 0 |
| desktop-v07-check-results.json | 24 | 0 |
| flow-v07-check-results.json | 18 | 0 |

Existing groups now have explicit source ownership models on base slides and layers. Whole-group selection includes nested and hidden members. Moving a complete supported group updates the group, nested-group and leaf loc rectangles once in one lexical Undo transaction. Independent objects can move in the same transaction. A precise X/Y dialog validates input inline, keeps rejected values available, commits one complete move, and cancels without edits. Partial groups, foreign/mixed-layer selections, cyclic/shared/missing ownership, ambiguous coordinates, unsupported transforms and overflow cannot partly mutate. Group/state resizing and grouping/ungrouping remain unfinished.

The group suite has ten focused scenarios plus an inventory pass over all 32 supported ZIP/XML projects. It found 176 direct slide/layer root groups, of which 151 satisfy the current movement contract. It performed 34 sampled group move/save/reopen checks in 12 projects. It independently inspects group/member coordinates, local state artwork, unknown payload, layer isolation, original hashes, stale models, no-op history, rollback and exact byte restoration. The 25 other root groups remain read-only under this contract; 24 lack unique explicit child references and one has unsupported group transform/structure. The separate raw inventory counts 260 group records including nested/state groups and is not the same scope.

The format inspection identified explicit UserDefinedLocation and UserDefinedSize flags. Position/size edits set only the applicable existing numeric flags and preserve unknown bits. Tests include a high unknown bit, unchanged local state flags and exact Undo. The static metadata source and limits are in geometry-source-contract.md. No native code or runtime DLL is bundled with StoryCanvas.

Text and ordinary arrangement regressions passed 85 checks across all 32 supported projects, sampling 179 text objects (83 state labels) and 96 arranged objects. The four WPF suites passed 65 checks, including source group selection, stage refresh, numeric positioning, invalid/cancel behavior, Undo/Redo, busy state and a real Call Center group. Actual arranged editor captures were reviewed. These checks do not inject OS pointer/keyboard events.

The package writer is unchanged from 0.6.1. Its retained eight Windows lock/retry checks and 800 preservation assertions remain passing evidence for that exact writer source hash; they were not rerun or relabeled as new 0.7 tests. Current group and text suites separately exercise saves using the new Core binary. Original user .story files remain untouched. Disposable large corpus outputs use unique owned OS temporary directories and are removed after successful checks.

Native Storyline launch returned "accessibility window-opened handler did not become ready" and the subsequent window inventory exposed no Storyline window. Direct StoryCanvas launch from the command scope also yielded no targetable shared-desktop window; component rendering/dialog checks succeeded. No native project was opened, saved or certified by that probe. Native acceptance, full state/group scaling, source-lock editing, runtime playback, scoring and publishing remain separate work. The next increments continue within the live build lease rather than treating this checkpoint as a pause request.

App SHA-256: `21D43FE3BDB6E6F8F542A0A9324ACC6E0DA036A47D68FE05136E9369A01CFB24`

Core SHA-256: `2F431433AEDFE456FD24B70AF67716464E50045DCDDA2BD05AA662C54B332275`

Launcher SHA-256: `5232587899AB2E619AF7D257037D84C6EFE7089A90C79ADC8E095EC5E867700E`
