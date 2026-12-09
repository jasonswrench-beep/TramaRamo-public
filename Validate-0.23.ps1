param([string[]]$Only=@())
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$env:DOTNET_CLI_HOME = Join-Path $root '.dotnet-cli'
$env:NUGET_PACKAGES = Join-Path $root '.nuget-packages'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$out = Join-Path $root 'check-results\release-v023'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$projects = @('layer-creation\LayerCreationChecks','StoryCanvas.LayerCreationChecks\StoryCanvas.LayerCreationChecks','project-creation\ProjectCreationChecks','StoryCanvas.NewProjectChecks\StoryCanvas.NewProjectChecks','portable-image-resources\PortableImageResourceChecks','portable-clipboard\PortableClipboardChecks','StoryCanvas.ImageResourceChecks\StoryCanvas.ImageResourceChecks','StoryCanvas.SlideTabChecks\StoryCanvas.SlideTabChecks','course-structure\CourseStructureChecks','StoryCanvas.CourseStructureChecks\StoryCanvas.CourseStructureChecks','slide-creation\SlideCreationChecks','StoryCanvas.SlideCreationChecks\StoryCanvas.SlideCreationChecks','course-organization\CourseOrganizationChecks','StoryCanvas.CourseOrganizationChecks\StoryCanvas.CourseOrganizationChecks','clipboard-images\ClipboardImageChecks','object-creation\ObjectCreationChecks','text-authoring\TextAuthoringChecks','object-arrangement\ObjectArrangementChecks','groups\GroupChecks','package-history\PackageHistoryChecks','object-structure\ObjectStructureChecks','object-clipboard\ObjectClipboardChecks','package-parts\PackagePartChecks','package-writer\PackageWriterChecks','save-reliability\SaveReliabilityChecks','StoryCanvas.ArrangementChecks\StoryCanvas.ArrangementChecks','StoryCanvas.AuthoringChecks\StoryCanvas.AuthoringChecks','StoryCanvas.DesktopChecks\StoryCanvas.DesktopChecks','StoryCanvas.FlowChecks\StoryCanvas.FlowChecks','StoryCanvas.CreationChecks\StoryCanvas.CreationChecks')
foreach ($project in $projects) {
    $name = Split-Path -Leaf $project
    if ($Only.Count -gt 0 -and $name -notin $Only) { continue }
    $projectFile = Join-Path $root ('tests\'+$project+'.csproj')
    & dotnet build $projectFile -c Release -m:1 -nr:false -p:UseSharedCompilation=false -p:BuildInParallel=false *> (Join-Path $out ($name+'.build.log'))
    if ($LASTEXITCODE -ne 0) { throw ('Build failed: '+$name) }
    $framework = if ($name.StartsWith('StoryCanvas.')) { 'net10.0-windows' } else { 'net10.0' }
    $assembly = Join-Path (Split-Path -Parent $projectFile) ('bin\Release\'+$framework+'\'+$name+'.dll')
    $log = Join-Path $out ($name+'.run.log')
    & dotnet $assembly $root *> $log
    if ($LASTEXITCODE -ne 0) { throw ('Checks failed: '+$name+'; see '+$log) }
    if ($name -eq 'PackageWriterChecks' -or $name -eq 'SaveReliabilityChecks') {
        $result = [System.IO.File]::ReadAllText($log,[System.Text.Encoding]::UTF8) | ConvertFrom-Json
        $hash = (Get-FileHash -LiteralPath (Join-Path $root 'src\StoryCanvas.Core\PreservingZip.cs') -Algorithm SHA256).Hash
        $result | Add-Member -NotePropertyName writer_source_sha256 -NotePropertyValue $hash -Force
        $report = if ($name -eq 'PackageWriterChecks') { 'package-writer-v023-check-results.json' } else { 'save-reliability-v023-check-results.json' }
        [System.IO.File]::WriteAllText((Join-Path $root ('docs\'+$report)),($result | ConvertTo-Json -Depth 40),[System.Text.UTF8Encoding]::new($false))
    }
    Write-Output ('Passed '+$name)
}
