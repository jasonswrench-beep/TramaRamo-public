# SCORM 1.2 resume output writer — UNTESTED SOURCE

`StoryScorm12Packaging.WriteResumeOutput()` accepts only the original attested resume-output plan and its exact attested v2 runtime metadata document. It freshly reverifies the static HTML source and all runtime, location, bootstrap and metadata bytes before writing and again immediately before commit.

The writer uses an owned sibling staging directory, writes only to a caller-selected fresh local destination outside the verified source, flushes every new file to disk, checks a case-insensitive collision-free closed inventory, emits a deterministic no-BOM integrity document and atomically renames the completed directory into place. Failure cleans only the owned staging directory.

The launch document retains the existing semantic static player and injects one accessible explicit-completion section plus the exact runtime → location → resume-bootstrap script order. The exact source assets remain byte-identical. The output contains no `imsmanifest.xml`; this increment does not classify, archive, launch, upload or publish a SCO and does not change the current validated no-resume output/package path.

Focused PackageHistory source covers exact script/metadata bytes, launch order, per-file integrity, unchanged source, forged metadata rejection, nested/existing destination rejection and no-manifest separation. C# compilation, filesystem failure injection and Windows/browser/LMS validation remain deferred.
