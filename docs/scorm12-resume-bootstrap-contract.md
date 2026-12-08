# SCORM 1.2 resume-aware bootstrap — UNTESTED C# / NODE-TESTED JAVASCRIPT

`StoryScorm12Packaging.RenderResumeBootstrap()` accepts only the original attested future resume-integration plan, exact location resource and fresh unchanged static source. It returns one newly attested exact no-BOM embedded bootstrap document with byte count and SHA-256; it writes or executes nothing.

The separate resource requires the planned finish/status controls plus both local LMS and location APIs. At DOM-ready it explicitly initializes, reads `cmi.suspend_data` and, when nonempty, asks the location model to restore the exact source-backed slide hash. Missing/invalid stored location does not block course use and is reported in the polite status region.

Explicit **Finish course** first clears the resume exit token, then writes `completed`, commits and finishes; each failure stops and remains retryable. Incomplete page-hide captures the current source-backed slide, calls the bounded resume-state writer, commits dirty state and finishes. Capture failure invents no state and still finishes a clean session; resume-write or commit failure stops before finish. Page-hide never reports completion.

`tests/scorm12-runtime/resume-bootstrap-check.mjs` directly executes the exact resource. Its nine assertions cover no-call load, initialization/read/restore order, restored location/status, completion exit-clear→status→commit→finish order, incomplete capture→resume-write→commit→finish, no inferred completion, capture fallback, write failure and invalid stored-state usability. The current no-resume bootstrap/output/package remain unchanged until a separate writer/verifier/package integration passes.
