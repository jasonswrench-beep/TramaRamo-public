# StoryCanvas 0.8 release checks

Validated on Windows on November 22, 2026. Current reports match the published Core/app DLLs or the exact preserving-writer source hash. Compilation ran serially with shared compilation disabled.

| Suite | Passed | Failed |
| --- | ---: | ---: |
| group-geometry-v08-check-results.json | 42 | 0 |
| text-authoring-v08-check-results.json | 44 | 0 |
| object-arrangement-v08-check-results.json | 41 | 0 |
| package-history-v08-check-results.json | 48 | 0 |
| package-parts-v08-check-results.json | 10 | 0 |
| arrangement-ui-v08-check-results.json | 18 | 0 |
| authoring-ui-v08-check-results.json | 8 | 0 |
| desktop-v08-check-results.json | 24 | 0 |
| flow-v08-check-results.json | 18 | 0 |
| save-reliability-v08-check-results.json | 9 | 0 |
| package-writer-v08-check-results.json | 800 | 0 |

StoryProject now applies explicit full-part replacements/additions/removals as one in-memory authoring action. Immutable part versions and ordinary lexical edits share history without repeatedly copying media. Undo/Redo restore the part catalog, source XML baselines, scenes/slides, dimensions, variables, media, relationship/template/image/summary caches and saved-state dirtiness. Saving merges current lexical changes with full-part changes against the untouched original archive. Undoing every action still produces a byte-identical original copy.

Validation rejects conflicting names, unsupported limits, missing roots/last slides, malformed XML, duplicate edited-layer object identities, new or removed internal relationship targets, known scene references and missing content types. Relationships/content-type changes are explicit; external links are retained without fetching them. Failed validation leaves models, history and Redo intact. This is an authoring primitive, not a complete private-format schema validator: callers still own native metadata/identifiers, triggers and unknown embedded references. Structural creation controls remain unavailable until operation-specific factories and ownership guards are implemented.

The structural suite passes 16 focused scenarios plus all 32 supported ZIP/XML corpus projects. It covers inserted slides followed by text edits, full-part rebasing after lexical drafts, stale objects after index shifts, foreign/removed model rejection, valid and rejected removal, media immutability and checksum resolution, UTF-16/BOM and unknown XML preservation, mixed transaction rollback, no-op normalization, metadata/render-cache refresh and real Windows structural-save failure/retry. The corpus performs a full-part comment insertion followed by an owned text edit, save/reopen, unrelated-part hashing, Undo and exact original-byte restoration. It does not claim native creation/acceptance.

Existing group/text/arrangement regressions pass 127 checks. The structural suite adds 48 checks; ten package-part scenarios, nine save-reliability scenarios and 800 package-preservation assertions were also rerun. The four WPF suites pass 68 checks. Three new actual-editor component scenarios verify stage/selection refresh, editing a newly inserted object, Undo/Redo, removal of a selected object and safe fallback after Undo removes a selected slide. Rendered editor captures were reviewed after layout; no OS pointer/key injection or native Storyline acceptance is claimed. Source originals remain untouched and successful disposable corpus outputs were cleaned from owned temporary directories.

The native/shared-desktop launch limitation recorded in release-0.7-checks.md remains. Full group/state resizing, grouping/ungrouping, source-backed object clipboard/creation, scene/slide/project authoring controls, runtime playback, assessment and accessible publishing are still unfinished. Continue guarded source-backed object operations next, then the remaining roadmap. Do not repeat completed ZIP changes or structural snapshots.

App SHA-256: `31A3CA76FF6B6D30B5D96D933F1416C60FEEC478DA0F69E891ED23AEFFA08E68`

Core SHA-256: `8455A02E6505B769748256B644C5DEEE6856CB76B9346B61ED65151CE607492C`

Launcher SHA-256: `08EA68BEEFB7F3962BD77831285563CE24917F7675728F471B6A5AD12D67B646`
