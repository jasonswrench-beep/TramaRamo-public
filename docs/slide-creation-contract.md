# Blank-slide and new-scene creation

The 0.14 course authoring branch continues the tested 0.13 organization branch. It adds independent blank-slide source factories and scene creation with a new first slide. The primary revision-20 clipboard source remains unchanged and unavailable to download; it is not integrated here.

## Supported source graph

`GetBlankSlideLayouts()` lists existing content layouts with an empty shape list, no authored triggers/layers, a unique nonzero internal layout identity, and one proven content-master owner. Ownership follows the project's internal theme relationship, the theme's `mstrIdLst` references and slide-master relationships, then the master's explicit slide-layout relationships. Root-level slide-master declarations are not assumed. Names and master names are display labels; eligibility does not depend on a layout being named “Blank.” Duplicate aliases, duplicate relationship IDs, multiple parent masters, external ownership, feedback-only layouts and nonempty artwork/actions cannot be chosen silently.

All 32 supported projects were inventoried. Thirty have eligible layouts and completed insertion/save/reopen/content/Undo samples. `e-learning-battleship-game.story` and `scoreboard-results-template.story` have no mapped empty content layout and reject without mutations. Creating/importing a new layout is separate work.

`StoryBlankSlideOptions` contains `Name`, `LayoutId` and `Index`; -1 appends, otherwise the index is zero-based. An empty layout ID chooses the first eligible layout in deterministic display order. A supplied ID must resolve in the current project. Names are trimmed, XML-validated, nonempty and limited to 255 characters without controls. Scene model ownership is private to the open project; stale same-project models resolve by current identity, while foreign, removed, bank and synthetic unassigned models reject. Nonstandard scene-entry metadata is not guessed.

## Actual package changes

`CreateBlankSlide(scene, options)` creates one independent slide part and inserts one source slide reference into the selected regular scene. `CreateScene(name, options)` creates an independent scene and its new blank first slide together. No source slide, artwork, interaction, thumbnail, layout or media payload is duplicated.

Both create collision-checked slide/scene/version/timeline identities, a safe GUID-based part name and an internal relationship ID. The original `story/story.xml`, its relationship part and `[Content_Types].xml` receive lexical additions using their existing encoding/BOM; the new slide is UTF-8 XML with an explicit `application/slide+xml` override. Existing relationship IDs, unknown XML, package members and original user courses are retained. The content-type catalog and root package links must describe the existing package without ambiguous defaults, missing internal targets or dangling declarations before insertion is accepted.

The slide uses the chosen existing layout identity, an explicit opaque white background, no master decorations, a fresh five-second timeline and an empty editable object list. It has no authored objects, layers, media bindings or navigation triggers. Automatic Next/Previous controls are disabled rather than introducing unimplemented routes. The editor's course navigation still reaches the slide. Object creation/text editing work immediately. Existing thumbnails, summary metadata and private use-count caches are not regenerated; version 0.15 corrects native-required appearance/slide/navigation metadata and verifies one generated Storyline 360 save/reopen workflow. See native-storyline360-v015-results.json.

Each successful factory operation is one authoring/history action. New-scene Undo removes both the scene and slide. Redo retains generated identities. Full Undo can restore every original archive byte. Invalid options, unsupported targets/catalogs and outer transaction failures preserve source, saved-state dirtiness and Redo without leaking parts or references. New object edits have their own Undo steps.

## Editor workflows

**New slide** opens an actual insertion dialog with destination scene, slide name, existing empty layout and position choices. Before/after-current choices appear only while the current slide belongs to the selected scene; empty destinations offer append. **New scene** asks for scene/slide names and an existing empty layout, then creates both as one action.

Invalid fields remain visible for correction. Cancel makes no change. Repeated acceptance cannot create duplicates. Unsupported projects show an explanation and disable acceptance. Busy/drag/marquee guards and draft resolution apply at the editor boundary. A successful insertion refreshes source counts/navigation, selects the added slide, opens Slide View/Properties and enables text/shape creation. Fields have explicit accessible names, and the toolbar fits the editor's minimum width.

The dedicated checks cover 15 focused Core scenarios, all 32 projects and nine WPF component scenarios. Component checks use actual routed controls, source/history/save/reopen and arranged-client captures; they do not certify native pointer/key input, Storyline acceptance, independent playback, new-project creation or publishing.
