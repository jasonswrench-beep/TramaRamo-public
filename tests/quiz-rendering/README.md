# Quiz choice rendering regression checks

The missing labels in Sample Quiz Module 5 came from the source control structure, not missing authored text. Each outer `radio` holds its label in its Normal `radioShapeState`'s explicitly referenced `defG` child. Selected states usually contain a visual delta and a plain-text mirror, inheriting the Normal rich label. The editor previously rendered only the empty outer control.

The renderer now draws that inherited rich label and a static radio/checkbox glyph, respecting the source's initial Selected/Checked state. It uses the source `margins.l` to reserve room for the glyph and `btnBg` for glyph colors. Selected-state appearance deltas overlay Normal where the source explicitly supplies them. Logical interaction containers that only hold choice references and text styles do not draw a large empty stage frame.

From the {project} workspace root, on Windows with .NET 10:

```powershell
$env:DOTNET_CLI_HOME = Join-Path $PWD 'work\dotnet-cli'
$env:NUGET_PACKAGES = Join-Path $PWD 'work\nuget-packages'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'
dotnet build .\StoryCanvas\tests\quiz-rendering\QuizRenderingChecks.csproj -m:1 -nr:false -p:UseSharedCompilation=false
dotnet .\StoryCanvas\tests\quiz-rendering\bin\Debug\net10.0-windows\QuizRenderingChecks.dll .\work\quiz-rendering-checks
```

The first executable argument chooses the output directory. The optional second argument overrides the quiz source root, which defaults to `{cmm125-2017}`. Sources are the Sample Quiz projects under M1, M5, and M6. They are not included in the distribution.

The checked-in results record the successful November 21, 2026 run against the actual Core and WPF renderer:

| Project | Radio choices | Stored selected marks | Logical containers |
| --- | --- | --- | --- |
| Sample Quiz Module 1 | 40 | 10 | 10 |
| Sample Quiz Module 5 | 40 | 10 | 10 |
| Sample Quiz Module 6 | 40 | 10 | 10 |

For all 120 choices, the checker independently reads the original XML state references and labels, then checks the resulting model, glyph/text visuals, label inset, and read-only status. It also verifies the reported M5 question's four listener-orientation labels, unchanged original hashes, a byte-identical M5 no-op copy, and a synthetic selected checkbox inheriting its Normal label. If the earlier Call Center working copy is present, its existing PLAY pill is checked for regression.

These are static authoring visuals. The checks do not claim answer selection, grading, scoring, interaction playback, or quiz authoring. Glyph dimensions use the source's reserved control margin as an approximation; exact native styling and complex state inheritance remain incomplete. Choice labels/state geometry remain read-only until safe edit mappings are implemented. Source media resolution and full-slide captures have separate checks.
