# StoryCanvas 0.23 checks

Built and checked on Windows with .NET10 on 2026-11-23. Combines the reconciled primary31/33 clipboard/media/tabs workflows with Windows scene/slide/project authoring and independent layers and existing-layer name/visibility controls and source-backed layer order, guarded empty-layer deletion and closed independent-layer duplication. Source and reports retain exact binary hashes; original courses remain unchanged.

Deferred Windows checks fixed image-use asset resolution and found that WIC accepted corrupt zlib data. File import now validates bounded decompressed scanline length/filter/checksum before WIC decoding, including Adam7. Independent positive and malformed byte vectors and actual routed controls are checked.

All32 original courses passed new layer creation/content/save/reopen/original-byte Undo. Native accepted both source and duplicate layers through separate save/reopen. Both retain text, geometry, settings and8500ms timing. A strict inventory compares all three layers with only the observed original unselected layer timeline visible flag true-to-false normalization allowed; raw inventory equality is false and normalized equality is true. The authored file remains unchanged. The prior empty-layer deletion contract remains covered. Source order is back-to-front; the editor reverses it and keeps the base last. The new properties dialog changes mapped name/visibility/pause/modal fields atomically while preserving content, timing and unknown XML. The separate closed foreign PNG picture contract is implemented and guarded; broader native picture/style/font dependencies remain unsupported. Resource-only snapshots verify bytes/container/ownership, while PNG file import additionally validates decompressed pixels. No dummy authoring controls are added.

All listed suites use the final DLL hashes below. Historical harness/report suffixes are retained filenames, not old test runs. Native Storyline360 opened/displayed/saved/reopened the generated remaining Updated details layer, retained text/settings/geometry and8500ms timing in an independent XML inventory, and left the authored source unchanged. That native report matches the final Core hash. Native font units/cache defaults are normalized; exact font-size, group/state scaling, playback, scoring, publishing and whole-corpus native equivalence remain unverified. Actual WPF routed controls/arranged clients were checked; live OS editor/clipboard interoperability remains separately deferred after app approval timeouts.

| Suite | Passed | Failed |
| --- | ---: | ---: |
| Independent layer Core and corpus | 60 | 0 |
| Layer creation WPF | 26 | 0 |
| Slide and scene structure Core | 48 | 0 |
| Course structure WPF | 6 | 0 |
| Blank slide and scene Core | 48 | 0 |
| Slide insertion WPF | 9 | 0 |
| Course organization Core | 53 | 0 |
| Course organization WPF | 8 | 0 |
| Image clipboard | 45 | 0 |
| Object creation | 41 | 0 |
| Text authoring | 44 | 0 |
| Object arrangement | 41 | 0 |
| Groups | 42 | 0 |
| Package history | 48 | 0 |
| Object structure | 45 | 0 |
| Object clipboard | 45 | 0 |
| Package parts | 10 | 0 |
| ZIP preservation | 800 | 0 |
| Windows save reliability | 9 | 0 |
| Arrangement WPF | 28 | 0 |
| Authoring WPF | 8 | 0 |
| Desktop WPF | 24 | 0 |
| Flow WPF | 18 | 0 |
| Creation and portable paste WPF | 7 | 0 |
| Portable text/shape clipboard Core | 18 | 0 |
| Portable PNG resources Core | 55 | 0 |
| PNG file/media usage WPF | 15 | 0 |
| Multiple slide tabs WPF | 11 | 0 |
| Independent new-course Core | 11 | 0 |
| New course WPF | 9 | 0 |

Total: 1632 passing checks across 30 suites.

Core DLL SHA256: `677ED4B6DB8177C794840C52932045F6EF9BB0D3A0B85571BDCABBBF1D9E5FCD`

App DLL SHA256: `2A77C4C5AEBC2C1B0BF58E79E110D28C74499FD748E9078F1E153ABD02EA571D`

Original .story files are not bundled or modified. See reconciliation-v023.md, native-layer-duplicate-v023-results.json, new-project-template-origin.md and the operation contracts. Refresh current primary metadata, inspect any newer source and retain its version guard before replacement. Preserve the exact previous app/source checkpoints.
