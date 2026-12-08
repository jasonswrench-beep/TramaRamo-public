# Accessible HTML player runtime contract

Status: `[~]` exact isolated UTF-8 source with 18 passing Node DOM assertions; C# compilation and real browser/assistive-technology/Windows validation are deferred.

## Progressive local boundary

- The runtime is an exact no-BOM embedded resource with retained byte count and SHA-256. Loading the C# resource writes nothing; loading the script before DOM ready changes no content.
- Initialization requires 1–256 `.slide-section` elements and a one-to-one ordered set of semantic slide-navigation links whose `#slide-N` identities match exactly, plus the planned native Previous, Next and position controls.
- If any prerequisite is absent, inconsistent or over limit, the runtime leaves every section visible and reports that interactive navigation is unavailable. Static content therefore remains usable without JavaScript.
- Successful initialization shows one section, applies `aria-current="page"`, disables Previous/Next at exact boundaries and writes `Slide N of M: title` to the planned polite status target.
- Native buttons and links provide keyboard activation. Explicit navigation focuses the destination `h2` with programmatic `tabindex="-1"`; initialization and initial fragment handling do not steal focus.
- The exposed API is frozen, returns frozen `{slide,count}` state and admits only one-based in-range integer destinations.
- The script contains no fetch/XHR/beacon/WebSocket, storage/cookie, dynamic HTML, eval or function-construction path. It does not launch, package, upload or publish anything.

## Direct assertions and next boundary

The Node VM harness covers no-load mutation, DOM-ready registration, initial state/visibility/current link/buttons/status, Next/Previous/final boundary, link default suppression and heading focus, bounded API and immutability, valid fragment behavior, missing-control/identity progressive fallback and the 256-slide limit. The existing static writer and verifier remain unchanged and reject scripts. A separately attested transformation plan is required before this runtime can be written into a new output folder.
