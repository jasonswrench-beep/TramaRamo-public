# StoryCanvas 0.2 desktop checks

Windows checks completed on November 21, 2026. The Release build in `src/StoryCanvas.App/bin/Next2` completed with zero warnings and zero errors. The final 0.2.0 desktop publish also succeeded, including the one-line source change that clears the validation banner after discarding drafts. Published assembly hashes are recorded in the JSON report.

The component harness loads the built app assemblies and real XAML resources, creates unshown editor windows, arranges their controls, pumps the WPF dispatcher, and renders the real stage canvas. It does not automate other applications or modify the original projects. The final harness exited successfully.

| Check | Result |
| --- | --- |
| Actual APA EMF asset `story/media/R5ZjlR4OvNfJ.emf` | Decoded to a frozen 4096 x 2430 WPF bitmap |
| APA PNG asset `story/media/R5vnt5zCcdWG.png` | Decoded to a frozen 287 x 332 bitmap |
| Simultaneous text, geometry, and slide-name drafts | All detected |
| Apply geometry alone | Other drafts retained |
| Apply text alone | Name draft retained |
| Apply name | Drafts cleared; project marked dirty |
| Invalid width of zero | Rejected; geometry and name drafts retained |
| Discard drafts | Draft flags cleared; previously applied edits retained |
| Corona search for `stigma` | One matching slide out of 105 |
| Filtered selection | Slide 11, `Separating Stigma From Fact`, rendered with ten stage children |
| Selected tree container | Preserved during navigation |
| Question-bank label | `1 question bank` |
| APA `slide42.xml` | Screen-capture slide rendered; three inherited objects and four local objects |
| APA `slide40.xml` | Vector-art composition rendered with 79 objects |

Slide, layer, object, and text-run selection changes now run after the originating input event. Plain slide navigation retains the tree's selected container instead of clearing the tree inside the selection event. This addresses the earlier unresponsive filtered-navigation path.

The parent agent's native Windows review also confirmed that the Corona opening layout displayed, searching for `stigma` returned one result, and selecting it reached slide 11 with a responsive editor. Entering an invalid X value produced a persistent readable error and retained the draft; discarding restored X to 49.5 and restored the clean source state.

Four internal component captures were created in `work/storycanvas-v02`: `corona-opening.png` and `corona-stigma.png` at 720 x 540; `apa-slide42.png` and `apa-slide40.png` at 720 x 405. Visual inspection confirmed actual embedded images, paragraph text, inherited content, shapes, and the APA screen capture.

Rendering remains approximate. Font metrics and automatic text fitting are incomplete, and long APA note text can clip within its native object bounds. The checks cover StoryCanvas, not native Storyline acceptance of edited files. Native reopening remains unverified. Interaction playback, trigger editing, independent publishing, and exact native rendering are not implemented. The component harness does not drive the modal save/open/close confirmation dialogs.

Machine-readable evidence is in `desktop-v02-check-results.json`.

The final native Windows review also opened the APA project with seven scenes and 195 slides. Searching for `Page Number Page 1 of 1` returned one result; selecting it reached slide 66 (`story/slides/slide42.xml`) with four authored objects and a visible embedded Word capture background. The editor remained responsive after navigation.
