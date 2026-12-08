# Signed release verification command contract

Status: `[~]` implemented as isolated UTF-8 read-only PowerShell source; no file has been signed or verified on Windows.

`Verify-SignedRelease.ps1` requires one explicit publish directory, separate installer path and exact signer-certificate subject. It admits exactly the root `StoryCanvas.exe`, `StoryCanvas.dll`, `StoryCanvas.Core.dll` and installer; all must be existing regular non-reparse files. It requires PowerShell Authenticode status `Valid`, exact case-sensitive signer subject, a timestamp certificate and successful Windows SDK `signtool verify /pa /all /v` for each file. It emits JSON with exact path, size, post-signing SHA-256, signer subject/thumbprint/validity, timestamp subject/thumbprint and policy evidence.

The command contains no signing verb, certificate/private-key access, installer execution, file write or network download. It exits on the first missing, linked, invalid, mismatched, untimestamped or untrusted file. The expected subject is deliberately a required caller value because publisher identity must match the actual approved certificate and must not be guessed from the application name.

This is not complete signed-release acceptance until run on the final bytes after all signing and packaging. Any subsequent byte change invalidates its hashes and requires a full rerun. Independent release inventory/dependency/security reports, certificate-chain/revocation environment, malware/vulnerability scans, Defender/SmartScreen behavior, installer install/update/uninstall tests and final report-to-delivery hash binding remain required.
