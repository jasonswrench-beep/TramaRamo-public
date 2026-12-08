# WPF text rendering checks

This executable exercises the actual app's private `CreateText` renderer through reflection. It uses an ordinary WPF `Application`, does not launch the editor, and does not automate another application's UI. No source `.story` file is saved or changed.

It requires Windows, the .NET 10 SDK and Windows Desktop runtime, and these two sample projects:

- `Understanding the 7th Edition of APA Style.story`
- `Coronavirus Presentation - backup.story`

From the {project} workspace root, use the existing offline NuGet configuration:

```powershell
$env:DOTNET_CLI_HOME = Join-Path $PWD 'work\dotnet-cli'
$env:NUGET_PACKAGES = Join-Path $PWD 'work\nuget-packages'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
dotnet run --project .\StoryCanvas\tests\rendering\RenderingChecks.csproj -p:UseSharedCompilation=false -- --output .\work\rendering-v03-check
```

Optional arguments:

| Argument | Meaning |
| --- | --- |
| `--apa PATH` | Override the APA source path; the default is under `{articulate-projects}`. |
| `--corona PATH` | Override the Coronavirus source path in that same folder. |
| `--output PATH` | Choose the output folder; the default is `rendering-check-output` under the current directory. |
| `--images` | Also write two text-only PNGs for visual inspection. Images are omitted by default. |

The six checks cover full text overflow, a real superscript run, opt-in shrinking, bottom anchoring, matched computed font styles, and explicit no-wrap rendering. Shrink and bottom/no-wrap modes are applied to the real long APA text in memory to isolate those layout contracts. They are controlled scenarios, not claims that the APA source requests all those modes.

`render-probe-results.json` records the successful November 21, 2026 run against the rendering implementation. That run used the same program against compiled app/Core assemblies under `bin\Rendering03`. This checked-in project references the app project directly so it follows subsequent builds. Its file-path/output options do not change the six rendering assertions.

The numeric glyph/pixel counts depend on the installed Windows fonts and are evidence from the recorded machine. The checker asserts layout behavior, not exact pixel counts across computers.
