# StoryCanvas 0.7.1 release checks

Validated on Windows on November 22, 2026. All current reports below pass and match the published DLL hashes or exact package-writer source hash. Builds ran serially with shared compilation disabled.

| Suite | Passed | Failed |
| --- | ---: | ---: |
| group-geometry-v071-check-results.json | 42 | 0 |
| text-authoring-v071-check-results.json | 44 | 0 |
| object-arrangement-v071-check-results.json | 41 | 0 |
| package-parts-v071-check-results.json | 10 | 0 |
| arrangement-ui-v071-check-results.json | 15 | 0 |
| authoring-ui-v071-check-results.json | 8 | 0 |
| desktop-v071-check-results.json | 24 | 0 |
| flow-v071-check-results.json | 18 | 0 |
| save-reliability-v071-check-results.json | 9 | 0 |
| package-writer-v071-check-results.json | 800 | 0 |

The preserving ZIP writer now accepts explicit replacements, additions and removals in one atomic copy operation. Unchanged entries keep their compressed bytes and metadata. Original entry order, preamble, unknown gaps, central extras/comments and trailing data remain preserved. Exact part removal also removes that entry's local record; directory removal is deliberately nonrecursive. Added parts have UTF-8 names, deterministic metadata and stable ordering. Empty changes still produce a byte-identical original copy. Originals remain protected, and failures do not replace an existing output.

Ten focused package-part scenarios cover mixed changes, stored/deflated payloads, signed/unsigned descriptors, Unicode names, first/middle/last/all removals, unknown record bytes, invalid/conflicting paths, count/payload limits, source/overwrite guards, unsupported archives and real Windows sharing/retry. One scenario adds a slide with caller-supplied root/relationship changes, opens it through StoryCanvas, edits/saves/reopens it and removes it with matching unlink changes. It verifies the package foundation, not native Storyline acceptance. The writer does not infer relationships or content types; callers must provide coherent source changes.

Nine save-reliability scenarios and 800 package-preservation assertions were rerun against this exact writer source. Cleanup now explicitly verifies that this save created a temporary file before deleting it. The new ownership check covers both owned and uncreated paths. The full existing group/text/arrangement corpus pass retained 127 checks and all 65 WPF component checks passed. Disposable large files use verified owned OS temporary directories and were cleaned after successful checks.

No structural creation controls are exposed yet. In-memory structural XML snapshots, Undo/Redo, model ownership and graph validation are the next prerequisite. Full group/state scaling, object/project creation, independent playback, assessment and publishing remain unfinished. The existing group positioning editor continues to be checked through its real WPF components; the earlier shared-desktop/native launch limitation remains recorded in release-0.7-checks.md. No native course was opened or certified.

App SHA-256: `2C5949D0CE8AD3131A1578E7B1D8BE21927840A219E310D36B382FE1F33BD380`

Core SHA-256: `5A0B97ACB87528B0933E445FA12F87EEA355B34C98FE53D36E8424292D68A3CD`

Launcher SHA-256: `0769E5F27F3BCD69D19517A074231F57E8A78E2FEAEE25E47532D7A35FA7FD3A`
