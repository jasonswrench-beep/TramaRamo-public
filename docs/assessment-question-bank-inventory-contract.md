# Question-bank membership inventory contract (isolated, untested)

This increment exposes already-mapped question-bank membership as detached read-only records. It does not create, edit, draw or execute a bank.

## Workflow basis

E-Learning Uncovered printed pages 250–254 (PDF 268–272) defines a question bank as a named ordered group of project-internal question and non-question slides, separate from ordinary story slides. It distinguishes bank membership/order from the later draw placeholder, randomization, inclusion weight and locking behavior. Existing StoryCanvas course-graph checks already preserve source `bankLst/scene/sldIdLst` ownership and stored slide order.

## Closed model boundary

`GetAssessmentQuestionBankInventory()` reuses only source-backed `StoryScene` models already marked `IsQuestionBank`, their mapped slide sequence and `GetAssessmentQuestionInventory()` results. A bank is returned only when:

- bank identity is one distinct non-empty GUID owned by the current project, with a nonblank mapped name;
- the bank has at most 10,000 uniquely owned current-project slides with distinct part names and non-empty GUID identities; and
- any attached closed question candidates carry the exact bank-slide identity.

Records retain bank identity/name and every member slide's part, identity, display name and zero-based source order. Each slide carries all already-mapped closed question candidates for that part. An empty `MappedQuestions` list means only that no closed candidate was mapped; it is not a claim that the slide has no assessment behavior. Empty source banks remain visible as empty membership records. The total bank count is bounded at 1,024.

Duplicate/foreign/malformed bank or slide identities and cross-bank duplicate part ownership omit the affected bank. Ordinary scene/slide models and all unknown source bytes remain preserved.

## Deliberate limits

The inventory does not infer bank draw placeholders, copy/move provenance, randomization, selection counts, Include in Shuffle weights, locks, attempts, feedback, results or scoring. It exposes no rename/reorder/create/delete control and changes no package bytes or Undo/Redo history.

The focused PackageHistory source fixture covers one ordered bank with a mapped multiple-choice slide plus a non-question instruction slide, exact empty mapped-question semantics, duplicate-bank/malformed-slide rejection and package/history purity. This source is **UNTESTED** because the current runtime has no .NET/Windows toolchain. Windows follow-up must compare the records with retained real question-bank projects and native Question Bank views before authoring or draw behavior is added.
