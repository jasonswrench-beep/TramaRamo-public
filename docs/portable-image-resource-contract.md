# Closed PNG resource snapshots and import (UNTESTED)

## Implemented scope

`StoryImageResourceBundle` is a self-contained, immutable PNG resource envelope. `CaptureClipboardImageResources` proves current selected asset/declaration hashes and source relationships using the existing mapped clipboard contract. It captures known registry declarations only: a media element in the project namespace with g/type=Png and an optional valid md5Checksum/stream. Namespace declarations and inter-element formatting whitespace are normalized for the closed proof; unknown children, attributes, comments, text and dependencies reject. The source media, declarations and selected objects are never rewritten.

The actual object Copy/Cut path optionally includes these bytes as `portableResources` in its existing version-1 envelope. The extension is a separate versioned string envelope, so old clipboard payloads remain readable. Resource records must match the selected image bindings by asset, part and SHA-256. Unsupported/oversized resource snapshots retain the previous session-bound envelope. The complete object envelope still has its 8 MiB serialized UTF-8 limit, with a fallback to the original payload if optional resources would exceed it. This is not a replacement for the tested same-session path. The isolated picture-object increment now consumes the returned asset mapping for the explicitly closed subset below.

`ImportImageResources(bundle, slide)` performs a real destination package transaction. It assigns fresh asset GUIDs and collision-safe GUID-derived base-62 PNG part names, never reuses a source asset or overwrites a target part, adds target-owned media declarations/checksums, explicit image/png content-type overrides and internal media relationships with fresh local IDs. Existing relationship IDs, namespaces, lexical bytes, XML encodings/BOM, metadata, media parts and unrelated package data are retained. The caller receives immutable source-asset → destination-asset/part/link mappings for later proved object remapping. A unique target media registry, owned slide/base object list, mapped OPC content-type catalog and relationship namespace are required. Existing relationship content types must be mapped. New names also avoid original/removed parts and declared override names.

The registry, parts, links and content types are passed to a single ApplyPackageChanges action. Existing validation rollback preserves the entire catalog/history/Redo; outer RunTransaction rollback is supported. Undo removes the entire resource import and Redo restores identical assigned identities/bytes. Captured bytes survive source project closure/removal; only the in-memory envelope is read during import. Neither source paths nor URLs are fetched.

## Editor action

The Media inspector now has **Import copied images**. It rereads the actual clipboard at the action boundary, resolves current drafts and imports the supported captured PNGs into project media. It does not place new objects on a slide. The real Media list, selected imported item, counts and byte summary refresh after imports and Undo/Redo. Busy/drag/marquee guards apply. This implements bounded media preloading rather than a placeholder object-paste command.

## Closed picture insertion subset

Foreign Paste is accepted only when every selected root is an unqualified independent `pic`, `picture`, or `image`, every `assetG` has exactly one matching transported PNG record, and no extra resource binding exists. Geometry and stacking must be explicit and finite. Object/timing identities must be distinct owned GUIDs. Parent/group, theme, style, font, layout/master, crop/appearance, thumbnail, embedded relationship, trigger, state, child, active hyperlink and unknown metadata are rejected.

The destination first creates fresh media declarations, parts, slide relationships and content-type overrides. It then rewrites each picture asset binding and uses the existing structural insertion path for fresh object/timing identities, collision-safe names, stacking and offsets. Both phases are enclosed by one outer package transaction, so failure and Undo remove the object and its entire imported resource graph together. Arbitrary picture Paste remains disabled; the subset is isolated, uncompiled source and does not imply native acceptance.

## Mixed closed object and PNG selection

The isolated continuation permits the already-proven canonical factory text/basic-shape subset and the already-proven closed PNG picture subset to coexist in one foreign envelope. It validates both subsets independently plus distinct owned identities across the complete selection, retains source stacking order, resolves target names and numeric IDs without collision, imports fresh target media ownership and inserts all roots inside one outer transaction. It does not broaden either subset or admit a dependency merely because another selected root is portable. See `mixed-portable-clipboard-contract.md`.

## Bounds and validation

At most 64 PNG records and 1 MiB aggregate decoded bytes; the closed resource JSON is at most 2 MiB UTF-8. Each record needs an independent nonzero GUID, safe media-part provenance, canonical base64 and a matching SHA-256. Unknown/repeated JSON properties and duplicate asset IDs reject. PNG container structure, per-chunk CRC-32 and IHDR geometry are checked, with positive dimensions at most 16,384 per edge and 64 million pixels in aggregate. The container checks do not certify compressed pixels, ancillary metadata semantics, bitmap decoder success or native rendering; WPF decode/editor review remains mandatory. APNG frame/control chunks are excluded. See ../../png-integrity-increment.md for the exact contract and deferred vectors. Other raster/vector formats, embedded fonts/themes/styles, arbitrary registry metadata and native source acceptance remain unfinished.

## Deferred checks and roadmap

The existing resource/preload scenarios plus five closed-picture Core scenarios and one routed WPF scenario are written but UNRUN. They cover detached snapshots, budget fallback, fresh/colliding identities, namespace/encoding/type ownership, malformed dependency rejection, target-layer and Cut ownership, exact atomic Undo/Redo/save/reopen, validation/outer rollback and actual Paste selection/rendering.

Run pending Validate-Pending.ps1 first, then -Full with the corpus, in this isolated source. Review actual bitmap decoding, media panel, clipboard formatting/glyphs and slide tabs. Bind fresh final source/app/Core hashes to new reports before promotion; the tested root 0.12 and archived tested 0.13 checkpoints remain unchanged. No compilation or runtime result is claimed here.

Next run and review this closed foreign-picture proof on Windows. Then extend supported image/registry contracts only from actual source evidence and continue native blank-slide/layout/master/relationship/content-type planning and project/scene/slide factories. The previous portable text/rich-text, course-organization reconciliation and slide-tab source must be retained. Native group/state scaling and OS clipboard interoperability remain independent gates.

Guide read directly for this increment: printed 72–75 / PDF 90–93 (graphics/media reuse) and printed 136–138 / PDF 154–156 (media library, import/preloading and insertion). These pages supply the workflow; package ownership is established by source contracts and requires deferred Windows/native verification.


## Standalone PNG preloading (uncompiled/unrun)

FromPng(byte[]) now creates detached resources without a donor course. Media has a real Import PNG file action, a bounded background file read and explicit pixel-row decode before the shared one-action package import. PNG file inputs are limited to 1 MiB and 16 million pixels. See ../../png-file-import-increment.md for exact scope, seven new deferred scenarios and limitations.
