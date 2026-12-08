# Creation editor checks

Uses actual MainWindow controls and ObjectCreationDialog validation callbacks in WPF, with an isolated modal boundary. It checks empty-slide eligibility, busy/Story View/input guards, new selected source objects, cancel/retry, stable Undo/Redo, layer ownership, source Save Copy/reopen and arranged captures. It does not inject OS input or certify native Storyline. Builds run serially against the same final app/Core as the release reports.
