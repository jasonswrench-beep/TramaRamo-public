# Closed stored-state duplication source contract

This increment implements the guide's Duplicate State action from PDF page 169/printed page 151. It copies one complete mapped state, asks for a new custom name, and assigns fresh identities to the duplicated block without inventing built-in runtime behavior.

## Supported source and destination

- One stored state on one mapped button that already satisfies the 0.24 closed state-root and bounded-preview contracts. Normal, built-in and custom states are eligible as sources when their complete block is mapped.
- The trimmed destination name must contain 1–128 visible XML characters, must be unique on the object compared case-insensitively, and must not be a built-in state name. Duplication creates a custom state; it does not claim Hover, Selected or another automatic behavior.
- The copy is inserted immediately after its source block, and the owning object's initial state remains unchanged.

## Identity and resource ownership

- Every nonempty, unqualified `g` and `verG` declared inside the source state is state-owned. Declarations must be unique; the state `g` and the `defG` root must both belong to this closed set.
- Every exact attribute reference to one of those owned identities is rewritten to a fresh collision-safe GUID. IDs are reserved against all effective XML parts before generation.
- Exact shared theme/style/font/media/layout/master references that are not declared inside the state remain byte-identical and shared. If a state-owned identity is also presented as one of those resource identities, ownership is ambiguous and duplication rejects.
- Qualified identity declarations, compound/encoded attribute references, embedded-text identity references, incomplete roots, ambiguous state names, source-lock ambiguity and incomplete previews reject before any history change.

## Lexical preservation and history

- The complete source `<state>` element is copied lexically. Only its exact `name` field and exact references to its locally declared identities are patched. Unknown elements and attributes, artwork, text, formatting, fills, geometry, triggers and resource references otherwise retain their source bytes.
- Existing states and all other package parts remain unchanged. Relationships and content types are not edited because this closed workflow adds no package resource.
- One accepted duplicate is one package-history action. Undo restores the exact original slide-part bytes; Redo restores the complete duplicate. Save Copy/reopen must retain the new state, fresh identities and source-backed preview. Original `.story` files are never overwritten.

## Editor and deferred acceptance

The state-action selector includes Normal so its mapped artwork can be duplicated; Move, Rename and Delete remain individually guarded. The Duplicate dialog proposes a custom `copy` name, and an accepted action selects the new state and its authoring preview.

Focused Core and routed WPF cases cover Normal and non-Normal sources, exact block preservation after identity normalization, shared-resource retention, collision-safe identities, Save Copy/reopen, Undo/Redo, dialog/accessibility routing, and rejection of colliding/built-in/invalid names and ambiguous identity encodings. The current runtime has no .NET/Windows toolchain, so these additions are explicitly **UNTESTED**. The Windows-checked 0.24 parent binaries/reports and accepted 0.23 checkpoint remain unchanged.
