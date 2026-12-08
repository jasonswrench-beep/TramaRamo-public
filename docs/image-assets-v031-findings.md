# Image asset association findings — 0.3.1

Quiz Module 5's missing monsters are ordinary PNG picture objects. The package contains their media bytes, but its image metadata has no `md5Checksum`. Version 0.3 only accepted asset GUIDs with checksums or literal relationship references, so these authored objects had no associated image despite their stored thumbnails showing it.

The package resource naming rule is inferred from independently compared XML identities and ZIP members:

1. Parse a nonzero asset GUID in its canonical dashed form.
2. Interpret the first eight bytes of .NET `Guid.ToByteArray()` as an unsigned little-endian integer.
3. Encode that integer in base 62 with alphabet `0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz`, then prefix `R`.
4. Match the exact, case-sensitive resource stem to one image member under `story/media/`.

This rule is supported by package evidence; it was not recovered from a decompiled managed method. No file-size or relationship-order heuristic is used. Existing MD5 resolution retains priority.

## Independent corpus verification

All **31 ZIP projects from the original 34-project corpus**, plus the owned Call Center source copy, were readable in this verification pass. The three legacy OLE projects were excluded as unsupported containers.

| Evidence | Count |
| --- | ---: |
| ZIP projects checked | 32 |
| Image metadata assets matching uniquely | 1,271 |
| Assets without checksums | 906 |
| Assets whose declared MD5 agrees | 365 |
| Image references checked in slides, layouts, masters, states, and posters | 3,569 |
| References without checksums | 2,831 |
| References with agreeing checksums | 738 |
| References independently confirmed in their owner's relationships | 3,569 |
| Missing matches, ambiguous image stems, checksum conflicts, or distinct asset GUID stem collisions | 0 |

Counts describe the explicitly scoped image metadata types and `assetG`/`thumbG`/`origThumbG` references. They do not claim animation playback or pixel-perfect rendering. All eight quiz projects contain applicable assets without checksums.

## Concrete regressions

| Asset | Original XML object | Correct media member |
| --- | --- | --- |
| Quiz 5 pointing monster | `slide4.xml`, `e88166ae-2601-4e30-854e-57ceb79f2a43` | `R6oZYHQ7gW5s.png` |
| Quiz 5 green monster | `slide3.xml`, `8a006d13-7995-44db-ac6f-352e6e5dba66` | `R5fof0iQIcFT.png` |
| Quiz 5 directions green/blue monsters | `slide2.xml`, `fde98a4a-8b65-4c62-b63d-09e161b17d57` / `2f4ca74f-d56e-4536-a106-7657397a276a` | `R6dJyGEu8FJj.png` / `R5oLyXZhFPNQ.png` |
| Quiz 5 title video poster | `slide.xml`, `1cd5fad4-0445-42e8-a29b-b7edb85d5a43` | `R6lGBOSYJshe.jpg` |
| Older T&D book cover | `slide16.xml`, `6ec37421-ad54-4d73-8e8c-b406ae01a122` | `R6GmJK4E4yK1.jpg` |
| Module 1 intro poster | `slide.xml`, `330887ae-22ee-4547-805f-384059a8e65f` | `R5oEHLjlb4Hb.jpg` |

The older cover's metadata reports 3,424,339 bytes while its stored JPEG is 571,853 bytes. A Quiz 5 line reports 24,378 bytes while its stored PNG is 11,780 bytes. Both resolve by identity; these examples demonstrate why matching size would lose valid assets.

## Implementation guards and checks

The fallback requires a declared, valid, nonzero asset GUID; no distinct declared GUID sharing the stem; exactly one allowed image member; and an owning relationship before assigning that image to an object. The global asset-reading API can resolve a declared identity independently of an owner. Ambiguous and unregistered identities remain unresolved. A declared checksum that cannot be found does not silently fall through to filename matching.

The executable `tests/image-assets/ImageAssetChecks.csproj` passed **57 assertions** over eight fixed actual assets and ten synthetic cases. It verifies MD5 and byte-length constants, independently read ZIP bytes, asset aliases, wrong size metadata, invalid/unregistered identities, absent owner relationships, ambiguous extensions, GUID stem collisions, checksum priority, and unavailable checksums. Actual source hashes stayed unchanged.

Evidence files:

- `image-assets-v031-corpus-evidence.json`
- `image-assets-v031-quiz5-evidence.json`
- `image-assets-v031-check-results.json`
