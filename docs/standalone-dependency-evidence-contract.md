# Standalone framework-dependent dependency evidence contract

Status: `[~]` implemented in isolated UTF-8 Core/test source; C# compilation and final Windows `deps.json` comparison are deferred.

`StoryStandaloneRelease.InspectFrameworkDependentDependencies` accepts only an exact current inventory whose framework-dependent payload passes the conservative release security review. It reads only the exact hash-bound root `StoryCanvas.deps.json`, bounded to 4 MiB, strict no-BOM UTF-8 and duplicate-free bounded JSON; it never loads or executes an assembly.

The declared runtime-target name must select one exact target. Every bounded `name/version` target library must exist in the library catalog; every exact dependency edge must resolve to a catalog identity; runtime and runtime-target asset paths must be safe, case-unique and owned by one source library. Each declared managed DLL basename must map to one unique published DLL, every published DLL must be declared, and both `StoryCanvas.dll` and `StoryCanvas.Core.dll` must close. Evidence retains exact deps path/size/SHA-256, runtime target, library count, ordinal library/declaration/published asset mappings and ordered dependency edges. The complete payload is reverified before and after.

The focused disposable source fixture covers exact two-project closure, runtime-target/hash/library/asset/edge evidence, unresolved dependency edges, undeclared shipped DLLs and declared absent DLLs. Inspection is read-only and never repairs, removes, loads, packages, signs or installs content.

This closes only managed runtime assets represented by the admitted framework-dependent `.deps.json`. It does not validate assembly metadata or strong names, NuGet provenance, package signatures, native assets, framework assemblies supplied by the installed runtime, licenses, vulnerabilities, RID compatibility or Authenticode. Those remain independent release-acceptance gates.
