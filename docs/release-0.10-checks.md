# StoryCanvas 0.10 release checks

Validated on Windows on November 22, 2026. All current reports match the published Core/app DLLs or exact preserving-writer source hash. Source inputs predate final assemblies. Builds ran serially with shared compilation disabled.

| Suite | Passed | Failed |
| --- | ---: | ---: |
| group-geometry-v010-check-results.json | 42 | 0 |
| text-authoring-v010-check-results.json | 44 | 0 |
| object-arrangement-v010-check-results.json | 41 | 0 |
| package-history-v010-check-results.json | 48 | 0 |
| object-structure-v010-check-results.json | 45 | 0 |
| object-clipboard-v010-check-results.json | 45 | 0 |
| package-parts-v010-check-results.json | 10 | 0 |
| arrangement-ui-v010-check-results.json | 27 | 0 |
| authoring-ui-v010-check-results.json | 8 | 0 |
| desktop-v010-check-results.json | 24 | 0 |
| flow-v010-check-results.json | 18 | 0 |
| save-reliability-v010-check-results.json | 9 | 0 |
| package-writer-v010-check-results.json | 800 | 0 |

The editor now has working object Copy/Cut/Paste and Ctrl+C/X/V. Immutable selected-fragment payloads preserve source namespace bindings, ownership, timing, formatting and unknown data. Text/shape objects paste between slides and layers in the same project session, including empty self-closing lists and UTF-16 targets. New object/version/timeline GUIDs remain stable through Undo/Redo. Copy has no history; Cut and Paste are independently reversible. Repeated copies offset visibly, while a Cut's first paste retains its name/location. Plain Unicode selected text is also provided to other applications by the default WPF clipboard transport.

The object clipboard suite passes 13 focused scenarios plus all 32 supported ZIP/XML projects. Each corpus project performs copy/serialization/paste/save/reopen/Undo and exact source-byte restoration. 13 samples transfer to a different slide; the others use their permitted source part. Focused checks cover immutable snapshots, inherited/default/aliased namespaces, namespace URIs resembling GUIDs, fresh identities, layer targets, Cut rollback/Redo, resource boundaries, foreign sessions/targets, malformed versions/XML/paths/identities, payload/escaping limits, UTF-16/BOM, missing layers, invalid offsets and unresolved target ownership. Unmapped encoded references/resource aliases cannot be prepared for a destructive Cut.

The 220 existing Core model/editing checks and 45 clipboard checks total 265. Ten package-part scenarios, nine Windows save-reliability scenarios and 800 package-preservation assertions also pass. The four WPF suites pass 77 checks. Five new real-editor clipboard scenarios exercise routed Copy/Paste, repeated offsets/new selection, Cut sharing-failure rollback/retry, cross-slide text editing, referenced Cut, keyboard focus and malformed/replaced clipboard recovery. These component checks isolate the transport in memory and do not alter the user's live clipboard. Default native OS clipboard sharing remains unverified.

Actual arranged editor captures were reviewed. That review found stale sidebar totals after adding a slide; project refresh now updates scene/slide/bank and package-part counts, including Undo. Core source originals remain untouched, and successful large disposable corpus copies were cleaned from owned OS temporary directories. No courses were published or messages sent.

Picture/resource objects currently paste only within their source part; cross-slide relationship transfer, cross-project/session clipboard and native clipboard interoperability remain unfinished. Existing group/state/native launch limits remain recorded in earlier releases. New text/shape factories, project/scene/slide authoring controls, grouping/ungrouping, full coordinated state/group scaling, independent preview, assessment, media authoring, accessible publishing and recovery/distribution are still incomplete. Native Storyline acceptance and OS pointer/key injection are separate checks. See object-clipboard-contract.md for exact behavior and limits.

App SHA-256: `ADC0B0DB2676C522B2D88767DF68A864862C567AACCC4DD22AB3891B995BB0F4`

Core SHA-256: `EF9C4C7DE37AC704E53C00C17A3411331EB7B8A06FB01F003AC5B0D2143C9B78`

Launcher SHA-256: `A7B0F1848101EFB2D1C6FCBECF119C66C9605706E7F32C6301346C9D82BCE0D8`
