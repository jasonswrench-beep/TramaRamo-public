# SCORM 1.2 resume manifest — UNTESTED SOURCE

`StoryScorm12Packaging.RenderResumeManifest()` accepts only an original separately attested resume package plan, independently reverifies the runtime folder and requires exact plan identity, title, launch, files and adapter/completion/resume-true, score-false capability.

It emits deterministic no-BOM UTF-8 SCORM 1.2 content-package XML with the retained manifest/organization/item/resource identities, one `adlcp:scormtype="sco"` launch resource and the exact verified resume-output file order. It cannot consume a no-resume plan, and the existing no-resume renderer cannot consume a resume plan.

Rendering writes no manifest or archive, executes no content or LMS call and does not upload or publish. Focused PackageHistory source parses the result, verifies byte/hash evidence, namespace/classification/launch/file order, cross-provenance rejection and no-write behavior. C# compilation, local XSD/conformance validation and Windows/browser/LMS tests remain deferred.
