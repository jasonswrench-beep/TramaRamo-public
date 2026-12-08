# SCORM 1.2 resume output verifier — UNTESTED SOURCE

`StoryScorm12Packaging.VerifyResumeOutput()` independently reads one completed local resume-enabled runtime folder. It accepts no plan or writer result and therefore does not inherit writer attestations.

The verifier rejects reparse points, root or asset inventory drift, case collisions, unsafe asset names, file/aggregate size overflow, missing or extra records, BOM-bearing or malformed JSON/text, integrity mismatches and any runtime/location/bootstrap byte that differs from the exact embedded resources. It separately verifies the static manifest/assets/styles, exact accessible completion controls, local-only URL surface and runtime → location → resume-bootstrap launch order.

The v2 runtime metadata must have the exact course/source-launch evidence shape, three ordered script records with matching sizes/hashes/roles, explicit completion, no score, `static-slide-location-v1` plus `storycanvas-resume-v1`/256, and the capture→write→suspend-exit→commit→finish page-hide lifecycle. The returned capability is adapter/completion/resume true and score false.

Verification executes no JavaScript or LMS call, writes nothing, creates no package and does not publish. Focused PackageHistory source covers exact evidence, read-only hashes, separation from the no-resume verifier, unexpected/corrupt script rejection and external-script rejection. C# compilation and Windows/browser/LMS validation remain deferred.
