# Guarded unused project-variable deletion — isolated 0.24

This increment removes one complete mapped user-variable record only when StoryCanvas can prove that its name, main GUID and version GUID are unused everywhere else in effective project XML. It follows the guide's variable management workflow (printed pages 193–196 / PDF pages 211–214) without attempting reference rewriting.

## Eligibility and reference guard

- The selected record must satisfy the existing default-editing contract: one distinct named `type="user"` Text, Number or True/False leaf with distinct nonzero `g`/`verG`, a direct stored default, nonrandom behavior and no blank-number semantics.
- Built-in, interaction-owned, random, unknown-type, malformed, duplicate-name/identity and otherwise unmapped records remain read-only.
- Every effective XML attribute and text node outside the selected record is scanned for the main/version GUIDs and for the variable name. GUID matching is case-insensitive source-reference matching; name matching is deliberately conservative and case-insensitive. Any occurrence blocks deletion.

## Exact removal and history

The complete raw `var` element is removed with one lexical structural splice. Its name, type, default, identities and flags disappear together. Sibling records and order, the root list, unknown project data, package parts, relationships and content types remain source-owned. One accepted deletion is one Undo action. Undo restores exact original bytes and list position, Redo removes the same record again, and Save Copy/reopen retains the deletion. Original `.story` files remain untouched.

The Data tab adds an accessible **Delete unused** action for the selected eligible variable. The action resolves pending editor drafts, rechecks references at the mutation boundary, refreshes the list and reports blocked cases through the existing error banner.

## Deferred validation

Focused source cases cover exact complete-record removal, sibling preservation, Save Copy/reopen, exact Undo/Redo, built-in/random rejection and independent name/main-GUID/version-GUID/text reference guards. The routed WPF creation case now also deletes the newly created unused Number value, checks accessible eligibility and proves exact deletion Undo before creation cleanup. This runtime has no .NET/Windows toolchain, so compilation, full regression, actual-editor review and disposable Storyline 360 acceptance remain **UNTESTED**.
