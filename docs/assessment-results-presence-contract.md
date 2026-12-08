# Results-interaction presence inventory (isolated, untested)

This increment identifies only direct results-interaction presence. It does not interpret or execute a results slide.

## Workflow basis

E-Learning Uncovered printed pages 255–263 (PDF 273–281) shows that a results slide can aggregate questions or other results slides and separately configures graded/survey/blank/combined form, pre-check/knowledge-check/final-assessment type, included questions, timer, passing score, viewed-question policy, review/retry, success/failure layers, submit trigger and LMS tracking. Retained StoryCanvas corpus evidence independently records the native direct object kind `rsltsIntr` on assessment sources, but does not close any of those semantic fields.

## Closed presence boundary

`GetAssessmentResultsPresenceInventory()` returns a record only for a unique valid-GUID direct top-level base-slide `rsltsIntr` source that resolves exactly once to the same current-project base-slide object model. It retains slide part/identity/name/scene, interaction identity/name, exact source kind and zero-based direct `shapeLst` source order.

Grouped, layer-owned, malformed, duplicate or ambiguously modeled owners are omitted. More than 32 results owners on one slide or more than 4,096 accepted records rejects the bounded inventory. Duplicate interaction GUIDs across slides are all omitted. Ordinary object inspection and all unknown bytes remain available and preserved.

## Deliberate limits

Presence does not classify graded, survey, blank or combined results; pre-check, knowledge check or final assessment; source questions/results; score/pass variables; timer; viewed-question policy; review/retry; success/failure layers; submission; LMS tracking; completion or pass/fail state. The inventory has no authoring or preview path and changes no package bytes or Undo/Redo history.

The focused PackageHistory source fixture covers exact identity/source order, duplicate/grouped/malformed/layer rejection and package/history purity. This source is **UNTESTED** because the current runtime has no .NET/Windows toolchain. Windows follow-up must compare emitted owners with retained real `rsltsIntr` XML and native Results views before any semantic field is introduced.
