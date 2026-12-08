# Existing user-variable default contract — isolated 0.24

This increment begins the guide's variable-management workflow from PDF pages 211–214/printed pages 193–196. The guide permits editing a variable's name and default but not its type. StoryCanvas first implements the lower-risk default-value half: it changes one existing mapped user variable while preserving its name, type, identities and every reference.

## Supported source

- `story/story.xml` has one direct variable list in the story namespace, with unique case-insensitive variable names.
- The target is one direct, empty `var` element with explicit `name`, `dataType`, `val` and `type="user"` fields plus distinct, unique, nonzero unqualified `g` and `verG` identities.
- Text uses native `string` or `text`, Number uses `number` or `num`, and True/False uses `bool` or `boolean`. The stored data-type token is never rewritten.
- Built-in, interaction-owned, qualified-identity, duplicate-name/identity, unknown-type, random-number and `defaultEmptyIfZero` sources remain read-only. Random ranges and blank-number semantics need their own source contract.

## Value rules

- Text defaults retain the exact entered text, including an empty value, up to 4096 XML-valid characters.
- True/False accepts only `true` or `false`, case-insensitively, and stores the native lowercase token.
- Number accepts a finite invariant numeric value and stores a canonical round-trip representation. The WPF dialog also accepts the current Windows decimal separator and converts it to invariant package form.
- Invalid values reject before mutation. Applying the existing normalized value is a no-op that preserves Redo.

## Preservation and history

- Only the target variable's existing `val` attribute is patched lexically. Variable name, type, `g`/`verG`, random metadata, ordering, sibling variables, triggers, conditions, text references, unknown attributes and every other package part remain byte-preserved.
- One accepted default change is one Undo action. Undo restores the exact original `story/story.xml` bytes; Redo reapplies the default. Save Copy/reopen must retain the new value. The original `.story` file is never overwritten.
- The Data tab lists all stored variables but offers editing only for eligible user variables. The editor explains that names, types, identities and references remain unchanged.

## Deferred acceptance

Focused Core source cases cover text/number/True-False defaults, exact lexical preservation, Save Copy/reopen, Undo/Redo/no-op and built-in/random/unknown/duplicate/invalid rejection. A routed WPF case covers Data-tab selection, dialog validation, accessibility, exact Undo and refreshed models. This runtime has no .NET/Windows toolchain, so compilation, execution, live editor review and native Storyline 360 acceptance are explicitly **UNTESTED**. The checked 0.24 parent binaries/reports and accepted 0.23 checkpoint remain unchanged.
