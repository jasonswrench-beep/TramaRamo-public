# SCORM 1.2 SCO export plan — UNTESTED SOURCE

`StoryScorm12Packaging.CreateScoExportPlan()` creates one pure process-attested transformation plan from the exact current static `asset` package plan plus the exact embedded runtime document. Both inputs must be the original objects issued by StoryCanvas. The static HTML folder is independently reverified and must still match the package attestation, launch file and every ordered file size/SHA-256 record before planning succeeds.

The plan retains the source directory/course identity/title, exact `index.html` launch evidence, every source file record and exact runtime-script size/SHA-256. It reserves the case-insensitive collision-free root names `storycanvas-scorm12-runtime.js` and `storycanvas-scorm12-course.js`; the verified source remains capped at 4,096 files before those additions.

This first runtime policy is deliberately fixed rather than inferred:

- initialize the LMS session after the future launch document reaches DOM-ready;
- provide one semantic control with stable ID `storycanvas-finish-course` and visible label **Finish course**;
- expose a separate polite status target `storycanvas-lms-status`;
- only that explicit control may plan the `completed` lesson status;
- plan a non-completing session finish during page hide so leaving the course does not silently mark completion;
- report no score and persist no resume state.

The planned downstream boundary therefore records an available LMS adapter and explicit completion reporting, but false score and resume capabilities. Its target resource type is `sco` only for a later separately written and independently verified output. Creating the plan does not change the existing static package plan, which remains `asset` with all runtime flags false.

This slice writes no JavaScript, HTML, manifest, integrity file, directory or ZIP. It does not inject a button or status region, initialize an LMS, report completion, relabel a manifest, launch a browser, upload a course or publish anything. The future bootstrap renderer, fresh-directory writer, runtime-output verifier, SCO manifest/ZIP writer and browser/LMS tests remain separate increments. Score and resume policy expansion must be explicit and source-backed; this plan does not invent assessment results or learner state.

The workflow follows the guide's LMS-standard/reporting/completion selection at printed pages 347–351/PDF 365–369. The focused PackageHistory source fixture verifies input provenance, fresh folder/file evidence, exact runtime hash/size, launch ownership, reserved paths, stable accessible control/status identities, explicit completion/no-score/no-resume policy, forged package/runtime rejection, unchanged static `asset` classification and absence of both planned output files. C# compilation remains deferred until Windows returns.
