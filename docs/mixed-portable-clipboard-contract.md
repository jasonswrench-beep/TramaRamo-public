# Mixed portable object/PNG clipboard contract

Status: isolated source only; Windows compilation, actual OS clipboard/editor inspection and native Storyline comparison are pending.

This increment continues the clipboard workflow reviewed from *E-Learning Uncovered: Articulate Storyline 360, 2025 Edition*: printed pages 107–108 (PDF 125–126) for Copy/Cut/Paste and stacking, printed pages 53–59 (PDF 71–77) for explicit text formatting, and printed pages 72–75 and 136–138 (PDF 90–93 and 154–156) for graphics and media reuse. The guide supplies the authoring workflow; the closed package ownership rules remain source-derived.

## Accepted mixed selection

One foreign-session/project clipboard envelope may now contain both of the already-closed portable subsets:

- independent canonical factory text boxes, rectangles, rounded rectangles and ovals whose explicit rich text uses the bounded literal system-font contract; and
- independent unqualified PNG picture declarations with exactly one matching immutable bounded resource record per picture.

Every non-picture must still reconstruct exactly to its proven canonical factory declaration after namespace normalization. Every picture must still pass the existing strict root, geometry, timing, identity, interaction/state, resource and PNG integrity checks. No new object kind or dependency is admitted merely because the envelope is mixed.

All owned object/timing GUIDs must be distinct across the complete mixed selection, not just within each subset. The destination must have remaining numeric-ID and stacking capacity. Mixed paste currently requires an unqualified destination object namespace so it cannot create a mixed namespace tree by combining canonical target objects with unqualified picture declarations.

## Atomic destination ownership

The destination first imports the exact admitted PNG bytes under fresh collision-safe asset GUIDs, GUID-derived media part names, relationship IDs and content-type overrides. It then rebuilds the factory objects in the target contract, remaps picture assets, and combines every source root in source stacking order.

Before insertion, every root receives a unique destination-local numeric object ID and a case-insensitive collision-safe name. Copy adds `copy` and bounded suffixes; Cut retains the source stem but still resolves collisions. The shared structural insertion action assigns fresh collision-safe object/timing GUIDs, target stacking positions and the requested paste offset.

Resource import and all objects run inside one outer transaction. A validation, insertion or caller failure removes every imported media part/declaration/relationship/content-type change and every object while preserving prior Redo. One Undo removes the entire successful mixed paste; Redo restores the exact assigned identities and order. The donor file, bytes and history are never opened or changed during recipient paste.

## Explicit exclusions

- theme, master, layout, style or embedded-font registries;
- arbitrary font files or theme-font tokens;
- non-PNG raster/vector/audio/video resources;
- crops, thumbnails, animation, triggers, states, hyperlinks, grouped/inherited objects or unknown metadata;
- external rich clipboard formats, Paste Special and native OS bitmap/object interoperability;
- native Storyline acceptance.

Focused source cases cover source ordering, text/shape content, offsets, target-owned PNG bytes, collision-safe names/numeric IDs/media parts across repeated paste, Save Copy/reopen, exact atomic Undo/Redo and dependency rejection before partial resource import. They remain uncompiled until Windows access returns.
