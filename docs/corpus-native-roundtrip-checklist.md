# Native Storyline round-trip gate

Status at the initial corpus inspection: **pending**. The independent reader/writer checks establish stored package preservation, not native compatibility or visual/behavioral equivalence.

Use separate generated copies. Keep the original course and every native-save result at different paths.

| Gate | Evidence required | Current status |
| --- | --- | --- |
| No-change copy | Storyline opens the copy without a repair/corruption message; expected scenes and slides are present. | Pending |
| Styled text edit | The edited wording appears in the intended object. Surrounding styles, paragraph breaks, alignment, and nearby content remain acceptable. | Pending |
| Source retention | A native save to another new file retains the edited wording, and the standalone editor can reopen that native save. | Pending |
| Layers and states | Representative feedback layers, button states, and visibility changes work in native preview. | Pending |
| Variables and triggers | Representative branches, score changes, and trigger order behave as expected. | Pending |
| Quizzes | Correct/incorrect feedback, attempts, result slides, and score reporting remain consistent in native preview. | Pending |
| Media and inherited content | Images/audio/video, masters/layouts, and text inherited from layouts are present. | Pending |
| Publishing | Native output publishes and starts successfully. This does not prove that an independent publisher exists. | Pending |

Suggested representative files from this corpus:

- `M1\Module 1 - CA.story`: a complete 37-slide course with the instructor's real content.
- `M1\Sample Quiz Module 1.story`: a 14-slide assessment.
- `Graphics\Games\multiplechoice.story`: a compact eight-slide interaction.
- `Graphics\Games\SL360-JEOPARDY.story`: a 22-slide game, useful for variables and navigation.
- `M5\Sample Quiz Module 5.story`: includes direct plain-string labels alongside escaped rich-text documents.

When the current Storyline build upgrades an older project, a native save can legitimately alter many parts. Record the source AppVersion, native installed build, dialogs encountered, and exact test actions. Compare behavior and supported semantics; do not treat an upgrade's extra serialization changes as proof of independent-writer corruption.

The three OLE compound files in the inventory are separate legacy-format work. Version 0.1 should reject them clearly rather than claim to convert them. Native Storyline 360 also has its own version restrictions, so the source editor version and the current app's opening policy must be recorded separately.
