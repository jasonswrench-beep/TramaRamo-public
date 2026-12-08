# Direct object accessibility-inclusion edit contract

Status: `[~]` implemented in isolated UTF-8 Core/editor/test source; C# compilation, Windows editor inspection and native Storyline accessibility-dialog comparison are deferred.

The action accepts exactly one current, non-inherited StoryCanvas object that resolves to one unique direct declaration in one mapped base-slide or regular-layer `shapeLst`. Its object, slide/layer, kind, identity and source declaration must agree independently with the closed accessibility inventory. Grouped, inherited, state, foreign, stale, duplicate-identity, qualified, duplicate-attribute and unknown-token sources reject atomically.

The only authored meanings are Included (`acc=true`) and Decorative/Excluded (`acc=false`). An existing unqualified exact Boolean value is changed by a lexical value patch. A missing value receives exactly one unqualified `acc` attribute at the mapped start tag. No other lexical source or package part is rewritten. Choosing the current value is a no-op; one Undo/Redo transaction restores/reapplies the exact prior or inserted source.

The Properties inspector exposes those two choices only for one currently editable direct object with no unresolved editor drafts. Missing inclusion is shown as requiring an explicit decision. Help and status text state that the action does not infer or change an accessible label, image/nontext description, alt text, focus order, caption/transcript, object name, geometry, grouping, state, timing, media, relationship or content type.

Focused source fixtures cover exact existing-value replacement, exact missing-value insertion, base-slide and layer ownership, refreshed inventory, foreign/grouped rejection, invalid target rejection and byte-exact Undo/history. Static checks resolve the accessible combo/button event handlers and automation metadata. The guide was reread at printed 369–372 / PDF 387–390, where inclusion/removal of noncritical objects remains distinct from meaningful alt text, logical keyboard/focus order, captions/transcripts and learner media controls.
