# Course-flow component checks

This Windows-only executable loads the actual WPF editor and its resources in-process, with a normal dispatcher synchronization context and unshown windows. It does not control Windows UI or native Storyline.

The private Call Center and M5 samples exercise course overview, scene focus, explicit and scene-target route navigation, route filters, labels, orthogonal geometry, search, zoom and draft retention. Full 1280 × 800 client-area captures are internal development evidence under `work/storycanvas-v04`. Source hashes must remain unchanged.

The default diagram must draw only outgoing routes while incoming routes remain available in the sidebar. `Draw incoming` must add and remove real incoming connections in both overview and focused scenes. Regression examples require an ending-to-menu link to retain its return classification, while the forward Intro-to-Greeting link must remain forward even when its incoming portal is physically drawn below the target slide. Arrowheads and endpoints are checked against stored destinations, including when all scene connections are shown.

The checks measure structural readability, including card placement, font scale and overlap. They do not certify native pixel equivalence, execute route conditions, infer scene entry slides, or test the interaction player.

Run from the {project} workspace with .NET 10 SDK and Windows Desktop packs installed:

```powershell
dotnet build .\StoryCanvas\tests\TramaRamo.FlowChecks\TramaRamo.FlowChecks.csproj -c Release -m:1
dotnet .\StoryCanvas\tests\TramaRamo.FlowChecks\bin\Release\net10.0-windows\TramaRamo.FlowChecks.dll 'C:\path\to\{project}'
```

The workspace argument locates actual `App.xaml` resources and the private local Call Center copy at `work/storycanvas-v03/call-center-source.story`. The M5 source path is configured in `Program.cs`. Private project files are intentionally excluded from the download. Reports are written to `StoryCanvas/docs/flow-v04-check-results.*`.

To verify a published release, build the harness first, copy its exact `StoryCanvas.dll` and `TramaRamo.Core.dll` into the harness output directory, and run without rebuilding. Both assembly hashes are recorded.
