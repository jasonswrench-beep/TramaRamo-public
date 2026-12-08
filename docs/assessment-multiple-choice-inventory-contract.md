# Multiple-choice assessment inventory contract (isolated, untested)

This first assessment increment is a bounded read-only inventory. It does not edit questions or execute grading.

## Workflow basis

E-Learning Uncovered printed pages 219–227 (PDF 237–245) separates graded, survey and freeform families, then describes standard multiple choice as ordered choices using radio selection with one correct answer. It also says multiple-choice/word-bank forms may contain up to ten choices and distinguishes multiple response by checkboxes. The retained Sample Quiz Module renderer evidence independently identifies direct `multiChoiceIntr` logical containers with ordered `childLst/g` references and radio controls whose labels are projected from their actual source/state ownership.

Neither the guide nor the retained renderer report proves where correctness, points, feedback, attempts, branching or graded-versus-survey family is safely owned in package XML. This inventory therefore reports `Family = Unresolved` and exposes no scoring fields.

## Closed source boundary

`GetAssessmentQuestionInventory()` returns a multiple-choice form candidate only when:

- a base slide has one direct source `shapeLst` and a distinct valid-GUID top-level `multiChoiceIntr` owner projected as a logical visual container;
- that owner has one attribute-free direct `childLst` containing two through ten distinct ordered, text-only GUID references;
- every reference resolves exactly once to a distinct direct top-level `radio` source and exactly one base-slide radio model from the same slide/part;
- every projected answer label is nonblank and bounded; and
- explicit initial state is empty, `Normal` or `Selected`, with no more than one initially selected answer.

The returned detached records retain slide/scene identity, interaction identity/name/source kind, `MultipleChoice` form, unresolved family, and each referenced answer's object identity/name, projected label, source order and explicit initial-selection flag. Unreferenced radio controls are not answers.

Duplicate/missing references, grouped or layer ownership, wrong control kind, unknown list metadata/state, ambiguous identities, more than ten choices or multiple initial selections omit the candidate. Ordinary slide/object inspection remains available and all unknown source bytes are preserved.

## Deliberate limits

This contract does not expose question prompt ownership, graded/survey/freeform classification, correctness, points, partial credit, shuffle, attempts, feedback, branching, banks, results, scoring or preview execution. It does not write XML, update models, add Undo history or change package bytes.

The focused PackageHistory source fixture covers ordered identity/labels/selection, unreferenced-control exclusion, duplicate/missing/wrong-kind/grouped/unknown-state/list-metadata rejection and exact package/history purity. This source is **UNTESTED** because the current runtime has no .NET/Windows toolchain. Windows follow-up must compile it, run it against retained Sample Quiz Module 1/5/6 sources, compare exact native XML ownership and inspect the editor before expanding the form taxonomy.
