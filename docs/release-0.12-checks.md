# StoryCanvas 0.12 release checks

Validated on Windows on November 22, 2026. Final published app/Core hashes match all current model/editor reports; linked writer reports match the exact unchanged writer source. Builds ran serially with shared compilation disabled.

| Suite | Passed | Failed |
| --- | ---: | ---: |
| arrangement-ui-v012-check-results.json | 28 | 0 |
| authoring-ui-v012-check-results.json | 8 | 0 |
| clipboard-images-v012-check-results.json | 45 | 0 |
| creation-ui-v012-check-results.json | 6 | 0 |
| desktop-v012-check-results.json | 24 | 0 |
| flow-v012-check-results.json | 18 | 0 |
| group-geometry-v012-check-results.json | 42 | 0 |
| object-arrangement-v012-check-results.json | 41 | 0 |
| object-clipboard-v012-check-results.json | 45 | 0 |
| object-creation-v012-check-results.json | 41 | 0 |
| object-structure-v012-check-results.json | 45 | 0 |
| package-history-v012-check-results.json | 48 | 0 |
| package-parts-v012-check-results.json | 10 | 0 |
| package-writer-v012-check-results.json | 800 | 0 |
| save-reliability-v012-check-results.json | 9 | 0 |
| text-authoring-v012-check-results.json | 44 | 0 |

Mapped registered picture assets now paste between slides/layers within the same open project. Selected snapshots include image bytes/declaration hashes and proven source relationships. Paste rechecks current ownership, appends or reuses target media links, and creates the object plus relationships as one Undo action. Source/global media bytes and declarations stay unchanged. Missing target .rels parts are created only through the package graph validator. Older or unmapped resource snapshots remain source-part-bound; foreign sessions/projects are still rejected.

The image suite has 13 focused cases plus an inventory pass over all 32 supported projects. It performs 27 real cross-slide picture copy/save/reopen/byte-compare/Undo cycles; five projects have no eligible sample under the mapped contract. Focused cases cover new/reused links, no duplicated shared media, lexical target preservation, fresh link IDs, namespaces/layers, checksums, stale media/declarations, forged/malformed bindings, unknown/literal references, source-part fallback, post-planning rollback/Redo, Cut/Paste separation, UTF-16/BOM, and percent-encoded URI filenames.

All 306 prior Core checks plus 45 image checks total 351. The ten package-part scenarios, nine Windows save scenarios and 800 preservation assertions pass. Five WPF suites total 84 checks, including actual routed Copy/Paste of a real course picture to another slide, target image decoding/rendering, source hash preservation and Undo. Source assertions and earlier reports were refreshed after final resource-ownership/URI changes; no report was relabeled with a different binary hash. Final published binaries are the tested binaries.

Actual arranged editor captures were reviewed, including the transferred image in the Call Center course. WPF checks use an isolated clipboard transport and do not change the user's live clipboard. Native OS clipboard sharing, OS pointer/key injection and native Storyline acceptance remain unverified. Cross-project transfer, unknown relationship rewriting, external file import and full playback/media authoring remain unfinished. Group/state scaling, scene/slide/project creation, layers/states, triggers/variables, preview, assessment, accessible publishing and distribution/recovery remain on the roadmap.

The 0.11 checkpoint was saved before continuing this increment. Its new text/shape factories remain included and tested. Disposable large corpus copies use owned OS temporary directories and are cleaned after successful checks. Source originals remain untouched; no courses were published or external messages sent. If Windows becomes unavailable, continue isolated source implementation and defer testing as the user directed.

App SHA-256: `9A94624DB339A2582116EEE8AA865ED30BF1B7D6F8B633B529C493D792D4FF66`

Core SHA-256: `3E997EFF35267CD812D531A66603CD6F1246D835952ABFB170E1D7940800F626`

Launcher SHA-256: `AD63D7F9DC606226DBB769291C313F47B40FC833B01BB73D65E4584CEAA91206`


## Concurrent source preservation

Fresh writeback metadata revealed an intervening source-only branch in revision 15. Its unchanged 0.11 production tree and pending image-transfer prototype were inspected before replacement. The complete incoming revision is preserved byte-for-byte as pending/reconciled-library-v15.zip, with its digest and comparison findings in concurrent-source-reconciliation.md. The archived prototype is not compiled into the tested 0.12 application.
