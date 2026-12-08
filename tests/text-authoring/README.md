# Text authoring checks

Run from StoryCanvas with the .NET 10 SDK:

```powershell
dotnet run --project tests/text-authoring -- . --fixtures-only
dotnet run --project tests/text-authoring -- .
```

The first command uses synthetic text, state, formatting and package fixtures. The second also samples the 32 real ZIP/XML inputs in docs/corpus-v04-check-results.json, which must be available at their recorded local paths. Twelve focused scenarios plus 32 project cases independently check text content, style retention, source ownership, state mirrors, font formatting, invalid/foreign inputs, paragraph changes, transactional undo/rollback, global replacement, unchanged originals and untouched ZIP members. Generated test projects stay in check-results and are not bundled.

Native Storyline acceptance and runtime scoring/playback are separate gates.

Large corpus copies use a temporary run directory and are deleted after successful checks; small focused fixtures remain under check-results for desktop component tests.
