# Closed slide advance-mode contract (isolated 0.24 source, untested)

`CanEditSlideAdvanceMode()` and `SetSlideAdvancesAutomatically()` map only one existing direct unqualified `advMode` attribute on a current same-project regular slide. The source value must be exactly `user` or `auto`; missing, invalid, qualified, duplicate-local, foreign and stale ownership remain read-only.

`StorySlide.AdvancesAutomatically` projects whether the stored value is `auto`. A successful action lexically changes only that attribute between `user` and `auto`, retains surrounding source and unknown project data, refreshes the slide model and is one exact Undo/Redo step. Setting the stored mode again is a no-op that preserves Redo. Save Copy/reopen retains the exact result while the original `.story` source stays untouched.

The Slide Properties panel exposes this capability through one accessible checkbox. It is enabled only outside Story View when the current slide still satisfies the closed source contract and no editor drafts are pending. The route restores stored state when blocked, resolves drafts, reacquires and revalidates the current slide, applies one Core action, refreshes the same selection and reports the exact boundary.

This action does not create, change or evaluate timing triggers. It does not execute preview/player navigation, infer the time at which an automatic advance occurs, change transition type/duration/use, or alter menu, review, count, revisit, layer, trigger, player or publication data. Guide printed 50/PDF 68 was reread for the authoring workflow; the exact `advMode=user/auto` source evidence remains the closed implementation authority.

Focused PackageHistory source covers exact lexical output, model refresh, no-op/Undo/Redo, Save Copy/reopen and rejection without mutation. Focused NewProject WPF source covers accessible routing, `user` to `auto`, exact Undo and control refresh. Windows compilation, actual-editor inspection, independent preview behavior and native Storyline comparison remain required before `[x]` promotion.
