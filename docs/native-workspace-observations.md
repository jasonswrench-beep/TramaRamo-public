# Native Storyline workspace observations

Observed November 21, 2026, in the user's already open Articulate Storyline 360 x64 window, `Module 1 - CA.story`. This is direct desktop observation, not an inference from binary strings. The project displays 37 slides, one scene, and a 720 × 405 canvas. The observed application window was 1280 × 800.

## Course map and slide editing

| Area | Observed behavior | StoryCanvas implementation target |
| --- | --- | --- |
| Story View | Large gray map workspace with a white scene column, scene header, numbered slide thumbnails, and directional connectors | Visual scene map with selectable slide cards and actual stored navigation where available |
| Selection | Selecting a card displays its slide triggers and properties | Selection inspects the slide without leaving the map |
| Opening a slide | Double-clicking the selected card switches into Slide View | Double-click opens the slide editing workspace |
| Workspace tabs | Story View remains available beside the currently open slide tab | Persistent map and slide navigation without reopening the project |
| Slide navigator | Left scene selector and vertically scrolling thumbnail strip with numbered captions | Scene selector and thumbnail navigation, with text search retained |
| Stage | Center editing canvas surrounded by neutral gray pasteboard; selected objects expose bounds | Keep a large central editable stage, selectable objects, zoom, and fit |
| Bottom pane | Timeline, States, and Notes are tabs in one shared pane below the stage | Shared bottom pane with working inspection tabs |
| Right pane, slide mode | Triggers above Slide Layers; the base layer is a visible selectable row | Keep triggers and layers visible instead of hiding layer navigation in a toolbar menu |
| Right pane, map mode | Triggers above Slide Properties | Make selected slide information available from the map |
| Commands | Compact ribbon, contextual drawing controls, quick Save/Undo/Redo | Compact commands that correspond to implemented actions |

Native geometry at this size: slide navigator approximately 190 px wide; right inspector approximately 355 px wide. The stage occupies the space between them. Story View uses the navigator's width as part of its map instead of retaining a redundant left panel. These measurements describe this particular window, not fixed native constants.

The selected slide was `1.2 SCARED SPEECHLESS`. Native trigger text included `Jump to slide next slide / When the timeline ends on this slide` and a Next Button / Swipe Next player trigger. The map therefore must not treat every connector as an unconditional sequential transition. Explicit targets, relative navigation, conditions, and unresolved destinations need separate handling.

## Text rendering reference

The title object's native ribbon displayed `Impact (Headings)`, 66 pt, with right paragraph alignment. Format Shape → Text Box showed:

| Setting | Observed value |
| --- | --- |
| Vertical alignment | Bottom |
| Direction | Horizontal |
| Left / right margins | 5 px / 5 px |
| Top / bottom margins | 2 px / 2 px |
| Autofit | Do not autofit |
| Wrap text | Checked |

The native dialog also offers Shrink text on overflow and Resize shape to fit text. A renderer must not replace all three behaviors with unconditional clipping or unconditional shrinking. Stored reference thumbnails show authored appearance but can reflect a different animation time from a static editing stage.

## Scope and preservation

The inspection changed views and selections and opened a formatting dialog. No formatting values were set and no Save or Save As command was invoked. Entering the native text selection created a native undo entry labeled Typing; that entry was undone, and the observed native undo state returned to Can't Undo. Story View was restored with slide 1.2 selected. The native title bar still showed a dirty marker, so this observation does not assert that every internal native document flag remained unchanged. The source is locked by the native application and was not replaced or written by StoryCanvas.

This pass did not verify native reopening of a StoryCanvas-edited file, interaction playback, table rendering, every ribbon command, or arbitrary docking layouts. The native application remains open. StoryCanvas remains a separate application from OpenStage.
