# Desktop component checks

This executable exercises the actual WPF editor and its XAML resources in-process. It uses separate unshown `MainWindow` instances and a plain WPF `Application`; it never runs the editor's `App.OnStartup` or controls another Windows application.

It checks course-map selection, the Click/double-click/Click event sequence, entering and returning from Slide View, scene and thumbnail navigation, visible layer selection, bottom Timeline/States/Notes tabs, map zoom, search, and draft handling. Control positions are recorded for a 1280 × 800 client area. Source hashes must remain unchanged.

A generated two-scene fixture tests scene destinations independently of the private course samples. It includes both `jumpToScene` and `jumpToSlide/spec` with a scene reference, an unresolved scene reference, and a control route to an explicit slide. Its destination scene deliberately has different first-stored and primary-reference slides. Both resolved scene routes must end beside the scene header; neither may guess an entry slide. The fixture is deleted after its checks.

Run from the {project} workspace on Windows with .NET 10 SDK and Windows Desktop reference packs installed:

```powershell
dotnet build .\StoryCanvas\tests\TramaRamo.DesktopChecks\TramaRamo.DesktopChecks.csproj -c Release -m:1
dotnet .\StoryCanvas\tests\TramaRamo.DesktopChecks\bin\Release\net10.0-windows\TramaRamo.DesktopChecks.dll 'C:\path\to\{project}'
```

The workspace argument must contain `StoryCanvas/src/TramaRamo.App/App.xaml` and `work/storyline-inspection/assessment-original.story`. The additional APA sample is read from `{articulate-projects}\Understanding the 7th Edition of APA Style.story`. These private course fixtures are intentionally excluded from the download; substitute equivalent local fixtures in `Program.cs` when running elsewhere.

If `work/storycanvas-v03/call-center-source.story` is present, three additional checks compare its raw scene/slide inventory to the displayed course map, open Main Menu, select its Scenario 2 layer, and check that source bytes remain unchanged. It is also a private fixture excluded from the download.

Focused rendering checks also require Scenario 2 to hide base-slide objects, show its heading once, and draw the authored PLAY text in white on its blue pill state within the owning button frame. The stale `COMING SOON` formatted-text cache must not replace the authored label. These checks cover initial state appearance, not interactive state changes or playback.

Reports are written under `StoryCanvas/docs/desktop-v03-check-results.*`. Full client-area PNG captures go to `work/storycanvas-v03` as internal development evidence. The capture first paints the real window background before rendering its content so transparent WPF regions are represented accurately.

The component test does not reproduce physical monitor DPI or native mouse input, exercise modal confirmation/file picker dialogs, or establish acceptance of edited packages by native Storyline. The double-click check raises the real WPF routed events in their normal order. Native application verification remains separate.
