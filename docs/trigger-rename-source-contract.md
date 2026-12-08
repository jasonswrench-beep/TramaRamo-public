# Guarded direct slide-trigger display-name editing — isolated 0.24

This increment edits only the optional stored `trig/@name` display field inside the existing closed direct base-slide list. It does not rename a trigger identity, rewrite references, or change runtime action semantics.

## Eligibility and reference guard

- The entire list must satisfy `trigger-ordering-source-contract.md` and the selected trigger must have an already-present, nonblank `name` attribute. Adding a missing attribute remains unsupported.
- The current name must be distinct within the direct list. Every effective XML part is scanned outside the selected trigger subtree; any attribute or text node whose complete value equals that name blocks editing. StoryCanvas does not guess whether another occurrence is a label or a reference.
- The proposed name is trimmed, contains 1–255 valid XML characters, has no control characters, and is distinct from sibling trigger names under case-insensitive comparison.

## Exact lexical edit and editor behavior

Only the existing `name` attribute value is patched. The trigger GUID/type, data action/subtype/event/enabled fields, slide/scene target, empty condition list, source position, siblings, package parts and unknown project data remain unchanged. A same-name edit is a no-op that preserves Redo. One accepted edit is one Undo action; Save Copy/reopen retains it and Undo restores exact original slide bytes.

The Triggers pane adds an accessible **Rename...** action and dialog. It loads the selected stored name, validates input without discarding it, resolves editor drafts before opening, rechecks source ownership at acceptance, retains selection by trigger identity, and reports failures through the existing error banner.

## Deferred validation

Focused source cases cover exact escaped lexical replacement, model refresh, Save Copy/reopen, no-op/Undo/Redo, blank/control/length/duplicate rejection, a matching external XML value guard, missing-name rejection and invalid-list atomicity. A routed WPF case covers accessibility, correct selection, exact field mutation and cleanup. This runtime has no .NET/Windows toolchain, so compilation, full regression, actual-editor inspection and disposable Storyline 360 acceptance remain **UNTESTED**.
