# Rendering format findings

Read-only inspection of four local ZIP/XML projects, compared with `StoryProject.cs`, `Models.cs`, and `MainWindow.xaml.cs` from the first StoryCanvas build. Findings describe stored authoring data, not a complete specification or native-rendering certification. No source project was modified or native application relaunched during this inspection.

## Corpus and ordering

| Project | Canvas | Slide parts | Regular scenes | Question-bank slides |
| --- | --- | ---: | ---: | ---: |
| `{cmm125-2017}\M1\Module 1 - CA.story` | 720 × 405 | 37 | 1 | 0 |
| `{cmm125-2017}\M1\Sample Quiz Module 1.story` | 900 × 675 | 14 | 1 | 11 across two banks |
| `{articulate-projects}\Understanding the 7th Edition of APA Style.story` | 720 × 405 | 195 | 7 | 0 |
| `{articulate-projects}\Coronavirus Presentation - backup.story` | 720 × 540 | 105 | 14 | 0 |

The existing reader correctly uses `/story/sceneLst/scene/sldIdLst/sldId` text as relationship IDs into `story/_rels/story.xml.rels`; filenames are not the presentation order. Retain that behavior. Coronavirus scene order begins Introduction (1 slide), What is COVID-19? (15), How It’s Spread (9), Symptoms, Diagnosis, and Treatment (6), Prevention (3), then nine further scenes. APA scene slide counts in document order are 65, 18, 16, 22, 17, 15, 42.

The quiz has three regular slides in `Penalty Shootout`, ten slides in its unnamed default bank, and one in bank `templates`. These additional `<scene>` elements are under the quiz manager rather than root `sceneLst`. The current catch-all labels all eleven as Unassigned slides, losing their bank names and ordering context. Parse bank ownership separately while preserving regular scene order.

The project canvas is `/story/propLst/prop/sz`. Some projects contain other `sz` values, including quiz old-size metadata. Prefer the known project-size property over an arbitrary first descendant with positive dimensions.

## 1. Resolve layout, placeholder, font, and paragraph inheritance

This is the largest general text gap. Module 1 has 44 rich-text objects / 102 blocks; APA 239 / 412; Coronavirus 330 / 471. Coronavirus rich spans have no explicit FontFamily values in the sampled slide parts. Defaulting every absent span style to Arial 20 discards most of that project's typography.

Exact Coronavirus title chain:

1. `story/slides/slide.xml` root has `layoutG="0fa65c67-2d3a-4914-9757-27d011666dc8"`.
2. This matches `story/slideLayouts/slideLayout14.xml` **`@internalG`**, whose ordinary `@g` is `1f13b367-fa11-4545-af08-546db9828a6a`. Index layouts by internalG and support g as a fallback; do not assume the IDs are interchangeable.
3. Slide `shapeLst/textBox[@name='&Title']/ph/@g` is `cf1e1522-2725-4f36-907f-958f6e6b0d25`. Its rich text is simply `<Block><Span Text="COVID-19: What You Need to Know" /></Block>` with no styles.
4. The matching layout object is `shapeLst/ph[@g='cf1e1522-2725-4f36-907f-958f6e6b0d25']`. Its escaped `/text` document has `/Document/Content/Block/Style` with `Justification="Center"`, `LineSpacingRule="AtLeast"`, `LineSpacing="96"`. Its `Block/Span/Style` has `FontFamily="+major"`, `FontSize="60"`, `ForegroundColor="dk1,00"`.
5. `story/slideMasters/_rels/slideMaster4.xml.rels` owns layout14 via a `Type="slideLayout"` relationship. The slide's own relationships contain media, not a direct layout relationship.
6. `story/slideMasters/slideMaster4.xml/fonts` has `major="Articulate Extrabold"`, `minor="Articulate"`. Its `clrLst/dk1/srgbClr/@val` is `000000`.
7. Master4 title placeholder uses +major 44 with left alignment. Layout14's 60/center override must take precedence.

Smallest supported fallback is a per-attribute cascade: local Span Style → exact layout placeholder Span Style → matching master placeholder Span Style → explicit object/default-style values → conservative app fallback. Block attributes need the same cascade. Match the slide object's child `ph/@g` to the layout shape object's `@g`; use child `ph/@type` to select the master placeholder when GUID identity is unavailable. Resolve +major/+minor using the owning master fonts. Missing style attributes mean inheritance, not an explicit false/zero.

An important irregularity: the first Coronavirus body text has child `ph/@g="0b9b6977-4410-48fa-bfcf-a8621d31678b"` and `type="content"`. That GUID is absent from selected layout14, but exists as a placeholder object in layoutd. Its rich text is also unstyled and its defaults have `font=""`, `sz="0"`; `resize` records `fontNm="Articulate (Body)"`, `fontSz="11"`. Do not apply the selected layout's subtitle style to this content object. Exact cross-layout fallback and content/body type aliases may be needed for imported/reassigned objects; the correct complete fallback is not established by this sample.

**Scaling needs native comparison:** layout14/master4 objects have `sldSz=960×720`, but slide objects/project use 720×540. Layout title loc `(72,40.85218,888,291.5189)` becomes slide loc `(54,30.6391354,666,214)`; the first three values show the 0.75 ratio, while the bottom was adjusted. It is an inference that inherited font60/line96 should become45/72 in slide coordinates. Normalize inherited geometry/typography using the style owner's source size and verify against the reference image before treating that as a proven font rule.

Preserve paragraph boundaries, alignment, spacing, margins, bullets, foregrounds, underline, strikeout and links. The current renderer concatenates Span runs in one TextBlock, so paragraph structure is lost whenever it is not repeated in run Text. Module1 slide4 has five Block nodes with LeadingMargin20.25, AtLeast line36 and SpacingBefore5.624999; quiz slide.xml has nine centered Blocks; APA slide2 has five Blocks and mixed inline styles. Avoid adding a second newline when the preceding run already ends in CR/LF. `ForegroundColor` supports theme references such as `lt1,00`, `dk2,00`, `accent6,0a` and explicit values such as `#3E73A5`; do not send the raw token to a WPF brush parser.

Coronavirus first-slide body Span Text values end with escaped CRLF while the `<plain>` mirror uses LF. The current direct `IndexOf` in TryPlainReplacement can mark that object read-only even though its textual contents agree after line-ending normalization. A safe matching improvement needs a map back to original plain-string offsets; merely normalizing then applying the resulting indices to the original string could patch the wrong characters.

## 2. Resolve image-backed object kinds and posters

The asset checksum map works beyond `pic`/`shape`. APA contains **130 `backPic` capture background objects** and 129 `recMouse` objects. The first reader restricts assetG resolution to pic or shape, losing most screen-capture images.

Concrete APA example: `story/slides/slide42.xml/shapeLst/backPic`, `assetG="1b91d9c7-3e16-4add-bfc3-98cb36644015"`, loc `(1,0,719,405)`. The story media entry is JPEG with `md5Checksum/stream=f836cbb03e9ffa7c64ba6ec7e9583c5c`. Its following `actSubFrm` uses the same ID as `thumbG`; that is an available poster image even without video playback. Resolve an image-valued assetG for any supported image-backed kind, then explicit thumbG for video/capture posters.

Module1's entire Intro slide is a video, loc `(0,0,720,405)`, with `thumbG="c21c123b-b2bc-43ac-871f-7de7c5f650fa"`. This ID exists in story media as a JPEG with `source="Pasted Image (720x405)"`, but has `bytes="0"` and **no checksum**. Therefore checksum matching alone does not resolve that poster; a missing image should stay an explicit unsupported-media placeholder rather than an unrelated guess.

Module1 `story/slides/slide15.xml` web object uses `<embedRefThumb>R63bdbeffce4f40cf</embedRefThumb>` as an element value. The current relationship search scans attributes only and misses that image relationship. Resolve known image relationship elements as well as attributes.

Root story media and theme media were mirrored in the three inspected Module1/APA/Coronavirus projects; no theme-only media entries were found in those samples. This is an observation about these files, not a universal guarantee.

## 3. Fix signed bounds and group references before transforms

Quiz slide.xml picture `g="2345994f-46b0-4d44-8f79-d872cc99fcde"` has `loc l="491" r="361" t="401" b="579"`. That is a 130-pixel-wide reversed horizontal bound, not a 1-pixel object. The current `Math.Max(1,r-l)` collapses it. Normalize left/top using min, width/height using absolute differences, and preserve flip flags separately so saving retains the authored direction.

Groups use GUID references, not nested object definitions. Quiz slide.xml group `df06c13b-f299-4416-8fb4-48fa92042149` has `childLst/g` values for three images. Those images remain siblings under shapeLst with `@parentG` equal to the group GUID. The current Add(group) recursively treats `<g>` references as objects and invents default150×50 shapes, then later emits real sibling children independently. APA has the same arrangement (e.g. slide40 group `6cd3a033-f797-410a-9c9d-ce7a0705c228` with13 sibling children).

Build a per-owner GUID index; resolve group child references and parentG; emit each real object once. Respect child-local zOrder inside the group's top-level stacking position. Sorting every sibling globally by zOrder interleaves grouped and ungrouped content incorrectly. In the inspected examples child loc values already appear to be in slide coordinates; do not blindly add group loc again. No full nontrivial rotation/scale transform model was established in this bounded inspection.

## 4. Paint actual backgrounds, fills, lines, and shapes

The first renderer uses white stage background, generic tinted rectangles, and uniform foreground ink. Stored colors and geometry are already sufficient for a material improvement:

| Example | Stored path/value | Effect |
| --- | --- | --- |
| Module1 slide19 | `sld/bg/solidFill/clr/srgbClr@val=37093F` | Purple slide background |
| Module1 slide3 shape | `bG/solidFill/clr/srgbClr@val=370B40` and foreClr/lt1 | Purple button/shape with light text |
| APA slide.xml shape | `bG/solidFill/clr/srgbClr@val=339DB3`, `noLine` | Teal fill without an outline |
| Quiz slide.xml background | `bg/solidFill/clr/schemeClr@val=custom1` | Resolve owning-master palette, not a default color |
| Quiz shape outline | `solidLine/clr/srgbClr@val=000000`, `alpha@val=64999`, `lineStyle@w=1` | Color, opacity, and width |
| Coronavirus slide8 | `bg/solidFill/clr` empty with qsG style reference | Empty clr is not opaque black; inherit/resolve style |

Interpret `noFill`/`noLine` explicitly; preserve transparency, line width and opacity. Resolve theme palette entries from owning master `clrLst`; support shade/tint/alpha modifiers. Empty style child elements and sentinel numeric values should not become visible black fills or extreme geometry. Implement common kind geometries (`rect`, `roundRect`, `oval`, buttons/arrows) before considering full custom-path support. Shape fill must render behind its own text, rather than text replacing the shape visual.

Inherited background/layout art must respect the relevant visibility flags and object ownership. A slide `showMasterSp=false` is not enough evidence to discard every style or all non-placeholder layout art: title inheritance remains required in the first Coronavirus slide despite that flag.

## 5. Table data is nested, not a normal text child

APA slide23 contains one outer table object named Table3. Cell rich documents are stored as attributes at `table/table/rows/tableRow/cells/tableCell/@text`, with per-column widths and per-row heights. Current direct-child `<text>` parsing cannot read or render cell content. Keep this read-only/preserved until a table-specific renderer and editing path exists.

## Suggested validation targets

1. Coronavirus Intro: title font/alignment and three body paragraphs with inherited style; absence of phantom layout text.
2. APA slide42: actual capture background, poster image, and opacity; no blank generic full-stage rectangle.
3. Module1 slide19: purple background and theme text contrast; Module1 slide4: paragraph spacing/list structure.
4. Quiz slide.xml: horizontally flipped image keeps width130, no synthetic `g` objects, group stacking stays coherent, and question-bank grouping is retained.
5. Existing raw-preserving SaveCopy checks: no-op hash identity, intended XML-only edits, all untouched package records byte-preserved. These renderer findings do not certify native Storyline reopen or interaction execution.

## Native startup status

The known process exit `-532462766` corresponds to generic CLR exception status `0xE0434352`; the code alone does not identify the exception. A bounded query of Application/.NET Runtime events from the previous seven days was denied by Windows (`Attempted to perform an unauthorized operation`). No elevated retry or new native launch was attempted. Therefore this inspection found no native startup stack trace or verified cause.
