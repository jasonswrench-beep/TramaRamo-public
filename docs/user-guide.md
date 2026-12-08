# StoryCanvas user guide

Status: draft for the unreleased 0.24 continuation. The supplied Windows baseline passed 1,847 checks across 34 suites. Later metadata/export-title and JPEG/cancellation changes remain uncompiled. Older source-only labels describe unreleased workflows; exact automated Windows coverage is recorded in windows-verified-baseline-20261125.md. Actual editor/native/browser/release acceptance remains separate.

## Safety first

- Keep the original `.story` file unchanged. Open it for inspection, make edits in memory, and use **Save copy…** or `Ctrl+S` to choose a different `.story` destination.
- Do not replace the original with a StoryCanvas output. Open the separate copy in Storyline 360, use a separate **Save As**, close it, reopen it, and check the result before production use.
- A disabled control means the selected source structure is outside StoryCanvas's closed ownership contract. Do not work around that guard by editing package XML manually.
- The slide canvas is an authoring approximation. **Stored reference** displays the original stored thumbnail; it may be stale after edits.

## Starting a project

Choose **New** (`Ctrl+N`) to create a blank project, **Open** (`Ctrl+O`) to open a ZIP/XML `.story` project, or drop one supported project on the window. **Legacy copy…** is different: it inspects a legacy compound-binary `.story` and writes only a byte-identical working copy to a new destination. It does not convert or open that file.

The Story View shows scenes, slides and stored routes. Choose a scene or slide, then **Open slide** or **Slide view**. Open slides appear as tabs. The search box (`Ctrl+F`) searches scenes, slide names and mapped text. Map and slide zoom use `Ctrl++`, `Ctrl+-` and `Ctrl+0`; the stage also supports `Ctrl+wheel` and middle-button pan.

## Saving, Undo and diagnostics

**Save copy…** always writes a separate project. Untouched ZIP entries and unknown package data are preserved; supported changes are written atomically. If saving fails, the in-memory edits and Undo history remain available for a retry. `Ctrl+Z` and `Ctrl+Y` perform Undo and Redo.

**Diagnostics…** creates a read-only current-evidence report. **Copy diagnostics** copies its exact text; **Save report…** writes a new local `.txt` file. Diagnostics do not repair or change a project. These diagnostics routes are **source-only** in the continuation.

## Course structure

**Source-only:** Media → **Import image file…** accepts PNG or the first supported baseline JFIF JPEG subset. JPEG is decoded into a new PNG in the media library; the original file stays unchanged. Input and converted PNG must each fit 1 MiB, with at most 16 million pixels. Progressive, profile/orientation metadata and other unmapped JPEG families currently reject. This preloads media; it does not insert a picture object. Windows/editor/native checks remain queued.

**Cancel image import** returns control while discarding the cancelled result. A running Windows codec may finish in the background, but the cancelled operation cannot add media or replace a later import. This cancellation workflow is also **source-only** and awaits Windows checks.

**Course metadata…** edits the stored course title and paired author as one Undo step when source ownership is mapped. Leave author blank to clear it. Cancel preserves any pending object draft. Use **Save copy…** to write the changes. Filename, publishing title and player title have separate settings. This workflow is **source-only** and awaits Windows/native validation.

The **HTML export…** course-title field starts from mapped stored metadata and can be changed for that export. When metadata is unavailable, it starts from the filename. This field controls the local output title and leaves stored project metadata unchanged. This addition is **source-only**.

Use **New scene**, **New slide** and **Scenes / slides** for mapped regular scenes and blank slides. The Slide inspector can rename a slide. **Apply layout…** is intentionally limited to a structurally empty slide and another proven layout in the same master family.

Mapped existing plain notes can be edited from the **Notes** tab. Stored menu visibility, slide-count inclusion, review inclusion, next-transition use and user/automatic advance flags appear only when their exact direct source fields are supported. Transition and revisit tokens shown as evidence are not interpreted as playback behavior.

## Objects and arrangement

Use **New text**, **Rectangle**, **Rounded rectangle** and **Oval** to create independent basic objects. Select an object in the stage or Properties list to edit mapped text and formatting. Multiple selection supports alignment, distribution, size matching and stacking where the whole selection is owned.

Keyboard operations in the object workspace include:

- `Ctrl+A`: select all objects on the current layer.
- `Ctrl+C`, `Ctrl+X`, `Ctrl+V`: copy, cut and paste supported objects.
- `Ctrl+D`: duplicate supported objects.
- `Delete`: delete an unreferenced supported object.
- Arrow keys: move the supported selection; hold `Shift` for the larger step.
- `Ctrl+]` / `Ctrl+[`: move in stacking order; add `Shift` for front/back.
- `Escape`: clear the stage selection.

Cross-project paste is closed to independent canonical text/basic shapes and self-contained mapped PNG pictures. Theme/style/font dependencies, non-PNG media and native rich clipboard/Paste Special formats remain outside the contract. A mapped group can be selected and moved as a unit. **Position and resize state-free group…** is **source-only** and appears only for one closed state-free, unrotated, noninherited mapped group.

## Layers, states, triggers and variables

The Slide Layers list supports mapped independent layer creation, properties, order, duplication and guarded deletion of an empty unreferenced layer. Unsupported, referenced or ambiguous layers remain read-only.

Initial Normal/Hidden state controls in the Properties tab are Windows-checked in the parent. The larger selected-state preview, text/format/fill actions and state order/duplicate/rename/delete controls are **source-only**. A preview selection alone does not edit the project.

The Triggers pane exposes only closed direct base-slide navigation actions. Source-only controls can order, enable/disable, rename and delete an eligible trigger; add TimelineEnd Next/Previous or explicit slide jumps; and add/edit/delete/retarget one mapped Number-equals-finite-literal condition. Conditions, Else groups, object/layer/scene owners and other actions remain read-only unless the exact control is enabled.

The **Data** tab can edit mapped Text, Number and True/False defaults and create mapped user variables in the source-only continuation. Rename/delete is available only when every reference is proven by the corresponding guard; a mapped Number variable referenced only by exact equality conditions has separate reference-aware actions.

## Independent preview

**Preview** opens StoryCanvas's independent transient preview. It is not Storyline playback. Play, Pause, seek, Back and explicit navigation do not change the project. Execution options are off by default and limited to the labels shown: mapped timeline-end Next/Previous triggers, mapped Number-equality conditions and stored automatic advance. Object activation covers only the separately mapped Number Add Literal subset. Media rows report timeline position only; there is no decoding or audio/video playback. All continuation preview behavior is **source-only** pending Windows/native comparison.

## Media and accessibility

The **Media** tab inventories embedded assets and mapped image use locations. **Import PNG file** and **Import copied images** use bounded PNG validation. General audio/video import, replacement, controls, transforms/cropping, playback and 360-media authoring are incomplete.

For a uniquely owned direct object, the Properties accessibility control can set explicit Included or Decorative/Excluded source inclusion. This does not author alt text, focus order, captions or transcripts. Caption resource and cue evidence is read-only; media ownership and language are not inferred.

## Local HTML and SCORM output

The **HTML export…** workflow is **source-only**. It starts with no slides selected, accepts only regular slides in explicit order, requires inclusion decisions and descriptions for included images/nontext objects, and writes only fresh local targets. Options can create:

- a verified semantic static HTML folder;
- a verified progressive accessible-player folder;
- a deterministic portable-player ZIP;
- a resume-aware SCORM 1.2 runtime folder and deterministic ZIP.

The workflow never opens a browser or LMS and never uploads or publishes. Current output has no score policy. Local official XSD/PIF validation, real browser/assistive-technology testing and LMS validation remain pending, so do not deploy it as a production course.

## Recovery

Recovery snapshots are off by default. The source-only **Recovery snapshots** option writes verified app-owned copies and never overwrites or opens the source. **Remember recovery choice** stores only that preference. **Recovery…** begins with no selection and restores only to a new `.story` destination. **Review old copies…** can move one proven redundant older matching-source copy into recoverable `RecoveryTrash`; it never permanently deletes it. **Review RecoveryTrash…** can return one exact copy to its original recovery identity. **Session…** reports retained prior-session evidence neutrally and does not by itself prove a crash.

## Current release boundary

There is no accepted installer for the continuation. The source now contains read-only release inventory, runtime/dependency, installer-policy and security-review prerequisites, but no MSI/bundle or signed release. Do not pair continuation source with the retained tested binaries/reports. Consult `final-build-checklist.md` and `release-acceptance-matrix.md` before changing this status.
