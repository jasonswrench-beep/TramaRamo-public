# Accessible HTML player writer contract

Status: `[~]` implemented in isolated UTF-8 Core/test source; C# compilation, Windows filesystem failure injection and browser/assistive-technology validation are deferred.

## Fresh local transaction

- Writing accepts only an exact current-process-attested player plan and independently reverifies the strict static source folder before and after staging.
- The destination must be new, have an existing parent and be separate from—not equal to, inside, or containing—the static source. Output is built below an unpredictable owned sibling staging directory.
- Every declared source file is reread against retained size/SHA-256 before copying. Output files use `CreateNew`, bounded exact bytes and disk flush.
- Only the new launch document gains one `role="group"` with native Previous/Next buttons and a polite status paragraph, plus one local `storycanvas-player.js` reference. CSS gains native control sizing, disabled state and visible-focus styling.
- Exact embedded runtime bytes are written unchanged. `player-policy.json` retains title/slide count, static→interactive classifications, runtime evidence, control identities/labels/roles, behavior flags and complete original source-file evidence.
- `integrity.json` is regenerated over the complete new output except itself, in ordinal path order. The final directory is committed with one atomic rename; failure removes only owned staging.
- The static source remains script-free and independently verifiable. No browser is opened and no output is packaged, uploaded or published.

The source fixture checks closed output inventory, exact native controls/status/local script/focus CSS, byte-identical runtime, parsed policy fields, every regenerated integrity size/hash, unchanged static source and forged/repeat rejection. A standalone interactive-folder verifier remains required.
