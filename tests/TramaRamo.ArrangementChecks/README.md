# Arrangement desktop component checks

Run the object-arrangement fixture generator first. Build this WPF project serially, then run it with the StoryCanvas directory argument. It uses actual app resources and controls without automating the operating system.

Checks cover stage Ctrl/Shift toggles, native extended object-list selection events, stable Timeline Shift ranges, primary/size-reference identity, disabled individual editors during multi-selection, arrangement commands, source save/reopen, selection retention through refresh and undo/redo, stage/list stacking, multiple outlines, single-object resize handles, read-only/layer boundaries, select all/clear and complete-containment marquee geometry. A client-area capture is retained for internal visual review. OS pointer and keyboard injection remain separate checks.
