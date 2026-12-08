# Layer and initial-state rendering checks

These offline Core checks reproduce the two rendering problems identified by comparison with the open native Call Center project:

- The Scenario 2 layer explicitly sets `hideAllInheritable="true"`; drawing the base layer as well produced an overlapping duplicate heading.
- The PLAY button's outer object has no text and no fill. Its initial Normal state identifies a local-coordinate button by `defG`, containing the blue pill fill and white PLAY text. Ignoring that referenced state made the button disappear.

The corrected renderer hides base objects while that layer is selected and draws the referenced initial-state visual inside the owning button's frame. State visuals are read-only. Source XML is preserved.

From the {project} workspace root:

```powershell
$env:DOTNET_CLI_HOME = Join-Path $PWD 'work\dotnet-cli'
$env:NUGET_PACKAGES = Join-Path $PWD 'work\nuget-packages'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
dotnet run --project .\StoryCanvas\tests\layer-state-rendering\LayerStateChecks.csproj -p:UseSharedCompilation=false -- .\work\layer-state-checks .\work\storycanvas-v03\call-center-source.story
```

The first argument is an output folder. The optional second argument is the user's Call Center sample, or an unchanged copy. Omitting the second argument runs the self-contained synthetic fixtures only. User source projects are not included in the distribution.

The fixtures independently cover default Normal, explicit Normal, explicit Hidden, explicit Hover, missing `defG`, an unknown initial-state name, ordinary directly editable button text, local state coordinates, read-only state visuals, and a byte-identical no-op save. Each run creates uniquely named disposable `.story` fixtures in the supplied output directory.

The actual-source check verifies the observed layer flag and the exact PLAY state reference, text, blue fill, pill geometry, white/bold 20-point styling, and unchanged source hash. Its stale formatted-text cache says COMING SOON and is deliberately ignored. The font falls back to the layer layout's master body font, Open Sans; exact native font parity for this button is not established.

The November 21, 2026 recorded run passed both groups. `layer-state-check-results.json` contains its result. Separate WPF desktop checks inspected the actual published rendering and confirmed one heading, three icons, and a visible blue PLAY pill.

This is rendering support for selected initial button states, not interaction playback or state authoring. Stateful object resizing still requires coordinated handling of the outer object and its state geometry; it is not certified by these checks. Complex state inheritance and transitions remain incomplete.
