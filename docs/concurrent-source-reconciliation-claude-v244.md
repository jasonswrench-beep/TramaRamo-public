# Concurrent v244 Windows compilation reconciliation

Status: Claude's separate v244 branch evidence was verified and its 24 compiler-only fixes were reconciled into the newer isolated continuation. The current continuation is still uncompiled because it contains post-v244 source.

## Verified incoming evidence

- Windows 11, .NET SDK 10.0.404, Windows Desktop runtime 10.0.15 and Node 24 were reported.
- Incoming compiled-source ZIP SHA-256: `D2187DE81D6414418FC506007B89717DFD22B89B20C5ED7DC5D2F553F9D0FFE8`.
- Incoming patch SHA-256: `1E7FD18FE23DD04B6BBC6DC39D2EF3F8950EDB62E68CFFE89ADA653B40F00D6E`.
- Both local hashes matched the supplied manifest and the ZIP passed full integrity verification.
- The tested 0.24 parent reproduced at 1,684/1,684 checks across 32 suites.
- The corrected v244 branch built Core, App and all 34 test projects. Its suite run reported 1,795 passed and 40 failed across six suites; 28 suites passed fully. No signtool, WiX, live editor, native Storyline, Node runtime, browser or corpus acceptance was claimed.

## Reconciliation result

The incoming archive was not used to replace the newer source. All 24 compiler-only files were reconciled through the current source and then compared byte-for-byte against the compiled v244 branch; all 24 matched exactly. The fixes cover explicit UTF-8 BOM spans, one explicit `int` declaration, nested local-name collisions, the supported `StartsWith(char)` overload, four WPF `System.IO` imports, WPF four-value `Thickness` padding, two test definite-assignment corrections and one test initializer correction. A scan confirms none of the reported compiler-error source patterns remain.

Post-v244 release/installer/runtime files remain source-only and must compile on Windows before the continuation can be promoted. The incoming v244 reports cannot be paired with newer binaries or source.

## Deterministic defect queue retained from Windows

The 40 failures are retained as evidence, not converted to passes. Highest priority is the two parent-regression cases: minimum-width command-bar clipping and routed layer-properties selection/settings/duration retention. The command-bar source now uses an auto-height wrapping panel and remains `[~]` pending the exact 1080×700 Windows rerun. The layer-properties regression remains open.

The remaining failures cover state rename/delete fixture or guard boundaries, a fixed-name InitialState UI fixture, exact group-resize Undo, thirteen PackageHistory cases and nineteen NewProject UI cases. Several later NewProject failures may cascade after earlier cases leave additional slides; they must be rerun from isolated suite state after the earliest failures are corrected. No original `.story` file or tested parent binary/report was replaced.
