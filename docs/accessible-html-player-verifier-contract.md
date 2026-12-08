# Accessible HTML player folder verifier contract

Status: `[~]` implemented in isolated UTF-8 Core/test source; C# compilation and real browser/assistive-technology/Windows validation are deferred.

## Independent read-only acceptance

- Verification accepts only one explicit existing real local directory and no plan/writer attestation. It rejects filesystem roots, files, reparse traversal, case collisions, unexpected directories/files, unsafe asset names, more than 4,102 files, per-file/aggregate byte excess and read races.
- Root inventory is exactly `index.html`, `styles.css`, `manifest.json`, `integrity.json`, `player-policy.json`, `storycanvas-player.js` and optional SHA-256-named supported image assets.
- `storycanvas-player.js` must be byte-identical to the embedded runtime. Closed policy JSON must match fixed schema, static→interactive classification, title/1–256 slide count, exact runtime, exact native control IDs/labels/status semantics, 256-slide/all-visible/focus/no-network behavior and bounded ordinal source lineage. Unchanged source manifest/assets must match lineage evidence.
- The original manifest title/count must match policy. Regenerated integrity must cover every physical file except itself in ordinal order with exact size/SHA-256.
- Launch HTML must have exactly one fixed semantic control group, two native buttons, one exact local script, one navigation landmark, the declared number of slide sections and each contiguous `slide-N` link/section identity. Event attributes, foreign active elements, meta redirects and nonclosed URLs reject.
- CSS must contain no import/load/expression/external constructs and must retain visible focus, player-control focus and reduced-motion safeguards.
- Verification returns detached directory/title/slide/runtime/file evidence and never writes, repairs, executes, opens a browser, packages, uploads or publishes.

The focused source case checks exact writer output, independent result evidence, runtime corruption rejection and successful re-verification after exact restoration while proving the strict static source remains unchanged. More corruption/failure cases and native browser/AT inspection remain queued for Windows.
