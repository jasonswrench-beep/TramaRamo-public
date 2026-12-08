# StoryCanvas 0.11 release checks

Validated on Windows on November 22, 2026. Final published app/Core hashes match every current Core/WPF report. Builds ran serially with shared compilation disabled. Original .story files remain unchanged.

| Suite | Passed | Failed |
| --- | ---: | ---: |
| arrangement-ui-v011-check-results.json | 27 | 0 |
| authoring-ui-v011-check-results.json | 8 | 0 |
| creation-ui-v011-check-results.json | 6 | 0 |
| desktop-v011-check-results.json | 24 | 0 |
| flow-v011-check-results.json | 18 | 0 |
| group-geometry-v011-check-results.json | 42 | 0 |
| object-arrangement-v011-check-results.json | 41 | 0 |
| object-clipboard-v011-check-results.json | 45 | 0 |
| object-creation-v011-check-results.json | 41 | 0 |
| object-structure-v011-check-results.json | 45 | 0 |
| package-history-v011-check-results.json | 48 | 0 |
| package-parts-v011-check-results.json | 10 | 0 |
| package-writer-v011-check-results.json | 800 | 0 |
| save-reliability-v011-check-results.json | 9 | 0 |
| text-authoring-v011-check-results.json | 44 | 0 |

New independent text boxes, rectangles, rounded rectangles and ovals now have real source factories and working creation dialogs in Properties, including empty slide/layer targets. New declarations own their GUIDs, timing, numeric IDs/names/order, namespace, explicit formatting, rich/formatted/plain text, local bounds and acc/decorative choice. No source object or course resource is cloned as a template. Numeric validation retains rejected input; Cancel makes no edit. Creation is one Undo action and stable new IDs survive Redo and Save Copy/reopen.

The creation suite has nine focused scenarios plus all 32 supported ZIP/XML projects. Each corpus project adds text and an oval, saves/reopens, undoes and checks exact original restoration and source hashes: 64 created objects. Focused checks cover four factories, six independent IDs, consistent text mirrors, explicit font/fill/flags, decorative empty labels, source target duration/namespace/layer, independent later editing/duplication/deletion, foreign/stale/invalid targets, input rollback/Redo, UTF-16/BOM, unknown source XML and saved-state/outer-transaction rollback.

The existing 265 Core model/editing/clipboard checks plus 41 creation checks total 306. Ten package-part scenarios, nine real Windows save scenarios and 800 preserving-writer assertions also passed. Five WPF suites total 83 passing checks, including six new creation cases covering empty-slide eligibility, routed new text and shape actions, validation/retry/cancel, selected identities, Undo/Redo, busy/Story View/drag guards, layer placement and accessible dialog labels. The checks caught stale eligibility after workspace-mode changes; refreshing structural controls on mode transitions fixed it before the final pass. The validation runner also needed the existing desktop/flow harnesses' parent-root argument; that runner issue was corrected before the passing run.

Actual arranged editor and dialog captures were reviewed. These are in-process WPF components, not injected OS pointer/keyboard events or a native Storyline round trip. Numeric insertion is implemented; drag-to-draw, a full shape gallery, native focus-order/accessibility output, full group/state scaling, resource/cross-project transfer, scene/slide/project authoring, preview, assessment, publishing and recovery/distribution remain unfinished. Later text-only edits retain the object's explicit decorative choice.

Disposable large corpus copies use unique owned OS temporary directories and were cleaned after successful checks. No courses were published and no external messages were sent. The user now directs continued isolated source implementation with tests deferred whenever Windows access is absent. Untested work must be marked, with the last tested app/report checkpoint preserved.

App SHA-256: `6B34E9A11CA9D2631D724323DE821760D9245A98931AE7D0FD0A957D74AD7850`

Core SHA-256: `30282BC9792E158DEE36EFF6F0785CCEC40366F1E37B435D81E2D21167F0C529`

Launcher SHA-256: `8D8E7443A34798CEB16434229807B0781AA94906C882377C7747333580AC18AC`

