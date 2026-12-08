# Workflow reference from the supplied guide

Reference: *E-Learning Uncovered: Articulate Storyline 360, 2025 Edition*, Diane Elkins, Desirée Pinder, and William Everhart. The supplied PDF has 417 pages and identifies Storyline version 3.93.33359.0. This reference complements the direct native application observations and the actual project XML. It does not replace compatibility tests.

The sections below were read during this implementation pass. Page numbers identify both the printed page and the physical PDF page; they are deliberately distinguished.

| Workflow | Guide reference | Current StoryCanvas status |
| --- | --- | --- |
| Select in Story View to inspect; double-click to edit | Printed 8–9; PDF 26–27 | Implemented in the 0.3 workspace |
| Scene selector and thumbnail navigation in Slide View | Printed 9 and 31; PDF 27 and 49 | Implemented |
| Timeline, States, Notes below stage; triggers and layers on right | Printed 9; PDF 27 | Implemented as inspection panes; authoring is partial |
| Multiple open slide tabs, thumbnail selection replacing the active tab's slide | Printed 31; PDF 49 | One current slide tab plus Story View; multiple slide tabs remain unfinished |
| Scene expand/collapse, renaming, numbering, duplication, and starting-scene control | Printed 30; PDF 48 | Starting-scene marker and browsing are present; scene authoring remains unfinished |
| Initial object state, with Normal as default and Hidden as an explicit alternative | Printed 151; PDF 169 | Source-selected button state artwork is now used for preview; state authoring remains unfinished |
| Layer visibility and its own timeline | Printed 152–153; PDF 170–171 | Layer selection and inspection are present; hide-base rendering is implemented, playback is unfinished |
| Layer option hiding the base slide's objects | Printed 153; PDF 171 | Applied to the Call Center scenario layer, avoiding duplicated base content |
| Trigger grouping and ordered execution | Printed 165; PDF 183 | Stored order is preserved and inspected; independent execution is unfinished |

The layer and state sections corroborate two concrete rendering corrections in the branching example: its layer explicitly hides base objects, and its Play button's visible artwork lives in its selected Normal state. The trigger-order section also agrees with the observed Greeting slide, where a score adjustment precedes a navigation action.

The 0.4 branch map now provides course overview and scene focus, orthogonal connectors, outgoing-only default routes, optional incoming connections and an explicit destination list. It is a derived authoring map, not a reproduction of native saved positions or an executed learner path. The final flow view passed 18 component checks.

Next work follows `development-roadmap.md`: complete direct text and object authoring, multiple slide tabs, state/layer/trigger editing, then preview and publishing. Quiz evaluation, variables, conditions, media timing, and LMS export require independent execution and validation; preserving their stored XML is not the same as implementing their behavior.

This is a short implementation checklist, not a reproduction or full summary of the book. The source PDF is retained separately and is not bundled with the application.

## 0.5 authoring sections reviewed

Printed 53-59 (PDF 71-77): text editing versus object selection, text copy/paste, spelling, find/replace, font formatting, paragraph formatting and text-box fitting. Printed 147-148 (PDF 165-166): distinct authored states and the purpose of Normal, Hover, Selected and other states.

Implemented: supported whole-object text and single runs, editable Normal-state labels, matching label/mirror synchronization, font controls, spelling suggestions, text copy/paste, find/replace, atomic Apply and undo. Original paragraph/span styles outside changed text are retained; inserted text inherits its insertion-point style. Existing independently authored state labels are not overwritten. Plain labels have no rich-text font command. Unsupported rich-text structures remain run-only or read-only. Paragraph spacing, bullets, rich clipboard formats, tables and general state authoring remain future work.

Basic corner resizing, alignment to the slide, and keyboard movement begin stage 3. Complex group/state resizing is intentionally unavailable until all owned geometry can be updated together.

## 0.6 object arrangement sections reviewed

Chapter 7, printed 107-113 (PDF 125-131): stage/Timeline selection, selection ranges, stacking order, grouping constraints, resizing and size references, movement, alignment and grid guidance. Implemented in this increment: multiple selection from stage/list/Timeline, full-containment marquee selection, movement of the selection, six alignment choices with an explicit selection/slide reference, equal edge-gap distribution, last-selected dimension matching and front/back/forward/backward ordering. Each arrangement applies as one undo action. Group creation, object clipboard operations, full group/state geometry and guides/grid snapping remain unfinished. The existing Shift+arrow 10-pixel movement shortcut is retained and documented as a StoryCanvas choice; it does not reproduce every native shortcut.

Stacking ownership note: some composite objects refer to children without repeating a parent identifier on each child. Those owners remain read-only for stacking until that composite ownership is fully mapped; ordering must not renumber a referenced child as an independent slide root. A focused reference-only-child fixture protects this case.

## 0.6.1 save reliability and next geometry review

Reviewed printed 24-25 (PDF 42-43), source-project saving and separate copies. Implemented the recorded Windows cleanup follow-up while retaining StoryCanvas's original-source protection. Autosave, templates and recovery are separate unfinished workflows.

Reviewed printed 147-148 and 150 (PDF 165-166 and 168), independent state artwork, size/position and extra embedded objects. The guide describes authoring behavior rather than the private XML inheritance flags. Actual Quiz Module 5 state XML contains full Normal artwork and smaller state roots with sparse appearance metadata; those require ownership/inheritance mapping before coordinated geometry can safely change. No state resize or state-edit command has been enabled from that evidence alone. Native acceptance remains unverified.


## 0.7 existing-group authoring

Reviewed printed 109-111 (PDF 127-129), group selection, nested/member selection, numeric position and coordinated movement. Implemented whole-group selection and translation for mapped existing groups, with an exact X/Y dialog and one-step Undo. A later isolated source increment adds guarded coordinated resize only for a closed mapped top-level group whose leaf members have no states, inheritance, embedded ownership or rotation; it scales every nested group/member base rectangle together and preserves raw flip orientation and unknown data. Current source groups remain flattened in the Timeline; native one-click group selection, group timeline expansion/collapse, stateful/inherited resizing and grouping/ungrouping remain unfinished. See `simple-group-resize-contract.md`.

The earlier states review (printed 147-148 and 150) remains relevant to distinct state sizes/locations and extra artwork. Static format declarations now distinguish explicit size/location ownership flags, but this is not a native behavioral resize test. The guarded resize therefore rejects any stateful member rather than treating state rectangles as full replacements. See `geometry-source-contract.md` and `simple-group-resize-contract.md`. Native compatibility probing did not open a project, so work continues through supported source operations and the structural transaction prerequisites.


## 0.7.1 structural package prerequisites

Reviewed printed 32-34 (PDF 50-52), inserting slides and choosing templates/basic blank layouts. The package writer can now add/remove source parts with caller-supplied reference updates; this is a prerequisite rather than a completed slide insertion workflow. Transactional XML history/model ownership and graph validation follow before user-facing creation controls.


## 0.8 transaction/history foundation and next object actions

Continued the printed 32-34 slide-workflow review with transaction prerequisites: full source parts and reference changes now share model refresh, Save Copy and Undo/Redo. No slide creation control is exposed from the generic package primitive alone. Reviewed printed 107-109 (PDF 125-127) for the next object increment: source-backed cut/copy/paste/duplicate, stacking/deletion, grouping and ownership of interactive objects. Object-action implementation follows after this tested foundation.


## 0.9 duplicate and delete

Applied printed 107-109 (PDF 125-127): object duplication/deletion, source stacking, selection and interactive-group ownership. Implemented Duplicate/Delete and Ctrl+D/Delete on mapped independent objects. Copies preserve source order and shared resources and undo atomically. Clipboard/paste-special, Ctrl-drag duplication, grouping/ungrouping and interactive copies remain unfinished. Native private-format GUID ownership was independently inspected in the source corpus; the guide describes workflow rather than those private fields.


## 0.10 object clipboard

Continued printed 107-109 (PDF 125-127), cut/copy/paste/duplicate and ownership of grouped interactive content. Added actual Copy/Cut/Paste and scoped Ctrl+C/X/V, selected-fragment snapshots, source/cut rollback, target slide/layer handling and stable Undo. Paste currently appends above the stack and repeated copies offset; native paste-above-selected, paste-special, Ctrl-drag duplicate, cross-project/resource transfer and group/state copies remain separate work. Native transport is a separate gate from isolated WPF component checks.


## 0.11 new text and shape objects

Read printed 53–55 (PDF 71–73) and 79–80 (PDF 97–98): new text boxes, distinct object/text editing, adding text to shapes, shape selection/drawing and formatting. Implemented new text/rectangle/rounded-rectangle/oval declarations and actual creation dialogs with numeric placement, content and explicit decorative choice. This increment does not claim native drag-to-draw, constraint gestures, full shape styles/gallery or published accessibility. Native source field mapping was separately checked against the retained corpus.


## 0.12 picture resources across slides

Reviewed printed 71 (PDF 89) for picture formats and insertion/copy workflows, plus printed 107–108 (PDF 125–126) for selected-object clipboard and stacking. Implemented same-project mapped picture/resource transfer through explicit source media bindings and target relationships. The private resource graph was independently checked against course XML/media, not inferred from the guide. External image-file insertion, cross-project clipboard and native interoperability remain future work.


## Pending cross-project clipboard source

Read printed 107–108 (PDF 125–126), object clipboard and stacking, and printed 79–80 (PDF 97–98), basic shape appearance. Implemented a closed dependency-free foreign-session text/basic-shape path in isolated source. Explicit literal formatting and full factory-schema equivalence are required; unknown ownership is rejected. No compilation, editor review or native acceptance has run for this increment.


## Pending explicit rich-text portability

Read printed 53–59 (PDF 71–77): source formatting on Paste, font/character controls, paragraph and text-box behavior. Expanded isolated foreign-session paste to a closed explicit rich-text graph with per-run font/style/color checks, matching mirrors, known optional defaults and bounded embedded records. Existing tested source/style editing APIs informed the contract. This is uncompiled/unrun source, with no native/Windows acceptance claim. Paragraph/bullet authoring and a full Paste Special interface remain separate.

## Pending PNG resource import source

Read directly: printed 72–75 / PDF 90–93 and printed 136–138 / PDF 154–156 for graphics/media reuse, media-library preloading and import. The corresponding source and nineteen new fixture/component scenarios remain UNTESTED; this is not a full-book or native-format review.


## Pending PNG integrity continuation

Reread printed 72–75 / PDF 90–93. Continued the existing media-resource workflow with bounded PNG structure/CRC validation and 28 public-envelope vectors. C# remains uncompiled/unrun; Python fixture generation and four positive Pillow decodes are separate evidence. No graphics insertion, WPF or native certification is implied.


## Pending standalone PNG file preload

Read printed 136–138 / PDF 154–156. Implemented the file-to-media preloading path, not object placement. Seven new Core/WPF scenarios are written but unrun; actual Windows decoder, editor and native gates remain deferred.


## Pending mapped media usage/navigation

Read printed 138 / PDF 156. Added mapped image-use locations and source-context navigation. This subset excludes opaque references and unparsed authored states. Six new Core/WPF scenarios are written, uncompiled/unrun; native and actual-editor review remain deferred.

## 0.16/0.17 new-course and integration review

Read printed17 (PDF35), blank-project creation from File/New or the start page; printed21-25 (PDF39-43), independent template-derived files and source/save ownership. Implemented an independent blank-course factory and actual New command/Welcome/CtrlN with explicit metadata and size selection. Reconciled previously reviewed printed30-34 scene/slide, printed107-109 clipboard, printed72-75 graphics and printed136-138 Media Library workflows from primary31. Multiple slide tabs, closed foreign text/shape transfer, PNG preload and mapped media-use navigation are implemented. Resource preload does not create a picture object. Layer/state/trigger authoring, native font-point mapping and later roadmap stages remain separate.

## Theme/master/layout ownership inventory

Read printed 39–50 / PDF 57–68 for slide size, theme components, master/layout inheritance, placeholders, apply/reset behavior, transitions, notes and slide properties. Added only a bounded read-only exact story→theme→master→layout ownership and direct base-slide usage inventory. Master/layout/theme authoring and all project-wide size/reset behavior remain pending. See `master-layout-inventory-contract.md`.

## Guarded empty-slide Apply Layout

Reread printed 45–46 / PDF 63–64. Added one action that changes only `layoutG` on a structurally empty regular slide to another proven layout under the same exact theme/master, with exact history and rejection of authored/layered/triggered or ambiguous sources. A capability-gated accessible modal editor lists only detached same-master choices and revalidates on explicit Apply. Reset Slide, placeholder reconciliation, nonempty slides and Windows/native validation remain pending. See `empty-slide-layout-apply-contract.md`.

## Guarded plain slide notes

Reread printed 49 / PDF 67. Added one Core action that changes only the text of an existing direct plain `note`/`notes` element with bounded XML-safe input and exact history, plus a capability-gated accessible modal editor route over the read-only Notes tab. Missing/rich notes, player transcript behavior and Windows/native validation remain pending. See `slide-notes-edit-contract.md`.

## Guarded slide menu visibility

Reread printed 50 / PDF 68 within the already reviewed slide-properties section. Added one action that projects and changes only an existing direct unqualified `hideToc=true/false` attribute with exact history and Save Copy/reopen coverage, plus an accessible capability-gated editor checkbox that names the untouched property boundary. This is stored source evidence, not a claim that the independent player menu is implemented. Other slide properties and Windows/native validation remain pending. See `slide-menu-visibility-contract.md`.

The same printed slide-properties page supports a second closed action over one existing direct unqualified `includeInSlideCounts=true/false` attribute. Exact history, Save Copy/reopen, strict rejection and an accessible capability-gated checkbox are covered in source. It does not renumber StoryCanvas or claim player numbering behavior. Other slide properties and Windows/native validation remain pending. See `slide-count-property-contract.md`.

The adjacent `showInReview=true/false` source flag now has the same closed one-attribute action, exact history/save coverage, strict rejection and accessible capability-gated checkbox. It does not implement review playback. Other slide properties and Windows/native validation remain pending. See `slide-review-property-contract.md`.

Reread printed 47–48 / PDF 65–66 for transitions. The existing direct `useNextTrans=true/false` source flag now has a closed one-attribute action, exact history/save coverage, strict rejection and accessible capability-gated checkbox. A later read-only slice retains bounded exact source for one direct `trans` element and optional `zoomTransDur` token and displays only an accessible explicitly uninterpreted summary. Transition type, duration units, direction, sound and playback remain unmapped and pending Windows/native validation. See `slide-next-transition-property-contract.md` and `slide-transition-evidence-contract.md`.

Reread printed 50 / PDF 68 for slide properties and advance controls. The existing direct `advMode=user/auto` source value now has a closed one-attribute action, exact history/save coverage, strict rejection and an accessible capability-gated checkbox. No timing trigger is created and preview/player execution remains pending Windows/native validation. See `slide-advance-mode-contract.md`.

The same stored advance-mode evidence now feeds a separate default-off independent-preview route. Only captured exact `auto` slides in regular scenes can move on a newly crossed TimelineEnd, and only to the next slide in the same scene. The opt-in is mutually exclusive with relative-trigger execution. User mode, last-slide, question-bank/unassigned scope and transition/revisit semantics remain separate. See `preview-stored-automatic-advance-contract.md`; Windows/native runtime validation remains pending.

Reread printed 50 / PDF 68 for the three revisit choices. Current retained source proves only an exact direct `resetMode` token, not which native choice every token means. StoryCanvas now exposes that bounded token as read-only accessible explicitly uninterpreted evidence and rejects ambiguous source; it does not author or execute revisit policy. See `slide-revisit-evidence-contract.md`; native choice/source mapping remains pending.

Reread printed 152–154 / PDF 170–172 for separate layer seeking and revisit settings. Retained native layer evidence proves observed `resetMode=auto` and `seek=auto` only. StoryCanvas now retains those paired direct unqualified bounded tokens on a uniquely owned independent layer and exposes them as accessible explicitly uninterpreted read-only text in Layer Properties without assigning choices or runtime behavior. See `layer-revisit-seek-evidence-contract.md`; Windows inspection and native token mapping remain pending.

Read Chapter 6 timeline concepts together with printed 152–154 / PDF 170–172 for independent layer timing. One guarded Core action now changes only the existing canonical direct integer `tmProps min` duration and refuses to shorten beneath mapped direct object ends. Layer Properties exposes whole-millisecond seconds input only when mapped and commits it atomically with its prior fields. It does not retime objects, triggers, media or inferred `tmCtx` behavior. See `layer-timeline-duration-contract.md`; Windows/native validation remains pending.

## Direct audio ownership inventory

Read printed 83–95 / PDF 101–113 for audio file/Media Library import, recording, text-to-speech, background playlists, timeline placement, editing, replacement and synchronized captions. Added only a closed read-only inventory for direct checksum-proven `sound` ownership, exact bytes and exact unambiguous package content-type declaration. Import, replacement, decoding/playback, waveform editing, playlists, captions, triggers and publishing remain pending. See `audio-ownership-inventory-contract.md`.

## Direct video ownership inventory

Read printed 96–104 / PDF 114–122 for file/Media Library and website video, timeline placement, play/control options, captions, compression and editing. Added only a closed read-only inventory that separates a direct `video` owner's primary media from its poster through exact internal resource relationships and retains the primary media's exact unambiguous package content-type declaration. `actSubFrm`, website embeds, decoding/playback, editing, captions, media triggers and publishing remain pending. See `video-ownership-inventory-contract.md`.

## Screen-capture frame package evidence

Read Chapter 12 printed 265–282 / PDF 283–300 for the distinction between a stored full recording, four insertion modes and per-slide backgrounds, mouse movement, fine-tuned action frames, captions, hotspots and question logic. Added only a closed read-only direct adjacent `backPic`/`actSubFrm` shared-poster record with exact owner/source/resource evidence. Raw recording identity, `recMouse`, mode, playback, frame/action timing, editing, reuse and capture remain pending. See `screen-capture-frame-evidence-contract.md`.

## Screen-capture mouse resource evidence

Reread printed 270–275 / PDF 288–293 for recorded mouse visibility, entry/path/click options, custom cursors and continuity across slides. Added only a separate closed read-only direct `recMouse` image-resource record with exact owner/source/resource evidence. Recording/frame/action association and all cursor behavior remain pending. See `screen-capture-mouse-evidence-contract.md`.

## Caption resource package evidence

Reread printed 93–95 / PDF 111–113, printed 101 / PDF 119 and printed 369–372 / PDF 387–390. Added a separate bounded read-only inventory for exact SRT/VTT/SBV/SUB package members, content-type declarations and direct inbound internal relationships. The guide distinguishes synchronized captions, static slide-note transcripts and the video transcript panel. Because retained reports do not contain the native object-to-caption reference, this increment does not assign media ownership or language, parse caption text, create transcripts, author captions or publish. See `caption-resource-evidence-contract.md`.

## WebVTT cue evidence

Reread printed 93–95 / PDF 111–113 and checked the current W3C WebVTT cue/timestamp requirements. Added a strict bounded read-only cue-only inventory for exact current VTT resources: BOM/header, optional unique identifier, ordered start/end milliseconds, raw settings and multiline payload. It does not support non-cue blocks, interpret markup/settings, assign a media owner or language, execute captions, add editing UI or publish. See `webvtt-cue-inventory-contract.md`.

## SRT cue evidence

Reread and visually inspected printed 93–95 / PDF 111–113. Added a strict bounded read-only cue-only inventory for exact current SRT resources: BOM status, contiguous canonical positive source sequence numbers, exact comma-millisecond start/end timing and multiline payload. The guide identifies SRT as an accepted timestamped text import format but does not define a complete grammar, so this closed subset does not claim general SRT conformance, accept dialect timing/settings, interpret markup, assign a media owner or language, execute captions, add editing UI or publish. See `srt-cue-inventory-contract.md`.

## SBV cue evidence

Reread and visually inspected printed 93–95 / PDF 111–113, including the SBV example. Added a strict bounded read-only cue-only inventory for exact current SBV resources: BOM status, canonical comma-separated hour/minute/second timing with one-through-three fractional digits scaled to milliseconds, ordered positive intervals and multiline payload. The guide identifies SBV as an accepted timestamped text import format but does not define a complete grammar, so this closed subset does not claim general SBV conformance, accept spacing/dialect timing, interpret markup, assign a media owner or language, execute captions, add editing UI or publish. See `sbv-cue-inventory-contract.md`.

## Format-neutral caption cue track

Reread and visually inspected printed 93–95 / PDF 111–113 for the distinction between accepted caption files and the later attachment, editing, playback and VTT export workflows. Added one bounded read-only projection over exact admitted WebVTT, SRT and SBV parser results. It retains resource and cue evidence plus format-specific identifier/sequence/settings/header fields without reparsing bytes or inventing a common source syntax. SUB remains excluded because no dialect/frame-rate evidence is retained. The projection does not assign a media owner or language, interpret markup, execute captions, add editing UI or publish. See `caption-cue-track-contract.md`.

## Direct accessibility inclusion inventory

Read printed 369–372 / PDF 387–390 for alt text, keyboard access, logical focus order, removal of non-critical objects, captions/transcripts and learner media controls. Added only a read-only audit of exact direct-object `acc=true`, `acc=false` or missing source values plus mapped text/image presence. Object names are not treated as alt text and stacking is not treated as focus order. See `accessibility-inclusion-inventory-contract.md`.

Reread printed 369–372 / PDF 387–390 before adding the first guarded inclusion-authoring action. The Properties inspector now lets the author explicitly choose Included or Decorative/Excluded for one unique direct object. Core changes only its existing or absent `acc` field and exact Undo restores the prior lexical source. This still does not author alt text, a screen-reader label, logical focus order, captions/transcripts or learner media controls. See `object-accessibility-inclusion-edit-contract.md`.

## Detached accessible HTML export plan

Read printed 314–323 / PDF 332–341 for responsive player features and learner accessibility controls, plus printed 335–347 / PDF 353–365 for publishing formats, local detached output, metadata, quality, scope and Web publishing. Added a pure explicit-scope plan only: decorative omission, unresolved inclusion flags and mandatory descriptions for images/nontext content. No HTML/CSS/JavaScript, player, resources, browser, SCORM/LMS package or publication is produced. See `accessible-html-export-plan-contract.md`.

Reused printed 314–323 / PDF 332–341, 335–347 / PDF 353–365 and 369–372 / PDF 387–390 for the explicit editor workflow. The new dialog requires an author-chosen regular-slide scope, every required image/nontext description and all inclusion decisions before it routes the already-closed local static/player writers and independent verifiers. It creates only new folders and never launches, uploads or publishes them. See `accessible-html-export-dialog-contract.md`.

## Diagnostics text output

Reread Chapter 16 printed 335–351 / PDF 353–369 for the distinction between editable `.story` source and newly generated output, explicit local output destinations, safe names and later distribution/publication. The diagnostics file transaction is deliberately smaller than course publishing: it writes only one exact renderer-attested no-BOM UTF-8 text document to a new explicit local `.txt` path through verified sibling staging and atomic no-overwrite rename. It has no editor route, automatic export, project mutation, upload or publication. See `diagnostics-text-writer-contract.md`.

The next increment consumes only a fully resolved current plan and writes a new local static folder through an owned staging directory and atomic rename. It emits semantic HTML, responsive/focus-visible CSS, deterministic manifest/integrity JSON and exact hash-named image bytes. It never overwrites, uploads or publishes and contains no JavaScript/player, audio/video, SCORM or LMS runtime. See `accessible-html-local-writer-contract.md`.


## Checkpoint0.19 — independent layers

Read guide printed151–153/PDF169–171, including layer controls, visibility and Normal/Hidden state context. New Layer now creates independent registered feedback-layout source with a name, duration and visibility/modal/pause settings. It accepts actual text/shapes, Save Copy/reopen and complete Undo. Native360 generated-layer open/display/separate-save/reopen and independent settings/text/timing inventory passed; no full state, playback or font-scaling equivalence is implied. Next: existing-layer properties/name/order and guarded structural actions, then states/triggers and the remaining roadmap. See layer-creation-contract.md and validation-index-v019.json.


## Checkpoint0.20 — existing-layer properties

Read printed152–154/PDF170–172. Existing mapped layer names and five visibility/interaction flags now have an actual dialog, atomic source edits, draft-safe cancellation, independent save/reopen and exact Undo. Native360 property UI and separate native save/reopen retained the generated name/settings/content/timing. See layer-properties-contract.md and validation-index-v020.json. Next layer order and guarded duplicate/delete, then states and later roadmap stages.


## Checkpoint0.21 — layer order

Guide printed152/PDF170. Up/Down moves exact layer source blocks with atomic history, draft safety and retained identity/content. The visible list matches native front-to-back order, base last. Native360 three-layer order survived separate save/reopen. See layer-order-contract.md and validation-index-v021.json. Next guarded layer deletion/duplication, then states and the remaining roadmap.


## Checkpoint0.22 — guarded empty-layer deletion

Guide printed152/PDF170. Delete empty removes one owned unreferenced empty layer, preserving shared package parts and sibling content with exact Undo. Nonempty, triggered, referenced and unmapped layers reject. Native360 deletion-result open/display/separate-save/reopen passed independently. Next closed layer duplication and states; broader nonempty deletion remains guarded. See empty-layer-deletion-contract.md and validation-index-v022.json.


Tested0.23: closed independent-layer duplication, atomic content/resource/order history and real controls. All1632 checks/30 suites match published binaries. Native360 source/copy acceptance permits only recorded unselected-layer editor-visibility normalization; see native-layer-duplicate-v023-results.json. Next mapped initial Normal/Hidden state workflow follows guide printed147-151/PDF165-169. General native state/group scaling remains unresolved.


## Isolated 0.24 state and variable continuation (UNTESTED)

Read printed147–151/PDF165–169 for initial state, state editing and Manage States. The isolated branch now covers mapped state selection/order/preview, text/run formatting/direct RGB fill, guarded delete, closed custom rename and complete state duplication with fresh local identities. Effects, embedded state objects, blank-state creation, Reset-to-last-save semantics, inherited controls and runtime behavior remain separate.

Read printed193–196/PDF211–214 for variable creation/types/defaults and management. The first closed variable action edits only an existing mapped user Text, Number or True/False default. The next isolated action renames only a mapped unused user variable after a project-wide XML name/identity use scan; it never guesses or rewrites references. Names start with a letter and use only letters/numbers under this conservative contract. Built-in, random, blank-number, referenced and ambiguous sources remain read-only. Core/WPF fixtures are authored but uncompiled in this runtime. See `variable-default-source-contract.md` and `variable-rename-source-contract.md`.

The variable continuation now creates independent Text, Number and True/False user records in a closed root list with fresh project-wide identities, type-specific normalized defaults, a 256-record bound and accessible routed dialog. It adds no trigger, condition or reference. See `variable-creation-source-contract.md`; Windows compilation/native acceptance remain deferred.

Guarded deletion now removes one complete mapped user record only after its name, main GUID and version GUID are absent everywhere outside that record. No references are rewritten. See `variable-deletion-source-contract.md`; source fixtures remain uncompiled in this runtime.

Read Chapter 6 timeline concepts together with printed 165–166/PDF183–184 trigger ordering and the Chapter 15 preview/player workflow for the independent preview foundation. The isolated source now supplies a deterministic read-only timeline, bounded Play/Pause/Seek, explicit slide navigation and Back history. A synthetic FIFO observes TimelineStart/TimelineEnd in order. Only the narrowly closed relative navigation subset described below can be connected by explicit opt-in; variables, states, layers, media and revisit behavior remain disconnected. See `preview-session-source-contract.md`; Windows compilation and actual-editor inspection remain deferred.

Read printed13/PDF31 for the guide's preview workflow and reread printed165–166/PDF183–184 for ordered trigger execution. The independent preview window now offers an explicit opt-in that connects only the already-closed enabled unconditional base-slide `OnEnd` Next/Previous plan to a newly observed TimelineEnd tick. The toggle is off by default, old observations are not replayed, rejection is announced without closing preview, and explicit manual navigation remains available. This is isolated uncompiled source, not a claim for conditions, variables, object/layer/scene/state actions, media, revisit policy or native playback equivalence.

Read printed165–166/PDF183–184 for trigger order, top-to-bottom execution and stored action management. The isolated source moves one complete existing direct unconditional user navigation trigger Earlier/Later, changes its explicit Boolean enabled state or guarded display name, deletes one complete unreferenced block after a project-wide identity scan, and appends bounded timeline-end relative or explicit same-project destination-slide actions with collision-safe identity/name allocation. Explicit conditions, Else/nested groups, scene targets, object/layer/internal owners, unknown attributes/children, explicit ordering fields and ambiguous targets remain read-only. Package-history and routed WPF fixtures are authored but uncompiled in this runtime. See the trigger source contracts in `docs`.

Read printed193–201/PDF211–219 for variable types and Adjust Variable operators/value sources. Retained native inspection independently confirms one Number add-literal representation: `adjustVar`, `op=add`, `useVar=false`, `dblVal=1`. The isolated source evaluates only that semantic combination in pure transient state from caller-supplied lifecycle observations/rules. It also exposes a read-only candidate view only for the exact retained direct object-owned `OnClick` form, with closed owner/identity/metadata/condition checks and source order retained. A preview session now captures those candidates and can dispatch them only after the separate accessible activation boundary accepts an explicit mouse-primary or keyboard-Enter observation; successful dispatch updates detached Number state and rejection is atomic. Stored defaults remain unchanged. See `preview-number-add-source-contract.md`, `preview-stored-number-candidate-contract.md` and `preview-stored-object-number-dispatch-contract.md`; Windows compilation remains deferred.

Reread printed165–166/PDF183–184 and printed193–201/PDF211–219 for trigger order, conditions, variable types and literal value sources. The retained Call Center source contributes one exact single Number-variable equals-literal condition representation. The guarded action appends only that complete field set, with fresh collision-safe condition identities, to an otherwise closed direct base-slide navigation trigger. Accessible capability-gated controls create, select, literal-edit and reference-safe delete that exact condition. The resulting condition is inspectable but not executed; compound AND/OR, Else and other operators/operands/owners remain separate. See `number-equality-trigger-condition-contract.md`.

The same reread bounds a detached preview prerequisite: only the exact enabled `OnEnd` relative navigation trigger with that one Number-equals-literal condition projects into a pure rule. Explicit transient Number state must exactly equal the finite literal before the existing relative navigation guards return a decision. Nothing drains a preview session or connects the Preview window yet. See `preview-number-equality-condition-plan-contract.md`.

Read printed369–372/PDF387–390 for keyboard accessibility, Tab traversal and Enter activation. The isolated preview now has a separate bounded base-object activation-observation FIFO that preserves explicit mouse-primary/keyboard-Enter provenance and visit identity while requiring current unique ownership, visibility, timeline activity and caller-affirmed focus/hit-test eligibility. It is not consumed by the lifecycle planner. The closed session adapter may now consume it only against captured exact stored `OnClick` Number Add Literal candidates. See `preview-object-activation-source-contract.md` and `preview-stored-object-number-dispatch-contract.md`; WPF mouse/keyboard routing and native runtime testing remain deferred.

The same evidence now supports one further isolated pure fixture layer: caller-supplied mouse-primary or keyboard-Enter observations can match caller-supplied synthetic Number Add Literal rules under exact object/slide/visit/provenance, source-order, type, finite-math and budget guards. Returned Number state is detached. The evaluator itself remains independent, while the separate closed session adapter supplies captured stored-candidate rules and commits a successful activation batch atomically. The unified lifecycle planner remains separate. See `preview-object-number-add-source-contract.md` and `preview-stored-object-number-dispatch-contract.md`; native hookup remains deferred.

The independent preview now exposes the captured closed current-slide action owners as explicit accessible buttons. Mouse-primary release and keyboard Enter remain distinct inputs to the same guarded observation/dispatch boundary; timeline-inactive controls disable, transient Number values/log refresh and stored defaults/package/history do not change. This is an accessible closed-subset control surface, not native slide rendering, spatial hit testing or stored focus-order equivalence. See `preview-object-action-ui-contract.md`; Windows and native runtime inspection remain deferred.

Read Chapter11 printed219–227/PDF237–245 for the assessment family/type galleries and ordered radio-versus-checkbox choices. The first assessment source increment inventories only closed direct `multiChoiceIntr` containers with two through ten ordered direct radio references, projected nonblank answer labels and at most one explicit initial selection. It deliberately reports family unresolved and does not infer correctness, points, feedback, attempts, branching or scoring. See `assessment-multiple-choice-inventory-contract.md`; Windows/native source comparison remains deferred.

Read printed250–254/PDF268–272 for named question banks, ordered question/non-question membership and the separate draw/randomization workflow. StoryCanvas now exposes only already-mapped bank identity, member slide order and closed-question linkage as detached read-only records. It does not infer draw placeholders, randomization, weights, locks or scoring. See `assessment-question-bank-inventory-contract.md`; Windows/native bank comparison remains deferred.

Read printed255–263/PDF273–281 for results-slide forms/types, included sources, score/pass settings, review/retry, layers, submission and LMS tracking. Because retained evidence independently closes only the direct `rsltsIntr` owner kind, StoryCanvas now exposes presence, identity and source order only. Every results semantic remains unresolved. See `assessment-results-presence-contract.md`; Windows/native results comparison remains deferred.

The preview continuation now combines that Number action and relative navigation in one pure ordered batch over the same lifecycle observations. Cross-action source-order/identity collisions and combined-budget overflow reject atomically before any consumer drains a live queue. This is internal execution planning, not an additional guide workflow or a claim that stored object-click variable actions execute. See `preview-unified-batch-source-contract.md`.
