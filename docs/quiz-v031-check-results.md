# Quiz rendering checks for 0.3.1

Ran 2026-11-21. **38 checks passed; 0 failed.**

The M5 source was inspected through independent ZIP/XML inventory and the actual WPF renderer. 35 base-slide/layer owners, 26 authored image objects (including 3 video posters), 40 choice controls, and 10 logical interaction containers were checked. Original bytes were hashed before and after inspection.

| Check | Result |
| --- | --- |
| Independent source inventory matches 13 slides, authored scene order, and every layer | Passed |
| Slide 01 base: images, choice labels, glyphs and stage | Passed |
| Slide 02 base: images, choice labels, glyphs and stage | Passed |
| Slide 03 base: images, choice labels, glyphs and stage | Passed |
| Slide 03 / Correct: images, choice labels, glyphs and stage | Passed |
| Slide 03 / Incorrect: images, choice labels, glyphs and stage | Passed |
| Slide 04 base: images, choice labels, glyphs and stage | Passed |
| Slide 04 / Correct: images, choice labels, glyphs and stage | Passed |
| Slide 04 / Incorrect: images, choice labels, glyphs and stage | Passed |
| Slide 05 base: images, choice labels, glyphs and stage | Passed |
| Slide 05 / Correct: images, choice labels, glyphs and stage | Passed |
| Slide 05 / Incorrect: images, choice labels, glyphs and stage | Passed |
| Slide 06 base: images, choice labels, glyphs and stage | Passed |
| Slide 06 / Correct: images, choice labels, glyphs and stage | Passed |
| Slide 06 / Incorrect: images, choice labels, glyphs and stage | Passed |
| Slide 07 base: images, choice labels, glyphs and stage | Passed |
| Slide 07 / Correct: images, choice labels, glyphs and stage | Passed |
| Slide 07 / Incorrect: images, choice labels, glyphs and stage | Passed |
| Slide 08 base: images, choice labels, glyphs and stage | Passed |
| Slide 08 / Correct: images, choice labels, glyphs and stage | Passed |
| Slide 08 / Incorrect: images, choice labels, glyphs and stage | Passed |
| Slide 09 base: images, choice labels, glyphs and stage | Passed |
| Slide 09 / Correct: images, choice labels, glyphs and stage | Passed |
| Slide 09 / Incorrect: images, choice labels, glyphs and stage | Passed |
| Slide 10 base: images, choice labels, glyphs and stage | Passed |
| Slide 10 / Correct: images, choice labels, glyphs and stage | Passed |
| Slide 10 / Incorrect: images, choice labels, glyphs and stage | Passed |
| Slide 11 base: images, choice labels, glyphs and stage | Passed |
| Slide 11 / Correct: images, choice labels, glyphs and stage | Passed |
| Slide 11 / Incorrect: images, choice labels, glyphs and stage | Passed |
| Slide 12 base: images, choice labels, glyphs and stage | Passed |
| Slide 12 / Correct: images, choice labels, glyphs and stage | Passed |
| Slide 12 / Incorrect: images, choice labels, glyphs and stage | Passed |
| Slide 13 base: images, choice labels, glyphs and stage | Passed |
| Slide 13 / Success: images, choice labels, glyphs and stage | Passed |
| Slide 13 / Failure: images, choice labels, glyphs and stage | Passed |
| All base slides have nonempty 720 by 540 stage captures | Passed |
| Inspection and rendering preserve the original project bytes and clean edit state | Passed |

All 13 base slides have full-resolution internal stage captures; authored layers are also captured. `work/storycanvas-v031/m5-contact-sheet.png` collects base slides for visual review. Captures are development evidence and are not bundled in the download.

Resource names are independently decoded from base 62 and compared to declared media GUID fields and relationship targets. Returned asset bytes are hashed against the exact ZIP member. Bitmap decoding, rendered image pixels, radio labels and glyphs, source initial selection, and omission of logical-container rectangles are checked. These are presence and integrity checks, not a claim of native visual equivalence, scoring, interaction playback, or complete state support. Machine-readable owner/asset details are in the JSON report.
