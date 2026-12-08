# Custom stored-state rename source contract

This increment implements the guide's Rename State action from PDF page169/printed151 while honoring its warning that changing a built-in state name removes automatic behavior. StoryCanvas therefore renames only a closed custom state and never uses rename to create or alter built-in semantics.

## Supported target and name

- One selected source-backed custom state on one mapped button accepted by the0.24 state-root contract.
- `Normal`, `Down`, `Hover`, `Visited`, `Selected`, `Disabled`, `Drag Over`, `Drop Correct`, `Drop Incorrect`, and implicit `Hidden` are protected as built-in names and cannot be the source or destination of this workflow.
- The trimmed new custom name must contain1–128 visible XML characters and be unique among the object's states, compared case-insensitively. A case-only/no-change request is a no-op and retains Redo.

## Closed reference guard

- Before mutation, every effective XML part is scanned for both the old and proposed names.
- Only the selected state's exact `name` attribute and its owning object's exact `initState` attribute, when it names that state, are permitted old-name occurrences. Any other attribute or embedded text occurrence of either name rejects the action. This deliberately favors false rejection over guessing trigger, condition, embedded-object or unknown extension semantics.
- If the custom state is the current initial state, its `initState` value is updated in the same package-history action.

## Preservation and history

- Only the selected `<state name>` attribute and optional owner `initState` attribute are patched lexically. State artwork, state/root identities, order, sibling blocks, text, fills, geometry, triggers, media, relationships, content types, shared resources and unknown XML remain byte-preserved.
- One accepted rename is one Undo action. Undo restores the exact original slide-part bytes; Redo reapplies the rename. Save/reopen retains the new state name and optional initial-state reference.
- The routed editor action retains the selected state and source-backed authoring preview under its new name. Built-in state selections keep Rename disabled.

## Deferred acceptance

Focused Core and routed WPF cases cover custom-name capability, exact lexical preservation, optional `initState` update, Save Copy/reopen, Undo/Redo/no-op, accessible dialog/control names, and rejection of built-in, colliding, referenced, proposed-reference and invalid names. The current runtime has no .NET/Windows toolchain, so compilation, execution and native Storyline360 acceptance remain deferred; parent0.24 binaries/reports are unchanged.
