# Stored-state run formatting source contract

This increment closes the editor route to the existing `UpdateObjectStateTextStyle` run-index API. It follows the guide's state-editing workflow on PDF pages165–169/printed147–151: select one stored state, edit only that state's mapped content/formatting, and keep the initial state and other states unchanged.

## Supported target

- One selected, source-backed button state already accepted by the0.24 closed state-root contract.
- A rich-text root whose projected `StoryTextRun` indexes form a complete unique mapping to the stored rich-document `Span` sequence.
- The editor offers `All mapped runs` plus one explicit choice for every projected run. Selecting a run loads that run's current font family, size, emphasis and color. Selecting all runs shows only common values; blank or indeterminate fields preserve mixed properties.
- Apply passes `-1` for all mapped runs or the exact selected run index. The existing lexical patcher updates only changed attributes in that state's `text` document and its structurally matching `fmtText` mirror.

## Preservation and rejection

- Adjacent runs, the owning button, Normal and sibling states, state order, `initState`, geometry, fills, triggers, unknown XML and package parts remain unchanged.
- One accepted Apply is one Undo action. A no-op does not consume Redo.
- Missing, stale, out-of-range or non-unique run mappings reject before mutation. Plain state labels, choice-control inheritance, embedded state objects and theme/effect/paragraph authoring remain outside this contract.
- This source increment was authored in an isolated non-Windows runtime. The Windows0.24 binaries and reports remain the last checked candidate; compilation, routed WPF execution and native Storyline360 acceptance are deferred until Windows returns.

## Focused acceptance

- A two-run stored state proves that formatting run2 does not alter run1, sibling states or the initial state.
- Save/reopen retains the selected-run edit; Undo restores the exact original part bytes.
- The dialog exposes an accessible target selector, defaults to all mapped runs, and loads the exact selected run's values.
