# Source-backed state authoring preview — isolated0.24

The guide's printed page 150/PDF page 168 has authors select an existing state before editing its content. StoryCanvas now provides the inspection half of that workflow for mapped buttons: the Properties panel can render any stored state on the authoring canvas without changing the project.

Each preview is derived from the exact state element and its explicit `defG` root. The renderer does not substitute a neighboring state or infer a root from list order. Preview children remain inherited/read-only projections in their stored local coordinates. Selecting a preview changes only transient editor fields; it does not modify `initState`, state XML, package bytes, dirty state or Undo/Redo. “Initial appearance” clears the override.

Expansion is bounded to at most 32 states and 256 direct state shapes. Every previewed state must have a nonempty unique name, one directly owned root, and no nested nonempty state graph. If the complete preview set is not closed, the authoring preview is withheld while normal stored-initial rendering continues. Radio/checkbox state inheritance and general state-artwork editing remain outside this preview contract.

The routed combo, actual canvas projection, selection reset, source-byte/history preservation, accessibility label and minimum editor layout are represented in focused checks. This source remains **UNTESTED** until Windows/.NET/WPF returns. Storyline 360 acceptance remains separate because the preview itself never authors a `.story` change.
