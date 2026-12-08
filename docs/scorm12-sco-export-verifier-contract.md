# SCORM 1.2 runtime-output verifier — UNTESTED SOURCE

`StoryScorm12Packaging.VerifyScoExport()` independently reads one completed local runtime-output folder. It requires a real non-root, non-reparse directory with the exact seven root files plus the direct `assets` directory; all paths are case-collision checked, hash-named assets are bounded, and the complete output is limited to 4,096 assets and 512 MiB.

Every file is read under its type-specific byte limit and retained with exact size/SHA-256. The runtime and bootstrap must be byte-for-byte identical to the embedded StoryCanvas resources. Strict no-BOM JSON parsing rejects comments, trailing commas, excess depth, duplicate/missing/extra properties and invalid types.

The verifier requires:

- complete ordinal `integrity.json` records for every other exact file;
- closed `storycanvas-scorm12-runtime-v1` source-launch, script and explicit-completion/no-score/no-resume/page-hide evidence;
- matching script paths, sizes and hashes;
- the closed static HTML manifest schema, bounded canvas/slides/objects and exact declared physical asset size/hash inventory;
- one semantic initially disabled **Finish course** button, one polite status target and one exact runtime-before-bootstrap script pair;
- only local stylesheet/slide-anchor/asset/script URLs, with event attributes, active external elements and meta redirects rejected;
- no external/active CSS and retained focus-visible/reduced-motion safeguards.

The result is detached folder/course/title/launch/policy/runtime/file evidence only. Verification executes no script, repairs or changes no file, does not open a browser, does not classify the folder as a conformant SCO/PIF, creates no manifest or ZIP, and never uploads or publishes content.

The focused PackageHistory source fixture verifies valid writer output, identity/policy/runtime/inventory evidence, unexpected-file rejection, exact-script damage rejection and a deliberately re-integritied external-script launch rejection. C# compilation, filesystem race checks and independent browser/LMS validation remain deferred until Windows returns.
