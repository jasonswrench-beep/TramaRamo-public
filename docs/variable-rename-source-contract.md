# Unused user-variable rename contract — isolated 0.24

This increment continues the guide's variable-management workflow from PDF pages 211–214/printed pages 193–196. It renames only one existing mapped user variable that has no observed project XML reference. It deliberately does not attempt to rewrite triggers, conditions, displayed text, unknown metadata or embedded expressions.

## Closed eligibility

- The variable must satisfy the existing direct user-variable/default ownership contract: one direct `var`, unique name and distinct unique unqualified `g`/`verG` identities in one mapped project variable list.
- The current name must be unique case-insensitively. The proposed name is trimmed, begins with an ASCII letter, contains only ASCII letters and digits, and is at most 64 characters. It must not collide case-insensitively with another project variable.
- Every effective XML part is scanned before mutation. Outside the target declaration's own `name`, `g` and `verG` attributes, any occurrence of the current/proposed name or either owned identity blocks rename. This intentionally favors preservation over inferred reference rewriting.
- Built-in, interaction-owned, random, empty-if-zero, unknown-type, qualified/duplicate identity and otherwise ambiguous sources remain read-only through the shared mapped-variable resolver.

## Mutation and preservation

Only the existing `name` attribute is patched lexically. Type, stored default, identities, variable order, siblings, triggers, conditions, text, unknown fields and every other package part remain unchanged. Applying the exact current normalized name is a no-op after the same unused-variable proof, preserving Redo. One accepted rename is one Undo action; Save Copy/reopen and Redo retain the new name, while Undo restores exact source bytes.

The Data tab exposes a separate **Rename unused...** action with an accessible dialog. The action resolves drafts first, rereads the current model, preserves selection under the new name, refreshes the variable list and reports guarded failures without partial changes.

## Deferred validation

Two focused Core cases cover exact lexical rename, save/reopen, Undo/Redo/no-op, type/default preservation, collisions, invalid names, name/identity reference guards and rejection without history. The routed WPF variable scenario now also covers button eligibility, accessible dialog input, retained selection and exact Undo. This Linux runtime has no .NET/Windows toolchain, so these additions are explicitly **UNTESTED** and must not be paired with retained 0.24 reports or binaries.
