# SCORM 1.2 resume-enabled output plan — UNTESTED SOURCE

`StoryScorm12Packaging.CreateResumeOutputPlan()` accepts only the original current future-integration plan and the exact resume bootstrap rendered from it. It freshly reverifies the static source and bootstrap byte/SHA evidence, rejects reconstructed documents and requires three case-distinct collision-free reserved root paths.

The plan fixes runtime→location→resume-bootstrap order while retaining the existing output bootstrap filename, exact bootstrap size/SHA, `static-slide-location-v1` policy and true adapter/completion/resume with false score. The current no-resume output/package objects remain unchanged.

This slice writes or injects no file, changes no metadata/integrity/manifest/ZIP, executes no JavaScript/LMS call and never launches, uploads or publishes. A separate fresh writer and read-only verifier must consume this exact attestation before package capability can be promoted.

The focused PackageHistory source fixture verifies exact input provenance, script order/paths, bootstrap evidence, future policy/capability, forged bootstrap rejection and current no-resume/no-output preservation. C# compilation remains deferred.
