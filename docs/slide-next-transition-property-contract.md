# Guarded next-slide transition-use property

`CanEditSlideNextTransitionUse()` and `SetSlideUsesNextTransition()` map only one existing direct unqualified `useNextTrans` attribute on a current same-project regular slide. The source value must be exactly `true` or `false`; missing, invalid, qualified, duplicate-local, foreign and stale ownership remain read-only.

`StorySlide.UsesNextSlideTransition` projects the stored flag without interpreting a transition type, duration or playback result. A successful action lexically changes only that attribute, retains surrounding source and unknown project data, refreshes the slide model and is one exact Undo/Redo step. Setting the stored value again is a no-op that preserves Redo. Save Copy/reopen retains the exact result while the original `.story` source stays untouched.

The editor exposes one accessible **Use stored next-slide transition** checkbox only outside Story View when the Core capability succeeds and there are no unapplied editor drafts. It loads the exact stored value, states that type/duration/playback are untouched, reacquires and revalidates the current slide, applies one Core action and refreshes the same slide/control state. A blocked route restores the current model value.

This slice does not create or edit a transition element, select effects, change timing, execute preview playback, alter other slide settings or publish output. Guide printed 47–48/PDF 65–66 was reread within the already reviewed transitions section.

Focused PackageHistory source covers exact true-to-false output, refreshed projection, Save Copy/reopen, Undo/Redo/no-op, missing/invalid/qualified/duplicate-local/foreign rejection and package/history purity. Focused NewProject WPF source checks accessibility, routed true-to-false refresh and exact Undo/control restoration. Both are authored but uncompiled because this runtime has no .NET/Windows toolchain. Windows promotion must compile serially with shared compilation disabled, inspect the actual editor and compare disposable native open/separate-save/close/reopen behavior before interpreting transition playback.
