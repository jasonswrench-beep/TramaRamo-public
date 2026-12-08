# Image asset identity checks

Build offline from the StoryCanvas directory:

```powershell
dotnet build tests/image-assets/ImageAssetChecks.csproj -m:1 -nr:false
dotnet tests/image-assets/bin/Debug/net10.0/ImageAssetChecks.dll
```

An optional argument selects the JSON results file. The default uses a private temporary directory. Actual source paths are the local Quiz Module 5, older T&D assessment, and Module 1 course originals.

The November 21, 2026 run passed **57 assertions**, covering **eight actual assets and ten independent fixtures**, with unchanged source hashes. Actual cases compare fixed, independently observed GUID/member/MD5/byte-length facts against both the parsed object image and public `GetMediaBytes("asset:...")` API. Original ZIP bytes are read independently for comparison. The checker does not implement or repeat the importer's base-62 naming algorithm.

Fixtures verify registered identity despite incorrect size metadata; unknown, unregistered, malformed, and zero GUIDs; missing owner relationships; ambiguous image extensions; distinct GUIDs sharing a resource stem; checksum priority; and unavailable authoritative checksums. A missing owner relationship prevents object assignment, while the declared global asset alias remains readable. Synthetic media payloads test identity handling, not image codec decoding.

Results and source evidence are documented in `docs/image-assets-v031-findings.md`.
