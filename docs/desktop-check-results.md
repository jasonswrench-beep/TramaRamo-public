# Desktop checks, November 21, 2026

The published WPF build was launched on Windows and inspected visually and through its accessibility tree. It displayed the scene/slide browser, editable stage, object inspector and timeline for a 22-slide assessment project.

The first formatted text run was replaced with `StoryCanvas compatibility check: café & < >`. Invoking Save Copy applied the pending text change, displayed the native file picker, and saved `work/storyline-inspection/qa.story`. The application showed a saved-copy status and cleared its unsaved title marker. A fresh application process opened that saved copy and displayed the changed run, preserving the other runs in the text object.

The original assessment source was not overwritten. The saved copy is a disposable QA artifact, excluded from the deliverable. Visual review confirmed an approximate layout rather than pixel-identical Storyline rendering.

The final desktop app published successfully with no compiler diagnostics. The independent full corpus checks passed against the same final Core source; see `corpus-check-results.md`.

A separate copy was passed to the installed 64-bit Storyline executable for a native reopen check. That process exited with code `-532462766` before an editor window appeared. No conclusion about native acceptance or rejection of the edited package can be drawn from that launch failure. Native reopen and interaction/publish validation remain outstanding.
