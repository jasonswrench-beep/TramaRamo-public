# Synthetic object-activation Number Add Literal contract (isolated, untested)

This increment evaluates explicit transient object-activation observations against caller-supplied synthetic rules. It remains independent of stored trigger XML and does not mutate a preview session.

## Workflow basis

E-Learning Uncovered printed pages 165–166 (PDF 183–184) establishes object trigger ownership and top-to-bottom action order. Printed pages 198–201 (PDF 216–219) distinguishes the Number Add operator and literal value source. Printed pages 369–372 (PDF 387–390) requires keyboard-accessible interactive elements and documents Enter activation for buttons. These sections support a source-specific synthetic rule for an explicitly observed mouse-primary or keyboard-Enter activation. They do not prove native package hookup, conditions, other operators, hover, focus-order storage, state/layer execution or revisit policy.

## Pure evaluator boundary

`StoryPreviewSyntheticObjectNumberAddEvaluator` captures only:

- distinct mapped slides and one unambiguous visible, top-level, editable base object with a valid GUID, finite timeline interval and non-container ownership;
- mapped non-random user Number variables and their finite stored defaults; and
- caller-supplied rules identifying the exact slide part, object GUID, mouse-primary or keyboard-Enter provenance, Number variable, finite literal, optional distinct identity and non-negative source order.

Input observations must have strictly increasing activation sequences, positive nondecreasing visit sequences, one slide per visit, exact captured slide/object/name ownership, explicit focusability and hit-test eligibility, a supported provenance and elapsed time within the object's captured interval. Rule groups retain distinct increasing source order. Each accepted activation may apply multiple matching rules in source order; repeated activations with new sequence identities are valid. The combined result is limited by a 1–1,024 action budget, with at most 256 observations and 256 rules.

Starting Number state must contain every captured variable exactly once with finite values. Results return a detached read-only Number dictionary and ordered changes retaining activation/visit/provenance, object, variable, before/literal/after and rule identity/order. Invalid, foreign, inaccessible, malformed, reordered, ambiguous, over-budget or non-finite input rejects before returning state.

## Deliberate non-hookup

The evaluator itself still receives no `StoryProject` stored trigger candidate and never calls `GetPreviewObjectNumberAddCandidates()`. A separate `StoryPreviewSession` adapter now captures those closed candidates, supplies provenance-specific rules to this evaluator and atomically commits a successful activation batch to detached Number state; see `preview-stored-object-number-dispatch-contract.md`. The pure evaluator still cannot drain a session, navigate, edit stored defaults, add Undo history or change package bytes. WPF hookup and native comparison remain pending.

The focused PackageHistory source fixture covers mouse/Enter provenance, multiple source-ordered actions, detached continuation, source mismatch, ownership/accessibility/timeline/visit/order/identity/type/math/budget guards and exact package/history/lifecycle purity. The source is **UNTESTED** because this runtime has no .NET/Windows toolchain.
