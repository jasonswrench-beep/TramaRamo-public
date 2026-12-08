# StoryCanvas 0.2 expanded project checks

Scanned only `{articulate-projects}` and `{cmm125}`: 34 files, 30 previously tested hashes, 4 new unique projects. Inputs were read-only; generated copies were removed after checking.

The four new projects received deeper independent XML/model/media checks: **344 slides, 96 layers, 1,563 media members and 32 sampled multiline edits**. Every regular scene and question bank retains its source slide order. The scene counts below show regular scenes; the JSON also records empty default question banks. Base/layer text discovery is compared separately from the larger stored text inventory, which also includes state variants.

The final **0.2 regular regression passed all 34 sources: 31 ZIP projects and three explicitly rejected legacy OLE projects**, with 31 text round trips, six malformed fixture rejections and the CP437/multiline plain-label regression. All 34 original SHA-256 values remained unchanged and matched discovery. See `corpus-v02-check-results.json` for this broader regression; it does not give every older project the deeper four-project coverage. The checker build completed with zero warnings or errors. After the full suites, only a focused EMF bytes probe checked the later image-extension change; the full suites were not repeated.

| New project | Declared version | Slides / scenes | Layers | Matched media | Multiline edits | Result |
| --- | --- | ---: | ---: | ---: | ---: | --- |
| Coronavirus Presentation - backup.story | 3.17.27621.0 | 105 / 14 | 88 | 578 | 9 | passed |
| T&D Skill Assessment - SL2 Backup.story | 2.4.1501.717 | 22 / 1 | 4 | 25 | 7 | passed |
| T&D Skill Assessment.story | 3.17.27621.0 | 22 / 1 | 4 | 46 | 7 | passed |
| Understanding the 7th Edition of APA Style.story | 3.9.21069.0 | 195 / 7 | 0 | 914 | 9 | passed |

## Coronavirus Presentation - backup.story

Source: `{articulate-projects}\Coronavirus Presentation - backup.story`. 127,984,596 bytes. SHA-256 `BB58D94D9972ADED8DD0304DC43E473440EE13BE45184312ACB3AC69E7F6B1B2`. Original unchanged: **True**.

- Coronavirus opening title inherits its 45-point font size and centered layout alignment
- Independent XML scene/slide/layer/object/text counts and identities agree
- All media within the documented 64 MB read limit accessed and hash-matched
- No-change copy byte-identical
- 9 sampled multiline run edits reopened, with unrelated decoded/raw ZIP data preserved
- Multiple-edit undo restored every source byte; redo restored edited members

Text sample kinds: textBox, rect, snipSameSideCorner, feedbackTextBox. Plain labels checked: 44; read-only rich text objects: 0. Resolved image references: 21; unresolved: 0; picture objects with no exposed image asset: 0.

Stored features requiring visual/playback verification: 88 layers, 348 state nodes, 340 triggers, 1269 animation-related XML nodes, 36 master/layout parts. Media types: .mp3 (166), .jpg (398), .png (12), .gif (2). Declared features: Directwrite, ModernButtonStyle, PlaceholderParagraphFormatting, CustomShapeName.

## T&D Skill Assessment - SL2 Backup.story

Source: `{articulate-projects}\T&D Skill Assessment - SL2 Backup.story`. 1,470,205 bytes. SHA-256 `262D9A87911E7DDCF647A3FC6DC977283BAAA48666E354FF7648C3A70C23A8A2`. Original unchanged: **True**.

- Independent XML scene/slide/layer/object/text counts and identities agree
- All media within the documented 64 MB read limit accessed and hash-matched
- No-change copy byte-identical
- 7 sampled multiline run edits reopened, with unrelated decoded/raw ZIP data preserved
- Multiple-edit undo restored every source byte; redo restored edited members

Text sample kinds: textBox. Plain labels checked: 0; read-only rich text objects: 0. Resolved image references: 0; unresolved: 0; picture objects with no exposed image asset: 1.

Known image discovery gap: `story/slides/slide16.xml#6ec37421-ad54-4d73-8e8c-b406ae01a122 (Picture)`.

That picture references `T&DCover.jpg` asset `b4dba989-b62f-4909-94a7-38f8c1270a3b`; the old metadata has no checksum. Its ZIP media bytes are accessible, but its canvas image is not safely mapped. The newer T&D copy resolves its cover image.

Stored features requiring visual/playback verification: 4 layers, 400 state nodes, 53 triggers, 530 animation-related XML nodes, 13 master/layout parts. Media types: .jpg (25). Declared features: .

## T&D Skill Assessment.story

Source: `{articulate-projects}\T&D Skill Assessment.story`. 3,391,570 bytes. SHA-256 `72808ADF04EAC08CC7EF953767C58D18873B6BCA5600A9EE23E3F73FA80CA477`. Original unchanged: **True**.

- Independent XML scene/slide/layer/object/text counts and identities agree
- All media within the documented 64 MB read limit accessed and hash-matched
- No-change copy byte-identical
- 7 sampled multiline run edits reopened, with unrelated decoded/raw ZIP data preserved
- Multiple-edit undo restored every source byte; redo restored edited members

Text sample kinds: textBox. Plain labels checked: 0; read-only rich text objects: 0. Resolved image references: 1; unresolved: 0; picture objects with no exposed image asset: 0.

Stored features requiring visual/playback verification: 4 layers, 400 state nodes, 53 triggers, 530 animation-related XML nodes, 13 master/layout parts. Media types: .jpg (46). Declared features: .

## Understanding the 7th Edition of APA Style.story

Source: `{articulate-projects}\Understanding the 7th Edition of APA Style.story`. 149,961,162 bytes. SHA-256 `55128FD344665915753FF38BB23CFE9BAD19DF4DD4562AD0184549BB6D75DDAC`. Original unchanged: **True**.

- Independent XML scene/slide/layer/object/text counts and identities agree
- All media within the documented 64 MB read limit accessed and hash-matched
- No-change copy byte-identical
- 9 sampled multiline run edits reopened, with unrelated decoded/raw ZIP data preserved
- Multiple-edit undo restored every source byte; redo restored edited members

Text sample kinds: textBox, oval, rect, roundRectCallout, roundRect. Plain labels checked: 0; read-only rich text objects: 0. Image references: 167 resolved during the full suite, plus one EMF resolved by the focused post-change probe; zero remain unresolved in this sample. Picture objects with no exposed image asset: 0.

Focused post-change asset check: `asset:287767d5-b86d-40f3-bb1e-e1c617f7fc4d` passed.

This is `Picture 1.emf`, 48,704 bytes, used by slide40 picture `08e0f0e7-326f-428e-8d72-8a993302124c`. Its bytes now resolve and match the source-declared MD5 `d7a00bcc2362aa3ca9065b4eb1403eac`; the original source hash stayed unchanged. **The desktop component harness subsequently decoded the actual EMF to a frozen WPF bitmap; see desktop-v02-check-results.md.** The separate `expanded-project-asset-probe.json` records that narrow check and its newer Core hash. APA also contains 130 screen-capture `backPic` objects, 130 `actSubFrm` objects, 129 `recMouse` objects and one nested table. Accessing their stored media does not verify capture playback, cursor animation or table rendering/editing.

Stored features requiring visual/playback verification: 0 layers, 0 state nodes, 585 triggers, 949 animation-related XML nodes, 35 master/layout parts. Media types: .png (51), .mp3 (66), .jpg (659), .emf (1), .mpeg (130), .bin (7). Declared features: Tables, Directwrite, ModernButtonStyle, PlaceholderParagraphFormatting, CustomShapeName.

These checks establish independent package/model agreement and sampled edit preservation. **Native Storyline reopening, visual fidelity, animation, interaction playback, quiz scoring and LMS publishing remain unverified.** Stored states, layers, masters/layouts and audio/video can exceed the current approximate canvas renderer. See the JSON report for per-project source structure, text forms and exact edited object/run identities.

## Targeted rendering regressions

- Module 1 - CA.story: passed. Owning-master +major resolves to Impact; title remains right-aligned; source unchanged=True
- Sample Quiz Module 1.story: passed. Mirrored picture retains width130/FlipX; no phantom group GUIDs; two question banks retain10/1 slides; source unchanged=True
