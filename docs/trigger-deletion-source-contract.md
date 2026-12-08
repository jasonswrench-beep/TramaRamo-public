# Guarded direct slide-trigger deletion — isolated 0.24

This increment adds reversible deletion to the same closed direct unconditional base-slide navigation-trigger list used for ordering and explicit enabled-state editing. It removes an existing complete action block; it does not delete a referenced trigger, execute actions or infer condition/runtime behavior.

## Eligibility and reference guard

- The entire list must satisfy `trigger-ordering-source-contract.md`, including direct user ownership, unique nonzero GUIDs, mapped action/event/enabled/target fields, empty conditions and no Else, nesting, unknown or explicit ordering fields.
- The selected trigger identity is scanned across every effective XML package part. All attributes and text outside the selected trigger subtree must be free of that identity. Any occurrence blocks deletion rather than guessing whether or how to rewrite it.
- The relative-trigger creation increment extends the same closed validator to an eligible single stored trigger. Earlier/Later remain disabled at that ordering boundary, while enabled/delete management remains available. Deleting the final unreferenced block can return the owned list to empty.

## Exact removal and history

The complete selected raw `trig` element is removed with the existing lexical structural splice. Its identity, display name, action, event, target, enabled state and empty condition list disappear together. The sibling blocks and order, owner/list element, whitespace outside the removed span, package parts and unknown data remain source-owned. One accepted deletion is one Undo action. Undo restores exact original bytes and list position; Redo removes the same block again; Save Copy/reopen retains the deletion. Original projects are never overwritten.

The Triggers pane adds an accessible **Delete trigger** action. It resolves drafts, rechecks current ownership/reference state at the action boundary and refreshes to the remaining source list. Failures retain source/history and report through the existing error banner.

## Deferred validation

A focused Core case covers complete-block removal, sibling preservation, save/reopen, exact Undo/Redo and a project-XML identity-reference rejection. Existing invalid-list cases now also reject Delete. A routed WPF case covers accessible control eligibility, correct selected-block removal and exact Undo/fixture cleanup. This runtime has no .NET/Windows toolchain, so compilation, full regression, live editor review and disposable Storyline 360 acceptance remain **UNTESTED**.
