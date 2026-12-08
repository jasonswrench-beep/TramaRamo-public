# Stored-state deletion source contract

This increment implements the guide's Delete State action from PDF page169/printed151 for one conservative source shape. It does not infer runtime behavior or rebuild arbitrary state graphs.

## Supported target

- One selected, mapped button accepted by the0.24 initial-state and closed state-root contracts.
- One existing non-Normal stored state with a unique name, state identity, `defG` root and complete source-backed preview.
- The state must not be the object's current initial state. Hidden remains implicit and is not a deletable stored block.
- The exact complete `<state>` element is removed. Sibling state blocks are not serialized or reconstructed.

## Reference and ownership guard

- The state block's unqualified `g` and `verG` identities form its owned identity set; the state identity and `defG` root must both belong to that set.
- Before history commits, every effective XML package part is scanned after the proposed removal. Any surviving attribute or text value containing an owned identity or the state name rejects the action. This conservatively blocks triggers, conditions, embedded references and unknown compound encodings rather than leaving a dangling state reference.
- Normal, the current initial state, choice-control inheritance, ambiguous roots, source-locked owners and incomplete state previews reject before mutation.

## History and preservation

- A successful deletion is one package-history action. Undo restores the exact original slide-part bytes; Redo removes the same complete block again.
- State order, sibling artwork/identities, object geometry, initial state, triggers, shared resources, media, relationships, content types, unknown XML and all other package parts remain unchanged.
- Save/reopen must retain the absence of the deleted block. The original `.story` source is never overwritten.

## Deferred acceptance

The current runtime has no .NET/Windows toolchain. Focused Core and routed WPF cases were added for exact block removal, sibling preservation, Save Copy/reopen, Undo/Redo, preview clearing, accessibility, and Normal/current/referenced-state rejection. Compilation, execution and native Storyline360 acceptance remain deferred; parent0.24 reports and binaries are unchanged.
