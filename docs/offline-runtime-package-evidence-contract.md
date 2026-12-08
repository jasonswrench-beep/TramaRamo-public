# Offline Windows Desktop runtime package evidence contract

Status: **SOURCE ONLY / UNTESTED** until the continuation compiles and focused release-inventory cases pass on Windows.

`StoryStandaloneRelease.InspectOfflineRuntimePackageEvidence` imports one explicit offline Windows Desktop runtime installer plus a separate fresh external signature report. It accepts only an `.exe` package outside the StoryCanvas payload, stream-hashes up to 1 GiB without buffering it, and binds the report to the exact filename/SHA-256, prerequisite framework version and x64/ARM64 architecture.

The strict report requires:

- `offline-user-supplied` or `official-user-approved-download` source kind;
- explicit acquisition consent recorded;
- exact expected signer subject supplied by the caller;
- Authenticode status `Valid`;
- a timestamp certificate present; and
- `signtool /pa /all` policy evidence with exit code zero.

The evidence must be no more than seven days old and not future-dated beyond five minutes. Package/report bytes are rehashed after prerequisite-plan reverification; returned evidence is process-attested and reconstructed/changed/foreign evidence rejects.

This importer does not independently execute PowerShell/signtool, validate certificate chains, download/launch/install the runtime or author a bootstrapper. The external report's provenance and the exact expected Microsoft signer must be validated on Windows. Bundle authoring remains blocked by the prerequisite plan until actual detection, consent/offline UX and Windows behavior are implemented.

Focused source covers exact version/architecture/package hash, consent, Authenticode/timestamp/signtool evidence, current reverification and forged-result rejection. It is authored but uncompiled in the current environment.
