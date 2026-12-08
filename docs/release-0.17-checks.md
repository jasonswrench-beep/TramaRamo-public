# StoryCanvas 0.17 checks

Built and checked on Windows with .NET10 on 2026-11-22. Combines primary31's deferred closed cross-project text/shape clipboard, explicit rich text, multiple slide tabs, PNG resource preload/file import and mapped media locations with Windows0.15 scene/slide authoring and0.16 independent new courses. Existing tested0.12 and0.15 checkpoints remain preserved.

Deferred Windows checks fixed image-use asset resolution and found that WIC accepted corrupt zlib data. File import now validates bounded decompressed scanline length/filter/checksum before WIC decoding, including Adam7. Independent positive and malformed byte vectors and actual routed controls are checked.

The original32 courses support inventory/preservation and sampled mapped workflows; this does not imply arbitrary scene duplication or imported native shape/font/media portability. Guarded duplication accepts independent mapped content. Resources can preload into Media; foreign picture objects still require a separate closed dependency contract. No dummy authoring controls are added.

All listed suites use the final DLL hashes below. Historical harness/report suffixes are retained filenames, not old test runs. Native Storyline360 acceptance is separately scoped to recorded0.15/0.16 generated samples and hashes. The native investigation found unresolved point/source font scaling; no exact native size, group/state scaling, playback, scoring, publishing or whole-corpus native equivalence is claimed.

| Suite | Passed | Failed |
| --- | ---: | ---: |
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
| Portable PNG resources Core | 47 | 0 |
| PNG file/media usage WPF | 14 | 0 |
| Multiple slide tabs WPF | 11 | 0 |
| Independent new-course Core | 11 | 0 |
| New course WPF | 9 | 0 |

Total: 1537 passing checks across 28 suites.

Core DLL SHA256: `30F75E6614C2B445954B0A1654FA9C830798DF7628571568A6539E044D9A200D`

App DLL SHA256: `21C166C0714973532698CAC399AB2AD016B936746416DE45E16D6C5384758BC8`

Original .story files are not bundled or modified. See reconciliation-v017.md, new-project-template-origin.md and the operation contracts. Primary32 has a valid separate picture-object build lease; this branch remains isolated and must not overwrite it. Refresh current primary metadata, inspect any newer source and retain its version guard before future reconciliation.
