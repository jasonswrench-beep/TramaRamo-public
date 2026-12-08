# StoryCanvas 0.3 desktop component checks

Ran on 2026-11-21. 25 checks passed; 0 failed. The harness arranges the actual desktop app's client area at 1280 × 800 using its real XAML resources. It invokes its real selection and editor handlers in-process. It does not automate Windows or the vendor app. Original source hashes are checked.

| Check | Result |
| --- | --- |
| Assessment source loads as 22 slides and four authored layers | Passed |
| Opening presents the course map with scene cards | Passed |
| Selecting a map card retains Story View and updates selected slide | Passed |
| Open-slide tab enters the editor with left thumbnails and right layers | Passed |
| Map double-click event enters Slide View after the normal Click event | Passed |
| Visible layer list selects the actual authored layer | Passed |
| Timeline, States, and Notes are functional shared bottom tabs | Passed |
| Return to course map preserves the selected slide | Passed |
| Switching view tabs retains unapplied editor drafts | Passed |
| Simultaneous text, geometry, and name drafts retain independent Apply actions | Passed |
| Invalid geometry is rejected and retained, then Discard clears the error | Passed |
| Component checks leave the opened source bytes unchanged | Passed |
| APA course map represents seven scenes and 195 slides | Passed |
| Course-map zoom and Fit width retain a scrollable multi-scene map | Passed |
| Scene selector changes the slide thumbnail strip and selected slide | Passed |
| Search filters the course map and supports filtered slide navigation | Passed |
| APA source bytes remain unchanged | Passed |
| Scene jump variants retain scene identity without guessing an entry slide | Passed |
| Resolved scene routes end at the scene header rather than its first slide | Passed |
| Unknown scene targets remain unresolved without an invented map edge | Passed |
| Call Center course map exposes all 19 scenes and 46 slide cards | Passed |
| Call Center Main Menu opens from its map card with three authored layers | Passed |
| Call Center Scenario 2 layer selects and renders its own authored objects | Passed |
| Call Center Scenario 2 hides the base objects and displays its heading once | Passed |
| Call Center PLAY button renders its selected blue pill state inside the owning frame | Passed |

Internal captures in `work/storycanvas-v03` show the actual course map and slide editor, including an assessment layer slide, the seven-scene APA map, the filtered APA screen-capture slide, and a synthetic two-scene route example. When the local Call Center copy is present, checks also cover its 19 scenes, 46 slides, Main Menu, and Scenario 2 layer. The fixture deliberately gives the target scene different first-stored and primary-reference slides. Scene links must end at its header, and unknown scene identities must remain unresolved. Captures are development evidence and are not bundled as deliverables.

The component checks do not cover native mouse double-click, modal Apply/Discard/Cancel dialogs, file pickers, physical monitor DPI, native save/open, or acceptance by Storyline. Stored thumbnails remain original references; stage rendering is approximate. Machine-readable details and exact control bounds are in `desktop-v03-check-results.json`.
