# Windows entrypoint architecture evidence contract

Status: **SOURCE ONLY / UNTESTED** until the continuation compiles and focused release-inventory cases pass on Windows.

`StoryStandaloneRelease.InspectWindowsEntrypointArchitecture` reads only the bounded headers of the exact current inventoried root `StoryCanvas.exe`. It requires a 70-byte through 256-MiB entrypoint, captures at most the first 1 MiB, validates DOS `MZ`, a bounded little-endian PE offset and canonical `PE\0\0`, and accepts only machine `0x8664` (x64) or `0xAA64` (ARM64).

The method then stream-hashes the complete executable, matches the exact inventory SHA-256 and reverifies the whole current inventory. Returned evidence contains relative path, size, SHA-256, raw machine code and closed architecture classification.

It does not load/map/execute the image, inspect managed metadata, infer OS compatibility, prove every native dependency's architecture, choose/download a runtime prerequisite or author an installer. Unsupported x86/other machines and malformed/out-of-window headers reject.

Focused source cases cover exact x64 and ARM64 evidence plus malformed and unsupported-machine rejection. They are authored but uncompiled in the current environment.
