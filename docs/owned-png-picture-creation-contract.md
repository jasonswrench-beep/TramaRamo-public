# Owned PNG picture creation contract — source-only continuation

Status: `[~]` implemented in isolated source after the measured 34-suite Windows baseline; Windows compilation, routed editor execution and native Storyline acceptance are queued.

This increment closes one deliberately narrow gap between media preload and object authoring. A selected PNG may become one independent picture on the current mapped base slide or independent layer only when all of the following remain true at Apply time:

- the media part is a current, unique project item with a `.png` name and a structurally valid bounded PNG container;
- one canonical project media declaration owns its GUID and type `Png`; only the optional exact MD5 declaration observed in current imports is accepted;
- the target slide part already owns the mapped internal media relationship, so placement never creates, copies or guesses a relationship;
- the target object list still satisfies the existing creation namespace/ownership contract.

Placement adds only a `pic` declaration to that object list. It allocates fresh object/version GUIDs, a collision-safe positive numeric ID, a collision-safe default name, the next finite z-order, explicit finite geometry preserving the PNG aspect ratio, and explicit accessibility inclusion/decorative state. It does not add or rewrite media bytes, the registry, relationships, content types, source files, other slides or package parts.

The visible **Place selected image** action is accessible by name/help text, is capability-gated for the current slide/layer/media selection, honors busy/pointer/draft guards, selects the new picture, and reports the exact Undo boundary. Import and placement deliberately remain two history actions: Undo placement retains the already-imported media; a second Undo may remove the preceding import.

Authored source cases queue Core geometry/identity/resource/save/history checks and routed selection/accessibility/history checks. Rejection cases cover stale/foreign media, non-PNG resources, unsupported declarations, missing slide relationships, foreign targets and invalid geometry without mutation.

This is not native JPEG object ownership, OS bitmap clipboard interop, picture replacement/cropping/transforms, alt-text authoring, arbitrary media reuse across unrelated slides, or evidence that Storyline accepts the new declaration. Imported baseline JPEG is still normalized to a fresh PNG before this contract can apply.
