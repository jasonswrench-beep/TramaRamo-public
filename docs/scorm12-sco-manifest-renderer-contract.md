# SCORM 1.2 SCO manifest renderer — UNTESTED SOURCE

`StoryScorm12Packaging.RenderScoManifest()` accepts only the original separately attested verified-runtime SCO package plan. It freshly reruns the standalone runtime-folder verifier and requires exact folder/course/title/identifier/launch/file evidence plus true LMS-adapter/completion and false score/resume capabilities before rendering.

The deterministic no-BOM UTF-8 XML uses the SCORM 1.2 IMS/ADL namespaces and local schema locations, metadata, one default organization/item, one `webcontent` resource with `adlcp:scormtype="sco"`, exact `index.html` launch and every verified runtime-output file in ordinal order. The returned document includes exact byte count and SHA-256.

This is distinct from the static `asset` manifest attestation. Forged/cloned/reclassified/stale SCO plans reject, and rendering does not change the earlier static plan. It writes no `imsmanifest.xml` or ZIP, executes no content, starts no LMS session and never launches, uploads or publishes anything.

The focused PackageHistory source fixture parses the rendered XML and verifies exact bytes/hash, `sco` classification, launch/file order, no-write boundary, forged classification rejection and unchanged static `asset` plan. Local XSD validation, fresh SCO archive writing and browser/LMS conformance tests remain separate.
