# Runtime prerequisite input plan contract

Status: **SOURCE ONLY / UNTESTED** until the continuation compiles and focused release-inventory cases pass on Windows.

`StoryStandaloneRelease.CreateRuntimePrerequisitePlan` combines only exact current evidence: security-approved framework-dependent payload, closed managed dependencies, strict `runtimeconfig.json` framework names/versions and exact `StoryCanvas.exe` x64/ARM64 PE architecture.

The plan retains both required shared frameworks in ordinal order, the exact Windows Desktop version, payload inventory hash and architecture. It fixes conservative boundaries:

- external Windows Desktop runtime is required;
- unattended/silent network acquisition is forbidden;
- an official download requires explicit user consent;
- an offline package requires exact SHA-256 and Authenticode evidence; and
- bundle authoring is not allowed while package identity/source/hash/signature, installed-runtime detection and consent/offline UX remain unsupplied.

The result is process-attested and rechecks the current payload. It does not inspect the registry, detect an installed runtime, choose a URL/package, download/execute anything, author a bootstrapper or install a prerequisite. A reconstructed plan that enables bundle authoring or weakens acquisition/evidence boundaries rejects.

Focused source covers exact .NET Core/Windows Desktop version order, x64 binding, external-runtime and consent/offline policies, current verification and forged bundle-authoring rejection. It is authored but uncompiled in the current environment.
