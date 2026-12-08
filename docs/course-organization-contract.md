# Scene and slide organization contract

This branch adds source-backed organization of existing regular scenes and slides. It is based on the local tested 0.12 source. The primary saved artifact is revision 20 and includes later clipboard source work. That revision could not be downloaded during this session because both supported transfer routes returned DNS failures. It is preserved unchanged. This branch must be reconciled with that source before replacing the primary artifact; it is not a claim that the later clipboard changes have been integrated or tested.

## Operations

`RenameScene(scene, name)` changes the existing name attribute. `ReorderScene(scene, index)` uses a zero-based regular scene index and leaves the explicit starting-scene identity unchanged. `SetStartingScene(scene)` changes the existing root `pG` field and requires a nonempty scene; an absent field is not invented.

`MoveSlide(slide, destinationScene, index = -1)` moves the source `sldId` reference to a zero-based destination index; -1 appends. It retains the relationship ID, slide identity, media, object/layer/state declarations, explicit triggers, relationship parts, content types and every other package member. Same-scene movement reorders existing references. Cross-scene movement seals source namespace bindings and expands empty target lists. The last slide of the starting scene cannot be moved until another starting scene is chosen. If the stored start field is missing or unresolved, the first source scene is also protected from being emptied. Scenes with nonzero/unmapped `primaryId` or nonstandard `sceneType` cannot participate in cross-scene movement; scene-entry semantics are not guessed.

`CreateSceneFromSlide(slide, name)` creates an independent scene with new scene/version GUIDs and the mapped native defaults (`primaryId` zero, `sceneType` scene, `collapse` false). The selected existing slide becomes its sole member. The original scene's unknown attributes/content stay attached to that original scene. This is exposed as **New scene from slide**, since it does not create a blank slide or duplicate course content.

`DeleteEmptyScene(scene)` removes a regular empty scene only. It retains all slide/media/package parts, rejects the explicit starting scene or last regular scene, and scans all remaining XML for references to the removed scene/version identities, including embedded text. Unmapped references block deletion and leave the source/history unchanged. Non-XML opaque data and native application acceptance remain separate limits.

## Ownership, preservation and history

Scene models carry open-project identity. Foreign sessions, removed identities, question banks and synthetic unassigned models reject. Stale same-project models are resolved against the current graph by owned identity. Regular scene/bank identities, source relationship IDs, slide-part membership and reference structure are checked before mutations. Duplicate IDs/relationships/membership, missing targets, external links, complex reference children/attributes and missing scene lists cannot silently alter ownership.

Scene reorder replaces exact source element slots with their original fragments, retaining inter-element whitespace/comments and unknown list metadata. All operations patch only `story/story.xml`; original encoding/BOM and surrounding lexical source are retained. Namespace declarations are data, not identity references. Each successful operation is one package/history action. No-op operations create no history. Validation failure preserves saved-state dirtiness and Redo. Outer `RunTransaction` failure rolls back changes and generated identities. Undo can restore every original archive byte; Redo retains the generated identities.

Models, scene/slide counts, navigation labels and inferred Next destinations refresh with the current order. Explicit triggers are preserved byte-for-byte and are not executed. Reordering/moving content can change navigation based on course order, as the dialog explains. Player/menu caches and native source-format acceptance are not certified by package/model checks.

## Editor

**Scenes / slides** opens a dialog adopting the selected scene/slide from Story View or Slide View. It exposes scene naming/order/start controls, slide order/destination controls, scene creation from a selected slide and empty-scene deletion. Invalid names remain visible for correction. Successful actions retain the affected identity and refresh editor navigation/counts; editor Undo/Redo work after closing the dialog. Fields have explicit accessible names. Busy/drag/marquee guards and existing draft resolution apply before opening.

Blank-slide/new-project factories, scene/slide duplication, nonempty deletion, question-bank organization, scene-entry editing, native OS automation, independent playback and publishing remain unfinished. The original user projects are opened read-only and all saved checks use separate copies.
