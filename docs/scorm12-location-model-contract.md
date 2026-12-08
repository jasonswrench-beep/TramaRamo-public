# SCORM 1.2 static-slide location model — UNTESTED C# / NODE-TESTED JAVASCRIPT

`StoryScorm12Packaging.GetLocationScript()` returns one stable exact no-BOM embedded JavaScript document with byte count and SHA-256. The resource is a pure source-backed serializer/restorer over the static HTML writer's direct ordered `section.slide-section` elements and exact contiguous `slide-1` through `slide-N` identities, bounded to 1–256 slides.

`capture(document, location)` accepts an empty hash as slide 1 or one exact in-range `#slide-N` hash and returns canonical `{"schema":"storycanvas-resume-v1","slide":N}`. `restore(document, location, value)` accepts only that exact canonical two-property JSON schema and an in-range integer, then changes only `location.hash`. Invalid inventories, hashes, JSON, property sets/order/spacing, schemas or ranges fail without changing location.

The script registers no event, reads/writes no LMS value and performs no network or filesystem action. It is deliberately not yet copied into runtime output or advertised as package resume support. A later attested integration must connect read/capture/restore to the existing LMS resume primitives, update runtime metadata/integrity and pass combined tests before `PersistsResumeState` may become true.

`tests/scorm12-runtime/location-check.mjs` directly executes the exact resource. Its 22 assertions cover first/current slide capture, valid restoration, frozen results/API, malformed/out-of-range hashes, malformed/noncanonical/extra/wrong/out-of-range JSON, unchanged location on rejection, noncontiguous/empty/oversized source inventories. The PackageHistory source fixture adds embedded bytes/hash/stable-instance and detached-package evidence. C# compilation and real browser behavior remain deferred.
