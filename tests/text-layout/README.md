# Computed text style and edit synchronization checks

Run `dotnet run --project tests/text-layout/TextLayoutChecks.csproj` from the StoryCanvas directory. Optional arguments are the Coronavirus project path and a fresh output directory. The default source is the user's Coronavirus backup; default outputs use a private temporary directory.

The November 21, 2026 run passed **178 assertions**. The actual regression is `story/slides/slide27.xml`, title object `f5f97f28-7033-481d-ab29-111ddcf905bf`. Its authored span has no explicit style; its matching `fmtText` span supplies Articulate Extrabold at 24 points.

Checks cover XML-sensitive Unicode text and line breaks, in-memory styles, Save Copy/reopen, Undo/Redo, repeated and empty edits, synchronized authored/formatted/plain text, exact preservation of other formatted XML, unknown style attributes and child elements, and unchanged source hashes. Independent fixtures check stale cache text, different block topology despite matching flattened text, rich text without a cache, and plain labels.

Package inspection uses standard ZIP/XML APIs and separate raw markup extraction. Raw comparison preserves line endings because ordinary XML parsing normalizes literal CRLF. Test-created `.story` copies are removed after successful checks; the small JSON result remains in the selected output directory. Original projects are never edited.
