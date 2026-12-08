# StoryCanvas 0.13 course authoring branch checks

Built and checked on Windows with .NET 10 on 2026-11-22. This is an isolated branch based on local tested 0.12. The primary revision-20 artifact, including newer clipboard source, is preserved unchanged and still requires synchronization/integration.

New scene/slide organization passed 53 Core checks (21 focused fixtures plus all 32 supported projects) and eight actual WPF component checks. All 32 corpus projects also completed a new-scene-from-slide/save/reopen/Undo sample. No original source project was changed.

Existing editing, object/clipboard, history, save and WPF regressions were rebuilt and rerun against the final branch source. Some retained harness filenames use v012; the report hashes below and validation index bind them to this branch's final binaries.

| Suite | Passed | Failed |
| --- | ---: | ---: |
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
| Creation WPF | 6 | 0 |

Total: 1315 passing checks across 18 suites.

Core DLL SHA-256: `F64F4FFF9E626057AD4D303F63768B1DDB87C821108A2A9EA459564D1FE2DBF9`

App DLL SHA-256: `767EF008BB3E485430A0F749D23A5324467FAAED51C9D10E511954DD8CA2F705`

The checks exercise source XML/package preservation, save/reopen, original-byte Undo, rollback/Redo, actual routed WPF commands, accessible field names and arranged-client renders. They do not certify native Storyline acceptance, OS pointer/key injection, interaction playback, new blank slides/projects or publishing. See course-organization-contract.md and integration-handoff.md.
