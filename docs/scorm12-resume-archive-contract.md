# SCORM 1.2 resume archive writer — UNTESTED SOURCE

`StoryScorm12Packaging.WriteResumeArchive()` accepts only the separately attested current resume package plan. It renders and re-renders the dedicated manifest around the write, re-reads every exact verified source file by size/SHA-256, and refuses an existing, non-`.zip`, missing-parent, reparse-traversing or source-contained destination.

The writer creates one owned sibling staging file, stores `imsmanifest.xml` first followed by the exact verified plan order, uses fixed 1980-01-01 timestamps, zero external attributes and no compression, flushes the complete archive to disk, independently verifies every staged entry and the whole-file hash, then performs a no-overwrite atomic move. Failure cleans only the owned staging file.

Repeated writes to distinct fresh paths are byte deterministic. The writer cannot consume a no-resume plan, and the existing no-resume writer cannot consume a resume plan. It does not launch, upload or publish the course and is not claimed as a conformant PIF until local schemas and independent conformance/LMS checks are present.

Focused PackageHistory source covers exact bytes/order/timestamps/hash, repeat determinism, provenance/forgery/existing-destination rejection, unchanged runtime source and staging cleanup. C# compilation, filesystem failure injection, XSD/conformance and Windows/browser/LMS validation remain deferred.
