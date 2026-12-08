# Standalone release security and package-limit review contract

Status: `[~]` implemented in isolated UTF-8 Core/test source; C# compilation and the final Windows publish-folder review are deferred.

`StoryStandaloneRelease.ReviewFrameworkDependentPayload` consumes only exact current process-attested release and runtime evidence. This first closed review deliberately accepts framework-dependent output only; self-contained payloads reject until RID/native dependency closure is independently mapped.

The review requires root `StoryCanvas.exe`, `StoryCanvas.dll`, `StoryCanvas.Core.dll`, `StoryCanvas.deps.json` and `StoryCanvas.runtimeconfig.json`; tightens the install boundary to 512 files and 512 MiB; rejects empty files, hidden path segments, every unexpected executable/JSON/type, and source/debug/course/script/archive/installer/certificate/key/log/temporary/backup extensions. Findings retain deterministic code/path/message order and exact product version, deployment kind, file/byte totals and payload aggregate SHA-256. A clean result or a finding-bearing result is process-attested; reconstruction or changed payload rejects on revalidation.

The focused disposable source fixture covers an exact clean payload, required-file absence, PDB/course/private-key/certificate/script/archive class leakage, unexpected executable/JSON, hidden path, empty binary, deterministic findings, forged review and explicit self-contained refusal. The review is read-only and never deletes, quarantines, repairs, signs, executes, packages or installs a file.

This is one conservative pre-installer gate, not a general malware scan, SBOM, vulnerability analysis or signature check. Final framework-dependent output still needs exact `deps.json` dependency closure, third-party license/SBOM review, antivirus and Defender/SmartScreen checks, Authenticode plus trusted timestamp validation and Windows installer acceptance. Self-contained support needs its own admitted native/ICU/runtime file contract before this review may be broadened.
