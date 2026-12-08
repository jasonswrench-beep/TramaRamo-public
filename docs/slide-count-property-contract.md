# Guarded slide-count inclusion property

`CanEditSlideCountInclusion()` and `SetSlideIncludedInCount()` map only one existing direct unqualified `includeInSlideCounts` attribute on a current same-project regular slide. The source value must be exactly `true` or `false`; missing, invalid, qualified, duplicate-local, foreign and stale ownership remain read-only.

`StorySlide.IsIncludedInSlideCount` projects the stored flag without claiming that StoryCanvas currently implements or renumbers a learner player menu. A successful action lexically changes only that attribute, retains surrounding source and unknown project data, refreshes the slide model and is one exact Undo/Redo step. Setting the stored value again is a no-op that preserves Redo. Save Copy/reopen retains the exact result while the original `.story` source stays untouched.

The editor exposes one accessible **Include in stored slide count** checkbox only outside Story View when the Core capability succeeds and there are no unapplied editor drafts. It loads the exact stored value, names the untouched menu/review/advance/revisit boundary, reacquires and revalidates the current slide, applies one Core action and refreshes the same slide/control state. A blocked route restores the current model value.

This slice does not renumber StoryCanvas slides or change `hideToc`, `showInReview`, `advMode`, `resetMode`, revisit/navigation behavior, scene order, player settings or publication output. Guide printed 50/PDF 68 was reread within the already reviewed slide-properties section.

Focused PackageHistory source covers exact true-to-false output, refreshed projection, Save Copy/reopen, Undo/Redo/no-op, missing/invalid/qualified/duplicate-local/foreign rejection and package/history purity. Focused NewProject WPF source checks accessibility, routed true-to-false refresh and exact Undo/control restoration. Both are authored but uncompiled because this runtime has no .NET/Windows toolchain. Windows promotion must compile serially with shared compilation disabled, inspect the actual editor and compare disposable native open/separate-save/close/reopen behavior before mapping other slide properties.
