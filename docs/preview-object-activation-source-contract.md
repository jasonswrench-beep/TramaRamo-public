# Preview object-activation observation contract (isolated, untested)

This increment defines explicit transient input observations for a future accessible independent-preview runtime. It does not execute stored triggers.

## Workflow evidence

E-Learning Uncovered printed pages 165–166 (PDF 183–184) establishes that object triggers are owned by their objects and that actions within an owner run in stored top-to-bottom order. Printed pages 198–201 (PDF 216–219) identifies a button click as one way to adjust a variable, while retaining operator and operand type as separate decisions. The accessibility appendix, printed pages 369–372 (PDF 387–390), says interactive elements must be keyboard accessible and documents Tab traversal plus Enter activation for buttons. These statements support explicit mouse-primary/keyboard-Enter parity; they do not establish hover, Space, double-click, touch, focus-order storage, hidden-state transitions, layer ownership or revisit execution policy.

## Closed observation boundary

`StoryPreviewSession.TryObserveObjectActivation(...)` accepts only an explicit caller-supplied `MousePrimary` or `KeyboardEnter` activation when all of the following are true:

- the target is the exact captured object instance from the current preview slide and project;
- its distinct non-empty GUID resolves to exactly one top-level, editable, non-inherited base-slide object;
- the object is initially visible, has finite positive hit-test bounds and is active at the current transient playhead;
- the caller explicitly affirms both focusability and hit-test eligibility; and
- the separate activation FIFO has fewer than 256 pending observations.

An accepted detached observation retains its own monotonic sequence, slide-visit sequence, input provenance, slide/object identities, elapsed time and affirmed accessibility flags. A new visit identity is assigned on initial entry, navigation and Back, so a stale object from another current slide is rejected and a later revisit is distinguishable.

Foreign, stale, hidden, off-timeline, inherited, layer-owned, grouped/visual-container, ambiguous, malformed, mouse-only or unsupported input returns `false` without draining lifecycle or activation observations. The activation FIFO is explicitly drained through `DrainObjectActivations()` and is not the lifecycle FIFO consumed by `DispatchBatch`.

## Deliberate separation

The retained native `OnClick` Number Add Literal adapter can now be captured by a preview session and dispatched only after this observation boundary accepts an explicit accessible activation; see `preview-stored-object-number-dispatch-contract.md`. WPF object-event hookup, object-state changes, inferred focus order and revisit behavior remain absent. Observation/dispatch changes no project/package bytes, stored defaults or Undo/Redo history.

The focused PackageHistory source fixture covers mouse/Enter parity, accessibility flags, provenance, visit identity, stale/foreign/hidden/off-timeline/ambiguous rejection, the 256-item bound and exact package/history purity. This source is **UNTESTED** because the current runtime has no .NET/Windows toolchain. On Windows, compile serially with shared compilation disabled, run the focused and full suites, inspect real mouse/keyboard behavior and verify native Storyline 360 behavior before considering any stored-action hookup.
