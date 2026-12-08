# StoryCanvas 0.2 regular regression

Final Core checks on November 21, 2026 covered both authorized roots: `{articulate-projects}` and `{cmm125}`.

| Check | Result |
| --- | --- |
| Discovered source projects | 34 |
| ZIP projects opened and edited | 31 passed |
| Legacy OLE projects | 3 rejected clearly |
| No-change copies | 31 byte-identical |
| Text edit/reopen and unrelated decoded/raw ZIP preservation | 31 passed |
| Undo/redo | 31 passed; undo restored exact source bytes |
| Rename and editable object bounds | Separate round trip passed |
| Malformed fixtures | 6 rejected clearly |
| CP437 filenames and multiline plain-label editing | Synthetic regression passed |
| Original SHA-256 values | All 34 unchanged and match discovery |
| Build | Zero warnings/errors |
| Failures | 0 |

Detailed evidence and Core source/assembly hashes are in `corpus-v02-check-results.json`. The complete console report is `check-results/corpus-v02-all/checks-20261121-184439.json`.

`expanded-project-check-results.md` documents deeper structure/media and multiple multiline-run checks for the **four new unique projects**. The original 30 content hashes were skipped only in that deeper suite; all were included in this regular regression. The historical `corpus-check-results.*` files describe the earlier 0.1 baseline.

Native Storyline reopening, complete visual fidelity, interaction playback, quiz scoring and publishing remain unverified. After the full suites passed, a focused APA EMF asset probe verified a later image-extension change: 48,704 bytes resolved with the source-declared MD5 and the original unchanged. The desktop component harness subsequently decoded the actual EMF to a frozen WPF bitmap; see desktop-v02-check-results.md. Full-suite and probe Core hashes are recorded separately; no broad suite was repeated for that small change.
