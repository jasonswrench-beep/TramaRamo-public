# Guarded state-free group resize source contract

Status: isolated source only; Windows compilation, editor inspection and native Storyline comparison are pending.

This increment follows the existing-group and state guidance already reviewed from *E-Learning Uncovered: Articulate Storyline 360, 2025 Edition*: printed pages 109–111 (PDF 127–129) for group selection and coordinated geometry, and printed pages 147–150 (PDF 165–168) for distinct object states and their independent artwork. The guide describes authoring behavior, not private package inheritance. That boundary remains explicit.

## Closed capability

`CanResizeGroup` and `UpdateGroupBounds` address one current mapped top-level source group in a base-slide or independent-layer scope. The existing group reader must first prove unique child/parent references, a closed acyclic nested group tree, supported visual leaf members and finite slide-coordinate base geometry.

Resize is additionally enabled only when every mapped leaf member is non-inherited, non-container and state-free. Each group and leaf owner must have no embedded `shapeLst` or composite `childLst` ownership beyond the already mapped group tree, and every owner must have an unrotated source transform (`rot` absent, `-1` or `0`). Stateful members are rejected even though the existing translation contract can safely move their base geometry without changing state-local artwork.

For an accepted group, the action scales each owned group/member base `loc` edge around the old top-level bounds:

- `nextX = requestedX + (oldX - oldGroupX) * requestedWidth / oldGroupWidth`
- `nextY = requestedY + (oldY - oldGroupY) * requestedHeight / oldGroupHeight`

Left/right and top/bottom edges are scaled independently, so a leaf's raw flip orientation is retained. Every output coordinate must be finite and within 100,000 pixels. Requested sizes must be positive. Location/size ownership bits are added only when needed while all unknown flag bits remain intact.

The command changes only exact base `loc` attributes and, when present, the mapped geometry ownership flags. It does not reconstruct, flatten or edit child references, state data, triggers, timing, text, media, styles, relationships or unknown XML/ZIP members. One command is one exact Undo/Redo unit; a no-op creates no history and does not discard existing Redo.

## Explicit exclusions

- state-root or state-local geometry scaling and inheritance resolution;
- inherited or embedded visual ownership;
- rotated leaf members or rotated/mirrored group transforms;
- group creation, group/ungroup operations, timeline nesting UI or native one-click group selection;
- pointer handles, aspect locks and OS clipboard behavior;
- native Storyline acceptance.

Focused source cases cover nested groups, hidden members, a flipped leaf, exact expected coordinates, unknown/trigger preservation, Save Copy/reopen, source preservation, exact Undo/Redo, no-op/Redo retention, geometry flags, stateful/rotated/foreign/invalid rejection and history purity. They remain uncompiled until Windows access returns.

The isolated editor continuation adds a Properties-panel command only when the selected member resolves to a group for which `CanResizeGroup` succeeds. Its accessible modal dialog retains exact X/Y/width/height input after validation errors, describes the state-free boundary and invokes one Core action only after explicit Apply. Stateful groups still show their existing selection/translation controls while this resize command remains disabled. Focused WPF source covers the capability gate, accessible field names, invalid-size retention, coordinated Apply and one-step Undo; actual Windows layout, focus, keyboard and native Storyline inspection remain pending.
