# Legacy OLE byte-identical working-copy contract

This is a source-preservation increment for the future legacy importer. It creates one byte-identical working copy from one explicitly inspected legacy `.story`; it is not a conversion and is not connected to project opening or the editor.

## Attested plan

- `StoryLegacyOleReader.PlanWorkingCopy` accepts only the exact `StoryLegacyOleInventory` object returned by a successful current-process inspection. A reconstructed or copied record is not accepted.
- Planning reinspects the source and requires the exact canonical source path, byte count and SHA-256 captured by the attestation.
- The caller supplies a separate new `.story` destination beneath an existing non-reparse parent. The source path, existing files/directories, filesystem roots, missing parents, symbolic-link/reparse traversal, control-character names and unsafe leaf names reject.
- Plans are process-attested and single-use. Substituted/reconstructed plans reject.

## Transaction

- Writing revalidates the attested plan, source and fresh destination before creating output.
- A read-only held source handle must match the planned size and SHA-256. The transaction copies with bounded memory to an unpredictable owned sibling staging file created with `CreateNew`, flushes it to disk and verifies exact size/SHA-256.
- The held source is hashed again after copying. The current source path and destination are then revalidated, and the staged copy is verified a second time before one atomic no-overwrite rename.
- Failure removes only the transaction's owned staging file. It never deletes or overwrites the source, destination or unrelated data.
- The result retains source path, destination path, size and SHA-256. Byte identity preserves every known and unknown stream without interpreting any content.

## Explicit exclusions

The transaction does not open the source or copy through `StoryProject.Open`, decode or extract streams, repair allocation, modify bytes, convert the legacy container, create a ZIP/XML project, publish a course or delete an original. The editor now reaches it only through the separate explicit **Legacy copy…** route described in `legacy-working-copy-route-contract.md`; that route still creates only this byte-identical working copy. A later conversion requires independently validated legacy payload ownership and native acceptance.

Guide chapter 2, printed pages 18–21/PDF 36–39, separates import from ordinary opening and preserves the source while creating a new file. The working-copy transaction supplies only that preservation boundary; it does not claim that an unchanged OLE copy is an imported Storyline 360 project.

## Deferred Windows acceptance

Compile `tests/legacy-ole/LegacyOleChecks.csproj` serially with shared compilation disabled. Verify current-process inventory/plan attestation, byte-for-byte copy equality, exact result evidence, single use, source mutation, source replacement, destination races, existing/missing/unsafe/reparse destinations, sharing/permission/flush/rename failures and owned-staging cleanup. Confirm the writer never invokes `StoryProject.Open` and every original corpus hash remains unchanged. Run only against disposable exact copies when exercising output; do not convert or editor-open the copied OLE file.
