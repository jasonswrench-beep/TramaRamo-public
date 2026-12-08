# Authoring desktop component checks

Build serially with shared compilation disabled, then run this project with the StoryCanvas directory as its argument. Run text-authoring fixtures first; the generated fixture and the local Quiz Module 5 example are required.

The harness creates the actual WPF window and resources without automating the desktop. It exercises whole text/state-label editors, per-field and combined Apply, draft validation/rollback, alignment and simple resizing, state geometry guards, undo, save/reopen and delayed selection events. It captures an arranged client area and checks that it contains pixels. It does not establish pointer-device behavior, native pixel equivalence or native file acceptance.
