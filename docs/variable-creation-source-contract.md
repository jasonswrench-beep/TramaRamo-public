# Mapped project-variable creation — isolated 0.24

This increment follows the guide's variable management workflow (printed pages 193–196 / PDF pages 211–214) and extends the already mapped Text, Number and True/False default forms. It creates an independent project variable only; it does not add a trigger, condition, reference, random range or runtime evaluation behavior.

## Closed root-list ownership

- `story/story.xml` must have exactly one direct `varLst` in the story namespace with no non-namespace attributes and fewer than 256 direct records.
- Every existing direct child must be a leaf `var` with a nonblank distinct name and distinct nonzero D-format `g` and `verG` values. Existing built-in, random and otherwise opaque variable attributes remain source-owned; StoryCanvas only requires enough list ownership to append without colliding.
- The new name is trimmed, begins with an ASCII letter, contains only ASCII letters/numbers, is at most 64 characters, and is unique case-insensitively across the whole list.
- Text defaults contain at most 4096 valid XML characters. Number defaults normalize to one finite invariant round-trip representation. True/False defaults normalize to lowercase `true` or `false`.

The new leaf record contains fresh project-wide unused `g` and `verG` identities, `dataType="string"`, `"number"` or `"bool"`, the normalized `val`, `type="user"`, `isRandom="false"` and `defaultEmptyIfZero="false"`. The identity allocator checks all effective project XML attribute/text values. The factory changes only `story/story.xml`; no relationship, content type, media, font, theme or style dependency is created.

## Editor and exact history

The Data tab adds an accessible **New...** action and dialog with name, type and default controls. Invalid input stays in the dialog for correction. Acceptance rechecks list ownership, appends one complete record, refreshes the variable model and selects the created value. One accepted creation is one Undo action; Undo removes the complete record, Redo restores it and Save Copy/reopen retains it. Original `.story` files are never overwritten.

## Explicit limits

Random numbers, blank-number semantics, built-in/interaction-owned creation, variable deletion, reference rewriting, trigger/condition creation, runtime evaluation and more than 256 records remain outside this contract. Existing unknown variable attributes are retained but never copied into a new record.

## Deferred validation

Focused source cases cover all three types, normalization, XML escaping, fresh distinct identities, append order, Save Copy/reopen, exact three-step Undo, invalid names/defaults, case-insensitive collision, list/identity ambiguity and the 256-record limit. A routed WPF case covers accessible dialog fields, selection, exact emitted ownership fields and Undo cleanup. This runtime has no .NET/Windows toolchain, so compilation, full regression, actual-editor inspection and disposable Storyline 360 acceptance remain **UNTESTED**.
