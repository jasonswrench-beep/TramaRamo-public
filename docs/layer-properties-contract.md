# Existing-layer name and properties contract

A current owned slide plus nonempty layer GUID resolves one native sldLayer under a unique list. Only regular Layer presentation with no nonempty localized name mirrors and complete mapped Boolean fields is eligible. Duplicate/foreign/stale IDs, missing or conflicting Hide Base flags, feedback/Dialog types and ambiguous timelines reject. No unknown field is synthesized.

GetLayerProperties reads name, stop/hide-other, paired hideAllInheritable+tmProps.hideAll, hideEnd, pause and modal/prevent-clicks. SetLayerProperties validates a unique1–255-character XML name and patches only changed attribute values. Unrelated lexical source, content, IDs, source references, layout/theme/resources, seeking/revisit, duration and unknown extensions retain their bytes. One transaction owns all changed flags/name; no-op preserves history/Redo; failures roll back the entire operation.

The actual WPF properties dialog displays current settings, validates names, applies one source action and retains layer selection. Cancel does not consume object/slide-name drafts. Draft cancellation, map/busy/pointer guards and duplicate names cannot partly mutate source. Save/reopen and Undo/Redo are checked, including content on the layer, original-course created layers and minimum-size layout. Six new Core fixtures and six new WPF scenarios extend the existing layer suites.

Native360 opened an authored Updated details layer, displayed all five configured checkbox values, saved to a separate file, closed and reopened the same settings/text/timing. The independent Python ZIP/XML inventory and unchanged authored-file SHA are recorded in native-layer-properties-v020-results.json, tied to the final Core hash. Font units/default/cache metadata are normalized by native; exact rendering/playback is not certified.

Guide reviewed: printed152–154/PDF170–172. Seeking/revisit, Dialog presentation, screen-reader label/description source changes, generalized feedback layer settings, layer order/duplicate/delete and states remain separate contracts.
