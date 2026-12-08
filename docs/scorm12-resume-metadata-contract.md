# SCORM 1.2 resume runtime metadata — UNTESTED SOURCE

`StoryScorm12Packaging.RenderResumeRuntimeMetadata()` accepts only the original current resume-output plan, freshly reverifies its source and emits deterministic no-BOM `storycanvas-scorm12-runtime-v2` JSON with exact byte count/SHA-256.

The closed document retains course/source-launch evidence; runtime, location and bootstrap paths/sizes/hashes in execution order with explicit roles; accessible explicit-completion control/status identity; `score="none"`; canonical `static-slide-location-v1`/`storycanvas-resume-v1`/256-slide evidence; and the capture→write→suspend-exit→commit→finish page-hide lifecycle.

Rendering writes no file and changes no current output/package. Reconstructed/forged plans reject. The focused PackageHistory source fixture parses and verifies exact bytes/hash/schema/script roles/order/resume/no-score/no-write evidence. A fresh writer and independent verifier remain required before capability promotion.
