# Direct slide-trigger ordering contract — isolated 0.24

This increment follows the trigger-ordering workflow on guide PDF pages 183–184/printed pages 165–166: actions attached to the same event run from top to bottom, and authors move a selected trigger with the Up/Down controls. StoryCanvas exposes that behavior as **Earlier** and **Later** without claiming trigger playback or condition editing.

## Closed eligibility

- The owner is one current base slide in the open project. Layer, object, state, feedback-layout and internal trigger owners remain read-only.
- The slide has exactly one direct `trigLst` with no non-namespace attributes. Ordering requires at least two direct `trig` children; the later relative-trigger factory uses the same closed validator for empty and single-item lists. There is no separate `index`, `order` or `zOrder` field anywhere in an eligible trigger block.
- Every direct trigger is a uniquely identified nonempty GUID, `type="user"` block whose only unqualified attributes are `g`, optional `name` and `type`.
- Each trigger has exactly one direct `data` and one empty direct `condLst`, with no nested trigger or Else block and no unknown direct child.
- The data is an explicit `jumpToSlide` or `jumpToScene` action with `next`, `prev` or `spec` subtype, a nonempty event and an explicit Boolean enabled value. Its only attributes are `action`, `actSubType`, `event` and `enabled`.
- Target children are limited to at most one empty `slide` and one empty `scene`, with at most an unqualified `jumpG`. Relative next/previous actions have no stored target. Specific actions have exactly one valid nonempty target of the action's mapped kind.

Any unknown attribute, action, target form, duplicate identity, explicit order field, condition, Else branch or mixed ownership rejects the entire list before mutation. This deliberately keeps legitimate but unmapped native structures visible in the read-only trigger cards rather than guessing at their semantics.

## Mutation and preservation

Earlier/Later moves one complete raw trigger block by one adjacent position in its existing source list. The action, event, enabled flag, targets, identity, empty condition list, formatting, unknown package parts and every other trigger remain byte-owned by the source. A boundary move is a no-op that preserves Redo. One accepted move is one package-history action; Undo restores the exact prior slide bytes, and Save Copy/reopen retains the new list order. Originals are never overwritten.

The Triggers pane lists only a wholly eligible direct list, retains the selected trigger identity after refresh, provides accessible controls and resolves pending editor drafts before applying the move. Unsupported trigger cards remain inspectable but do not acquire authoring controls.

## Deferred validation and next boundary

Focused package-history cases cover exact lexical movement, model order, Save Copy/reopen, one-step Undo/Redo, boundary no-op and atomic rejection of conditional, nested, internal, duplicate, explicitly ordered, unknown-attribute/child, non-navigation and dual-target forms. A routed WPF case covers accessible controls, boundary state, selection retention and exact Undo. This runtime has no .NET/Windows toolchain, so these additions are explicitly **UNTESTED** and must not be paired with the retained 0.24 binaries or 1,684-check reports.

On Windows, compile serially with shared compilation disabled, run the focused and full suites, inspect the actual editor, and use a disposable native fixture for separate Save As/close/reopen inventory. The isolated continuation now edits the already explicit Boolean enabled field inside this same boundary; see `trigger-enabled-source-contract.md`. Object/layer owners, condition groups and Else branches remain separate contracts.
