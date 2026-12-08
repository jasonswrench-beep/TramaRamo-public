# Text rendering changes and evidence, November 21, 2026

The native Storyline inspection showed the selected Module 1 title using Impact (Headings), 66 points, right-aligned paragraphs, bottom vertical alignment, wrapping, margins of 5/2/5/2 pixels, and **Do not autofit**. This establishes that the renderer must preserve authored font sizes and honor anchoring instead of applying universal font shrinking.

## Source findings

The ZIP/XML samples store `autoFit` values `def`, `none`, `resize`, and `shrink`. Their `wrap` values include `none`, `true`, and `false`. The implementation resolves explicit values through the object, layout placeholder, and master placeholder. Unresolved fitting defaults to `none`; unresolved wrapping defaults to enabled. Text fitting is a rendering behavior and does not alter saved object geometry or authored font-size attributes.

The APA project contains the long note in `story/slides/slide40.xml`, object `cc7c3cf5-ba4e-4e4f-870f-4817f5bfbd26`. Its source box is about 401.20 by 81.05 pixels, with 11.25-point text and a superscript `th`. Version 0.2 clipped this text at the box edge. The new renderer measures the full text with finite wrap width and unlimited height, then anchors it at the source top/center/bottom position. It clips at the slide edge rather than unconditionally at every text box. This restores access to the omitted final lines. Native pixel parity for this entire APA slide has not been established.

The Coronavirus project contains a computed font-style example in `story/slides/slide27.xml`, object `f5f97f28-7033-481d-ab29-111ddcf905bf`. Its authored rich document contains an unstyled span, while its `fmtText` sibling records Articulate Extrabold at 24 points. The renderer now uses those computed style attributes only if both documents have matching block counts and exactly matching ordered `Span.Text` values in each block. Authored content, run ordering, and edit indices always come from `text`. Stale or structurally different caches are ignored.

Text edits synchronize an exactly matching formatted-text mirror in the same undo transaction as the authored text and plain-text mirror. Separate round-trip checks cover this writer behavior; the pixel checker does not save files.

## Implementation

`StoryObject` exposes `TextFitMode` and `WordWrap`. `StoryTextRun` exposes `Elevation` and `Strikeout`. The WPF renderer supports superscript/subscript placement and strikeout, allows no-autofit overflow, preserves vertical anchors, and shrinks only when source fitting requests it. Shrinking uses measured WPF text and uniformly scales font sizes and paragraph spacing to fit the available height; it is an approximation of native font fitting.

## Verification

The app build succeeded with zero warnings and zero errors. The actual WPF renderer passed six checks; reproduction is documented in `tests/rendering/README.md`.

| Check | Recorded result |
| --- | --- |
| No-autofit note | Full text height 148.06 px for an 81.0469 px anchor; 3,082 ink pixels below the former clipping edge. |
| Superscript | `th` rendered with Superscript baseline at 9.75 px. |
| Opt-in shrinking | Measured text height 81.14 px, within the 0.1 px fitting tolerance; no ink below row 82. |
| Bottom anchor | Text overflow began 67.0131 px above the anchor top. |
| Matched computed style | Coronavirus title resolved to Articulate Extrabold, 24 points, shrink mode. |
| Explicit no wrap | WPF text blocks used NoWrap. |

The last three layout modes are tested as controlled in-memory variants where appropriate. Exact line-spacing rules, nested bullet indentation, table layout, horizontal no-wrap overflow fitting, custom geometry, and complex effects remain incomplete. No claim of native rendering parity is made.

## Call Center layer comparison

A subsequent comparison with the native Call Center project identified two concrete differences on Main Menu's Scenario 2 layer. The source layer `e2f7db14-5c78-4db4-896a-b9ac7fd3314f` explicitly hides inherited base objects. Ignoring that flag drew both base and layer headings. The source PLAY button `cb42af6a-9ffd-422d-8700-073f57c6a68e` has an empty outer appearance and a Normal-state `defG` reference to `b5654d8c-b9a2-4f91-80c6-2c6aa4a29de0`. That referenced child supplies the blue pill and white PLAY text.

`StoryLayer.HideBaseObjects` and `StoryObject.StateVisuals` now represent those source facts. The renderer applies the layer flag, renders the explicit selected initial state's local-coordinate visuals, keeps them read-only, and preloads their images. It does not guess a state from ordering or substitute Normal for an explicit Hidden/other initial state. A missing `defG` or unknown state produces no invented visual. Directly authored text remains editable when there is no state override.

The actual button's computed-text cache says COMING SOON, so the exact-content guard rejects that cache. Authored PLAY is rendered instead, using its source size and inherited button font/color. The resolved fallback font is Open Sans; native font parity for that button remains uncalibrated.

The app build passed with zero warnings/errors. Synthetic state/reference fixtures and the actual Call Center source checks passed; `tests/layer-state-rendering/README.md` documents reproduction. Separate desktop checks and visual review confirmed a single instruction heading, the Scenario 2 title, all three icons, and a visible blue PLAY pill. Rendering/state model reads left the source hash unchanged.

Stateful object resizing still needs coordinated outer/state geometry handling and is not certified by this rendering comparison. State authoring, complex inheritance, transitions, and playback remain incomplete.
