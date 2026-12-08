# Specific timeline-end slide-trigger creation — isolated 0.24

This increment extends the proven relative trigger factory to one explicit destination slide. The independent navigation corpus establishes the stored form as `jumpToSlide` / `spec` with the destination GUID in `data/slide/@jumpG`, an empty `scene`, and no relationship or content-type addition. The guide workflow remains printed pages 165–166 / PDF pages 183–184.

## Ownership and target guard

- The source is the current base slide and must pass the complete direct-list contract in `relative-trigger-creation-source-contract.md`, including the 64-action cap.
- The destination must be a current slide object from the same open project, have a nonzero D-format GUID, and be singly owned by one mapped regular source scene. Question-bank, unassigned, ambiguous, removed and foreign-project slide models reject.
- The new block is an enabled unconditional `jumpToSlide` / `spec` action with `event="OnEnd"`, the exact destination GUID in the otherwise empty `slide`, an empty `scene`, and an empty `condLst`. It appends after existing direct actions.
- Creation replaces only the existing source slide part. It does not copy destination content, add a media/font/theme/style dependency, create a package relationship, or alter content types.

The identity allocator retains the project-wide collision guard. The display name is `Jump to <destination name> when timeline ends`, with normalized whitespace, a bounded destination label and a numeric suffix on list-local collision. The target GUID remains the sole navigation identity; renaming or moving the destination slide does not rewrite this action.

## Editor and history

An accessible **Add jump...** action opens a destination dialog containing only eligible project slides. Cancellation changes nothing. Acceptance revalidates both source and target, appends one complete block, selects it, and commits one Undo action. Save Copy/reopen resolves the same explicit target; Undo removes the whole block and Redo restores it. Original `.story` files remain untouched.

## Deferred validation

Focused source cases cover same-project ownership, exact `spec` fields, resolved navigation, collision-safe identity/name allocation, Save Copy/reopen, exact Undo and foreign-project rejection. A routed WPF case covers the accessible dialog/control, target selection, emitted XML and cleanup. This runtime has no .NET/Windows toolchain, so compilation, full regression, actual-editor review and disposable Storyline 360 open/separate-save/close/reopen acceptance remain **UNTESTED**.
