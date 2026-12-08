# Independent preview object-action UI contract (isolated 0.24 source, untested)

The independent preview window now displays one explicit accessible button for each unique current-slide object that owns at least one captured closed stored `OnClick` Number Add Literal candidate. The session and UI snapshot the same bounded candidate set at window creation; more than 128 candidates remain nonexecutable rather than being partially shown.

Each button has an accessible name/help text, normal keyboard focus, visible WPF focus treatment and hit testing. Primary mouse release records `MousePrimary`; key down for Enter records `KeyboardEnter`. Both routes must pass the existing preview-session ownership, base-slide, uniqueness, visibility, timeline, focusability and hit-test guards before the already-closed atomic stored-object dispatch can update detached Number state. The control is disabled outside its mapped object's captured timeline interval.

Success refreshes the read-only transient Number list and records provenance/action count in the bounded preview log. A blocked observation or dispatch is announced in the polite live status and logged without closing the preview. Lifecycle observations remain separate. Manual navigation and the independent opt-in relative timeline-end route remain available.

These buttons are explicit controls for the closed action subset; they are not a visual rendering of native slide objects and do not establish native spatial hit testing or focus order. They do not execute conditions, Else branches, other variable operators, states, layers, media, hover/Space/touch, revisit behavior or publication. Stored defaults, project/package bytes and Undo/Redo remain unchanged.

Focused NewProject WPF source builds an exact mapped action fixture, verifies accessible control exposure, separate mouse/Enter provenance, continuing transient Number values, lifecycle/package/default/history purity and exact fixture cleanup. Windows compilation, actual focus-visible/mouse/keyboard inspection and disposable native runtime comparison remain required before `[x]` promotion.
