# SCORM 1.2 runtime-output writer — UNTESTED SOURCE

`StoryScorm12Packaging.WriteScoExport()` accepts only one current process-attested SCO export plan and a bootstrap rendered from that exact plan. It freshly reverifies the static folder/package attestation, launch and complete ordered file evidence, runtime bytes/hash, bootstrap bytes/hash and every fixed policy field before and immediately before commit.

The destination must be one new local directory outside the verified source, below an existing real non-reparse parent. The writer creates one unpredictable owned sibling staging directory and never overwrites an existing file or directory. Failure removes only that staging directory.

Every unchanged static file except the old integrity document is copied from freshly rechecked exact source bytes. `index.html` must be strict no-BOM UTF-8 with exactly one closing main/body and no preexisting reserved identifiers. The deterministic transformation injects:

- one semantic **Course completion** section before `</main>`;
- the planned initially disabled **Finish course** button;
- a separate `role="status" aria-live="polite"` status paragraph;
- the exact LMS adapter script followed by the exact course bootstrap before `</body>`.

The exact runtime and bootstrap bytes are written under their reserved names. A deterministic `scorm-runtime.json` retains source-launch size/hash, runtime/bootstrap size/hash and the exact explicit-completion/no-score/no-resume/page-hide policy. A new `integrity.json` inventories every other output file in ordinal order with exact byte count/SHA-256. The staged path inventory must equal the closed expected set without case collisions, and every staged record is rehashed before atomic directory rename.

The verified static source is never modified. This writer does not create `imsmanifest.xml` or a ZIP, change the static package plan from `asset`, execute JavaScript, initialize an LMS, open a browser, upload or publish a course. A separate read-only runtime-output verifier must pass before any `sco` manifest/ZIP writer can consume the folder.

The focused PackageHistory source fixture checks exact runtime/bootstrap copies, deterministic accessible launch injection and script order, runtime-policy JSON, every integrity size/hash, closed output inventory, unchanged independently reverified static source, no manifest, existing/inside-source/forged-document rejection and no source-side runtime files. C# compilation, Windows filesystem failure injection and independent browser/LMS behavior remain deferred.
