# Legacy OLE container and allocation inventory contract

This is the first legacy-import increment and is intentionally read-only. `StoryLegacyOleReader.Inspect` accepts one explicit caller-supplied `.story` path. It does not participate in `StoryProject.Open`, automatic discovery or project editing.

## Closed input boundary

- The source must be an existing regular file of 512 bytes through 512 MiB with a `.story` extension. The file and every existing parent must be non-reparse.
- The reader holds a read-only handle, hashes the complete source before and after parsing, and independently reopens the current path for the same size/SHA-256 evidence before returning.
- Only CFB major versions 3 and 4 with the standard byte order, sector shifts, 4,096-byte mini-stream cutoff and bounded aligned source length are accepted.

## Retained evidence

- The detached result retains the canonical source path, exact byte count and uppercase SHA-256.
- Header evidence retains version, sector sizes and the declared directory, FAT, MiniFAT and DIFAT starts/counts plus transaction signature.
- The FAT/DIFAT, directory and declared MiniFAT infrastructure chains must be bounded, acyclic, in range, distinctly owned and consistent with their declarations.
- Allocated directory entries retain their original index/order, strict UTF-16LE name, raw object type/color, sibling/child indices, CLSID, state bits, raw FILETIME values, start sector and declared stream size.
- There must be exactly one root entry at index zero. All other allocated entries must be reachable through a noncyclic single-owner directory tree. Streams cannot own children. Declared stream sizes remain declarations; the inventory does not claim payload validity or semantics.
- The root mini-stream and every nonempty regular or mini-stream must have an acyclic allocation chain whose sector count exactly covers its declared byte length. Zero-length streams must use the end-of-chain marker.
- Physical sectors cannot overlap FAT, DIFAT, directory, MiniFAT, root mini-stream or regular-stream ownership. Mini-sectors cannot overlap between streams. Any nonfree FAT or MiniFAT entry must have a known allocation owner.
- Detached allocation records retain only directory identity/name, allocation class, first sector, sector count/size, declared/allocated byte counts and a deterministic SHA-256 over the little-endian sector-index sequence. Aggregate owned/free physical and mini-sector counts are retained. Payload bytes are never returned.
- Only after every allocation and ownership check passes, the reader makes one bounded opaque fingerprint pass over each directory stream. The sum of declared bytes read cannot exceed the source-container length. Each detached fingerprint retains only directory identity/name, regular/mini/empty allocation class, exact declared length and SHA-256 of exactly those declared bytes. Sector slack is excluded. The root mini-stream is allocation infrastructure and is not presented as a directory-stream fingerprint; its bytes are read only where a validated mini-stream maps to them.

## Explicit exclusions

The reader does not return or retain stream payload bytes, interpret stream names or contents, infer Storyline ownership/version/features, extract macros or media, execute content, repair allocation, convert a project, create output, modify the source or connect the container to the editor. Opaque reads are limited to exact-length hashing after allocation validation. Unknown streams remain unknown and byte-for-byte in the original file. The separate attested working-copy transaction preserves the complete source at a fresh destination but does not convert or open it; see `legacy-ole-working-copy-contract.md`. A later importer still requires payload-schema, conversion and native-acceptance contracts.

Guide chapter 2, printed pages 18–21/PDF 36–39, distinguishes an explicit import/conversion workflow from normal opening and repeatedly keeps the source or template intact while creating a new project. That separation governs this increment: inventory is evidence for a future importer, not an implicit open or conversion path.

## Deferred Windows acceptance

Compile `tests/legacy-ole/LegacyOleChecks.csproj` serially with shared compilation disabled. Run the synthetic valid/malformed fixtures, including exact regular/mini coverage, chain hashes, cycles, overlaps, root capacity and orphan allocations. Verify empty/regular/mini fingerprints, declared-byte ordering, exclusion of sector slack and root infrastructure, the aggregate-read bound, absence of returned byte arrays and unchanged inputs. Then read the three retained legacy corpus files only from their original read-only paths or disposable byte-identical copies. Verify header/directory/allocation/fingerprint evidence against an independent CFB tool, exact before/after hashes, reparse/path/race/sharing/denial behavior and no created files. Do not alter `StoryProject.Open` until a later copy-preserving importer is independently designed and tested.
