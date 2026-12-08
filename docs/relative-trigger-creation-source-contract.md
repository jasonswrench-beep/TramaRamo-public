# Relative timeline-end slide-trigger creation — isolated 0.24

This increment adds the first closed trigger factory. It follows the guide's trigger-action and top-to-bottom execution workflow (printed pages 165–166 / PDF pages 183–184) and the independent native observation of **Jump to slide next slide / When the timeline ends on this slide**. The corpus stores timeline-end events as `OnEnd`; the factory does not invent a new event token.

## Closed owner and representation

- The owner is the current base slide. Object, layer, state, feedback-layout, player and internal owners remain read-only.
- The slide must already contain exactly one direct `trigLst` in the slide namespace with no non-namespace attributes. The factory never creates or relocates an owner container.
- Every existing direct child must satisfy the same fully mapped user-navigation block contract used by order/enabled/delete: unique nonzero GUID, optional mapped name, `type="user"`, one mapped `data`, one empty `condLst`, no unknown fields, nesting, Else branch or explicit ordering metadata.
- A new block is `jumpToSlide` with `actSubType="next"` or `"prev"`, `event="OnEnd"`, `enabled="true"`, one empty `slide`, one empty `scene` and one empty `condLst`. It is appended, so existing top-to-bottom execution order is retained.
- Creation is limited to 64 direct actions in this factory. The fragment contains no media, font, theme, style, relationship or content-type dependency and changes only the existing slide part.

The GUID allocator rejects every exact value already present in attributes or text across effective project XML. Display names are unique within the direct list, using `Next slide when timeline ends` or `Previous slide when timeline ends` and a numeric suffix on collision. Originals and unrelated project data remain source-owned.

## Editor and history

The Triggers pane adds accessible **Add Next** and **Add Previous** actions. They are available for a wholly mapped empty, single-item or multi-item list, resolve editor drafts first, revalidate at the action boundary and select the created action. One accepted creation is one package-history action. Undo removes the entire block; Redo restores it; Save Copy/reopen retains it. The OS clipboard is not used.

The shared validator now exposes an eligible single trigger for enabled/delete management while keeping Earlier/Later disabled at its ordering boundary. This supersedes the deletion increment's temporary limitation that hid a remaining single item.

## Deferred validation

Focused source cases cover empty-list expansion, exact fields, project-wide GUID uniqueness, collision-safe names, append order, the 64-action limit, Save Copy/reopen, exact Undo and invalid-list rejection. A routed WPF case covers accessible controls, selection, emitted XML and exact two-step Undo. This runtime has no .NET/Windows toolchain, so compilation, full regression, actual-editor inspection and disposable Storyline 360 open/separate-save/close/reopen acceptance remain **UNTESTED**.
