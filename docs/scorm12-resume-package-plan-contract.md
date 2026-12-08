# SCORM 1.2 resume package plan — UNTESTED SOURCE

`StoryScorm12Packaging.CreateResumePackagePlan()` independently verifies a completed resume-enabled runtime folder, then creates detached SCORM 1.2 SCO package metadata over its exact ordered files.

The plan is accepted only for `index.html`, explicit completion, `static-slide-location-v1`, adapter/completion/resume true, score false, a valid retained course identifier and the closed file-count/path/case-collision boundary. Course, manifest, organization, item and resource identities are derived deterministically from the verified output; the verified title is retained for both source and course title.

Planning writes no manifest or archive, executes no content or LMS call and does not upload or publish. It has a separate provenance table from both the validated no-resume package plan and the static-asset package plan, so those paths cannot be silently promoted to resume support.

Focused PackageHistory source covers exact identity, file evidence, capability and no-write behavior. Manifest/archive rendering, C# compilation and Windows/schema/browser/LMS validation remain separate.
