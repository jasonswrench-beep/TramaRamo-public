# Prior-session marker reader — UNTESTED SOURCE

`StoryPriorSessionMarkerReader.Read()` reads only the exact `active-session.json` below one explicitly supplied existing non-reparse app-owned `StoryCanvas/Session` root. The marker must be a regular file from 2 bytes through 1 MiB, strict UTF-8 without BOM and strict bounded JSON matching exactly the closed `storycanvas-session-v1` schema.

The reader validates a nonempty session GUID, bounded UTC start, absolute bounded source path, positive source size and uppercase SHA-256. It returns detached marker path/size/SHA-256 plus session/source evidence and classifies the recorded original source as Matching, Changed or Missing using size/hash. The result deliberately does not say that a crash occurred; an unexpected termination is only one possible explanation for a retained marker.

Reading never writes, removes, repairs or enumerates recovery snapshots. It does not prompt, restore/open a course, replace an active project, call retention cleanup or mutate package/history state. Any later user notice must remain explicit review rather than automatic recovery.

The focused disposable PackageHistory source fixture verifies exact matching evidence, Changed and Missing classifications, malformed-marker rejection and byte-for-byte marker/source/project purity. C# compilation and Windows reparse/sharing cases remain pending.
