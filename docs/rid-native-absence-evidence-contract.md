# Framework-dependent RID/native absence evidence contract

Status: `[~]` implemented in isolated UTF-8 Core/test source; C# compilation and final Windows publish comparison are deferred.

`StoryStandaloneRelease.ProveFrameworkDependentNativeAbsence` is deliberately narrower than general native dependency inspection. It consumes only an exact current framework-dependent inventory that already closes the conservative security review, dependency graph and two-component first-party SBOM. It requires exactly the two root StoryCanvas managed assembly mappings, no published `runtimes/` tree and zero `.deps.json` `runtimeTargets` assets. It binds the exact dependency-file and payload hashes plus the already-proven x64/ARM64 root entrypoint architecture. A portable runtime target is retained without inventing a RID; an explicit `win-x64` or `win-arm64` target must match the entrypoint architecture exactly.

Any declared runtime-target asset, published runtime-tree file, third-party component, extra distributed assembly, unsupported RID or mismatched architecture rejects. The method reads bounded strict dependency JSON and PE evidence only; it does not load assemblies, classify a nonzero native binary, infer architecture from filenames, probe the installed runtime, download, execute, sign, install or author an installer.

This proves that the exact admitted current framework-dependent payload has a zero native-asset surface. It does not validate a future payload containing native libraries. Such a payload remains blocked until every native binary has exact ownership, RID, format, architecture, hash, provenance, license, vulnerability and signature evidence.
