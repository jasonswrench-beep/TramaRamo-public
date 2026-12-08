# Corpus reader/writer checks

On November 21, 2026 at 18:14 UTC, the independent .NET console checker passed against all 30 source projects in the user-supplied corpus after the final Core changes. Build completed with zero warnings or errors. Detailed per-project evidence is in `corpus-check-results.json`; the full run report is `check-results/corpus-final-core/checks-20261121-181453.json`.

| Check | Observed result |
| --- | --- |
| ZIP projects opened | 27 of 27 |
| No-change Save Copy | 27 of 27 byte-identical SHA-256 matches |
| Original-path save refused | 27 of 27 |
| Single text run edit and reopen | 27 of 27; Unicode and XML-sensitive characters retained |
| Unrelated package members | All decoded contents unchanged; untouched compressed records/central metadata retained except offsets |
| Internal package relationships | No new unresolved relationships |
| Undo and redo | 27 of 27; undo saved every original byte, redo reproduced edited member contents |
| Slide rename and object bounds | One separate generated-copy round trip passed |
| OLE compound legacy files | All three rejected with explanatory errors |
| Malformed fixture rejection | Six of six passed: non-ZIP, missing story part, malformed XML, duplicate part, unsafe path, DTD |
| CP437 ZIP names | Synthetic non-UTF8 slide/media filenames decoded correctly; deferred media read and edited save/reopen passed with unrelated raw records preserved |
| Plain labels and incomplete geometry | Synthetic direct text displayed read-only; incomplete bounds refused without changing the project |
| Source integrity | All 30 hashes unchanged and match the initial read-only inventory |

The text coverage is one supported editable run in each ZIP project, not every text form or object. Direct plain-string labels can remain read-only. The checker does not prove visual or behavioral equivalence, and native Storyline reopening is still **unverified**. Use `corpus-native-roundtrip-checklist.md` before claiming native compatibility.

`IsDirty` is relative to the last saved state. The checks verify clean undo before saving separately from byte-exact undo after saving an edited copy.
