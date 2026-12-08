# SCORM 1.2 SCO package plan — UNTESTED SOURCE

`StoryScorm12Packaging.CreateScoPackagePlan()` begins a separate runtime-package path only after `VerifyScoExport()` freshly accepts the complete folder. The plan retains the verified directory/title/course identifier, unique prefixed manifest/organization/item/resource identifiers, exact `index.html` launch ownership and every verified file's ordinal path/size/SHA-256.

The admitted runtime boundary is exact: the local LMS adapter is present, the explicit Finish-course policy reports completion, and score/resume capabilities remain false. This independently verified runtime resource is planned as `adlcp:scormtype="sco"`; the earlier static plan remains a distinct attested `asset` object and is never relabeled.

Unsafe or case-colliding paths, missing launch evidence, unsupported identifier/policy/capability evidence and invalid file counts reject. Planning writes no `imsmanifest.xml`, directory or ZIP, executes no JavaScript, makes no LMS call and never launches, uploads or publishes content.

The focused PackageHistory source fixture verifies exact verified-runtime identity/title/file hashes, derived identifiers, `sco` classification with true adapter/completion and false score/resume capabilities, unchanged separate static `asset` classification and absence of manifest output. A dedicated SCO manifest renderer and fresh ZIP writer remain separate increments, and no conformance claim is made before local schemas plus browser/LMS test-suite validation.
