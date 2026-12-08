# Source-backed object actions

Duplicate and Delete work on independent simple text, shape and picture declarations on one slide/layer. Supported kinds are shape, textBox, rect, roundRect, oval, ellipse, line, pic, picture and image. The source list must have mapped stacking metadata and ownership. Grouped/inherited/composite/stateful objects, placeholders, animations, enabled links, explicit source locks and unmapped embedded identities remain read-only for these actions. Existing group movement remains a separate workflow.

| Source data | Duplicate behavior |
| --- | --- |
| Object g and nonzero verG | Assign fresh GUIDs. |
| Direct tmProps g/verG | Assign fresh GUIDs. |
| Direct tmCtxLst/tmCtx or txtTmCtx g/verG | Assign fresh GUIDs; preserve timing values. |
| Zero GUID sentinels | Retain zero; they are not owned declarations. |
| Exact attribute references to selected owned IDs | Remap consistently across all selected copies, including namespace-qualified attributes. |
| Embedded/encoded text references to owned GUIDs | Reject duplication until their semantics are mapped. |
| Asset/layout/master/style/font references | Retain shared resources; reject an alias with an owned identity. |
| Root numeric id | Preserve it. The corpus has repeated nonnegative values within 840 of 8,795 shape lists, including nested/state lists; it is not treated as the unique object identity by this contract. |
| Name | Append “ copy” to a bounded source name. |
| loc and geometry flags | Offset 20 px by default, preserve flips and other flags, and mark changed position explicit when a numeric flag exists. |
| zOrder | Place copies above the current top item, preserving their source order, including ties. |
| Unknown XML, formatting, resources and other parts | Keep original records untouched. Clone the exact fragment, changing only mapped fields/references. |

Timing ownership is recognized only at the direct source paths above and in the owning object's namespace. A foreign or misplaced record with a similar local name does not become an owned timeline record. Capability checks cache source spans by the current model version; edits/history invalidate that cache.

Deletion removes only exact selected declarations. It first checks all readable XML parts, including encoded text, for remaining references to selected object/version/timeline IDs. References inside the complete removed selection disappear together. An external reference rejects the entire action without changing applied edits, models, selection or Redo. Media and relationship parts are retained. XML records that cannot be mapped can conservatively block deletion. Opaque non-XML embedded reference semantics, native focus-order integration and native Storyline acceptance remain unverified; source originals and Undo remain available.

Both actions commit one structural snapshot. Stale models resolve by owned identity. Copies keep stable new IDs through Undo/Redo and later text/geometry edits. Deleting a freshly duplicated declaration can normalize back to exact original bytes. Full source XML encoding/BOM, whitespace, namespaces and unknown payload are preserved around intentional edits.

The editor exposes Duplicate/Delete in Properties and Ctrl+D/Delete while object editing has stage/list focus. Timeline object clicks move keyboard focus to the stage. Text editors keep their usual text shortcuts. Empty selection, busy state and active drag/marquee input do not invoke structural keys. Unsupported objects disable the buttons; an existing external reference can still reject Delete after its final graph check. New copies become the selected objects. Clipboard transfer and basic object factories are now implemented in 0.10–0.12 under their mapped contracts. Ctrl-drag duplication, grouping/ungrouping and complete interactive-object authoring remain separate work.
