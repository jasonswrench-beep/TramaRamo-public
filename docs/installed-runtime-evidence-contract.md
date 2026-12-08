# Installed runtime external evidence contract

Status: **SOURCE ONLY / UNTESTED** until the continuation compiles and focused release-inventory cases pass on Windows.

`StoryStandaloneRelease.InspectInstalledRuntimeEvidence` reads one explicit externally produced installed-runtime JSON report. Core does not inspect the registry, run `dotnet`, launch a process or apply .NET roll-forward policy.

The strict no-BOM report records a fresh whole-second UTC observation, bounded collector identity plus SHA-256, one architecture matching the exact prerequisite plan, and 1–128 unique `.NET 10` `Microsoft.NETCore.App`/`Microsoft.WindowsDesktop.App` name-version-architecture records. Observations older than seven days or future-dated beyond five minutes reject.

The current closed decision is conservative: requirements are satisfied only when each exact name and exact declared version from the prerequisite plan appears for the same x64/ARM64 architecture. Missing exact requirements remain explicit and produce `ExactRequirementsSatisfied=false`; no patch/minor/major roll-forward compatibility is inferred.

The report is a bounded regular non-reparse file, its bytes/metadata/SHA are retained, the prerequisite plan is reverified, and returned evidence is process-attested. Changed/reconstructed/foreign-architecture/unsupported/duplicate reports reject. The reader does not prove collector trust or an installer's presence and does not download/install a runtime.

Focused source covers exact satisfied evidence, current verification/forgery rejection and explicit missing Windows Desktop requirement evidence. It is authored but uncompiled in the current environment.
