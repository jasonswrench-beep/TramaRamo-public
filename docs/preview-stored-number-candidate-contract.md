# Stored object Number Add Literal candidate contract (isolated, untested)

This increment is a read-only source adapter, not trigger execution. It follows the trigger ownership/order discussion at guide printed 165–166 (PDF 183–184), the Adjust Variable discussion at printed 198–201 (PDF 216–219), and the independently retained native record in `call-center-structure.json`.

## Accepted source

`GetPreviewObjectNumberAddCandidates()` returns a candidate only when all of these facts are explicit and unambiguous:

- the owner is one distinct direct object in the base slide's direct `shapeLst`, with a valid unique GUID, no `parentG`, no layer/state/inherited ownership and one matching current object model;
- the owner has one direct attribute-free `trigLst`, and the candidate is a direct `trig` with a distinct valid GUID, `type="user"`, no nesting/Else block and one empty direct `condLst`;
- `data` has exactly the observed enabled `OnClick` / `adjustVar` / `next` / `Unspecified` / `None` attribute set;
- optional empty `slide` and `scene` records contain no target, and one `other` record has exactly the retained native metadata fields;
- `other` specifies `op="add"`, `useVar="false"`, `useRandom="false"`, a finite `dblVal`, the observed neutral/default metadata values and no open/email/JavaScript payload;
- `varG` resolves uniquely to a mapped non-random user Number variable with a closed editable default record.

The returned view retains slide, object, variable and trigger identities, object kind/name, finite literal and the trigger's direct source-list index. Unsupported siblings are not rewritten or inferred.

## Explicit boundary

Candidates remain detached from lifecycle `StoryPreviewNumberAddRule` and the unified timeline planner. They may now be captured by a new `StoryPreviewSession` and dispatched only after the separate closed object-activation boundary has accepted an explicit accessible mouse-primary or keyboard-Enter observation for the exact current owner. See `preview-stored-object-number-dispatch-contract.md`. WPF object-event hookup, conditions, other operators and native revisit behavior remain unsupported.

Disabled/other events, conditions, Else/nesting, layer/state/group/inherited owners, other variable types, random/built-in variables, Set/subtract/multiply/divide, variable/random operands, non-finite literals, unknown metadata and ambiguous identities produce no candidate. Discovery changes no package bytes, stored defaults, transient values or Undo/Redo history.

The focused PackageHistory source case covers exact identity/order retention, a sibling navigation trigger, field/owner/type/operand rejection and package/history purity. It remains uncompiled until the Windows/.NET environment returns.
