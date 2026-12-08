# M5 quiz rendering checks

This Windows-only executable inspects the private `Sample Quiz Module 5.story` sample at its configured original path, then exercises the actual WPF slide renderer in-process. It renders all 13 base slides and all 22 authored layers into internal development captures. It does not automate the native Storyline app or Windows UI.

The independent inventory reads scene relationship references, slide XML, image metadata, and ZIP media entries. It decodes each resource filename from base 62 and compares the resulting numeric identity to the GUID's text fields, rather than calling the reader's encoding helper. Exact returned bytes must hash to the corresponding ZIP member, be allowed by its slide relationship, decode to nonempty pixels, and appear in the actual rendered image frame. Declared original byte counts are recorded for diagnosis, not used to identify assets or required to equal a transformed package resource.

Choice labels come independently from the source Normal/initial state XML. Real rendered text and radio/checkbox glyphs must appear, selected marks must follow `initState`, and logical interaction owners must not draw empty rectangles. The checks preserve original source bytes and edit state. They verify presence and integrity, not native pixel equivalence, interaction playback, scoring, or all possible state transitions.

Run from the {project} workspace with the .NET 10 SDK and Windows Desktop packs installed:

```powershell
dotnet build .\StoryCanvas\tests\TramaRamo.QuizChecks\TramaRamo.QuizChecks.csproj -c Release -m:1
dotnet .\StoryCanvas\tests\TramaRamo.QuizChecks\bin\Release\net10.0-windows\TramaRamo.QuizChecks.dll 'C:\path\to\{project}'
```

The actual sample path is configured in `Program.cs`; the private source project is intentionally not bundled. The workspace argument locates the app's actual `App.xaml` resources and the output directories. Reports go to `StoryCanvas/docs/quiz-v031-check-results.*`; internal PNG captures and their contact sheet go to `work/storycanvas-v031`.

The harness uses a plain WPF `Application` with the normal `DispatcherSynchronizationContext` installed and pumps the dispatcher while awaiting real asynchronous image work. It propagates task faults instead of treating task completion as success. Editor windows remain unshown. Do not run the product's `App.OnStartup` in this harness.

To verify a frozen published release, compile the harness first, then copy that release's `StoryCanvas.dll` and `TramaRamo.Core.dll` into the harness output directory and run without rebuilding project references. Both exact assembly hashes are recorded in the report.
