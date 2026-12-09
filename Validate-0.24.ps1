param([string[]]$Only=@(), [switch]$ContinueOnFailure, [string]$ResultsDirectory)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$env:DOTNET_CLI_HOME = Join-Path $root '.dotnet-cli'
$env:NUGET_PACKAGES = Join-Path $root '.nuget-packages'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$env:DOTNET_NOLOGO = '1'
$out = if ([string]::IsNullOrWhiteSpace($ResultsDirectory)) { Join-Path $root 'check-results\release-v024' } else { [System.IO.Path]::GetFullPath($ResultsDirectory) }
if (-not [string]::IsNullOrWhiteSpace($ResultsDirectory) -and (Test-Path -LiteralPath $out)) { throw 'Choose a fresh external results directory to preserve previous logs.' }
New-Item -ItemType Directory -Path $out -Force | Out-Null
$projects = @('legacy-ole\LegacyOleChecks','initial-state\InitialStateChecks','TramaRamo.InitialStateChecks\TramaRamo.InitialStateChecks','layer-creation\LayerCreationChecks','TramaRamo.LayerCreationChecks\TramaRamo.LayerCreationChecks','project-creation\ProjectCreationChecks','TramaRamo.NewProjectChecks\TramaRamo.NewProjectChecks','portable-image-resources\PortableImageResourceChecks','portable-clipboard\PortableClipboardChecks','TramaRamo.ImageResourceChecks\TramaRamo.ImageResourceChecks','TramaRamo.SlideTabChecks\TramaRamo.SlideTabChecks','course-structure\CourseStructureChecks','TramaRamo.CourseStructureChecks\TramaRamo.CourseStructureChecks','slide-creation\SlideCreationChecks','TramaRamo.SlideCreationChecks\TramaRamo.SlideCreationChecks','course-organization\CourseOrganizationChecks','TramaRamo.CourseOrganizationChecks\TramaRamo.CourseOrganizationChecks','clipboard-images\ClipboardImageChecks','object-creation\ObjectCreationChecks','text-authoring\TextAuthoringChecks','object-arrangement\ObjectArrangementChecks','groups\GroupChecks','package-history\PackageHistoryChecks','object-structure\ObjectStructureChecks','object-clipboard\ObjectClipboardChecks','package-parts\PackagePartChecks','package-writer\PackageWriterChecks','save-reliability\SaveReliabilityChecks','TramaRamo.ArrangementChecks\TramaRamo.ArrangementChecks','TramaRamo.AuthoringChecks\TramaRamo.AuthoringChecks','TramaRamo.DesktopChecks\TramaRamo.DesktopChecks','TramaRamo.FlowChecks\TramaRamo.FlowChecks','TramaRamo.CreationChecks\TramaRamo.CreationChecks')
$projects += 'release-inventory\ReleaseInventoryChecks'
$unknown = @($Only | Where-Object { $_ -notin @($projects | ForEach-Object { Split-Path -Leaf $_ }) })
if ($unknown.Count -gt 0) { throw ('Unknown suite name: '+($unknown -join ', ')) }
$suiteResults = [System.Collections.Generic.List[object]]::new()
$runStarted = [DateTimeOffset]::UtcNow
function Save-SuiteSummary {
    $summary = [ordered]@{ schema='storycanvas-validation-suites-v1'; started_utc=$runStarted; updated_utc=[DateTimeOffset]::UtcNow; source_root=$root; continue_on_failure=[bool]$ContinueOnFailure; suites=@($suiteResults.ToArray()); limitation='Suite exit results only; no derived check total, native acceptance or release promotion.' }
    [System.IO.File]::WriteAllText((Join-Path $out 'suite-summary.json'),($summary | ConvertTo-Json -Depth 12),[System.Text.UTF8Encoding]::new($false))
}
foreach ($project in $projects) {
    $name = Split-Path -Leaf $project
    if ($Only.Count -gt 0 -and $name -notin $Only) { continue }
    $stage = 'build'; $suiteStarted = [DateTimeOffset]::UtcNow
    try {
    $projectFile = Join-Path $root ('tests\'+$project+'.csproj')
    & dotnet build $projectFile -c Release -t:Rebuild -m:1 -nr:false -p:UseSharedCompilation=false -p:BuildInParallel=false 2>&1 | Out-File -LiteralPath (Join-Path $out ($name+'.build.log')) -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw ('Build failed: '+$name) }
    $framework = if ($name.StartsWith('TramaRamo.')) { 'net10.0-windows' } else { 'net10.0' }
    $assembly = Join-Path (Split-Path -Parent $projectFile) ('bin\Release\'+$framework+'\'+$name+'.dll')
    $log = Join-Path $out ($name+'.run.log')
    $stage = 'run'
    if ($name -eq 'ReleaseInventoryChecks') { & dotnet $assembly 2>&1 | Out-File -LiteralPath $log -Encoding utf8 }
    else { & dotnet $assembly $root 2>&1 | Out-File -LiteralPath $log -Encoding utf8 }
    if ($LASTEXITCODE -ne 0) { throw ('Checks failed: '+$name+'; see '+$log) }
    if ($name -eq 'PackageWriterChecks' -or $name -eq 'SaveReliabilityChecks') {
        $result = [System.IO.File]::ReadAllText($log,[System.Text.Encoding]::UTF8) | ConvertFrom-Json
        $hash = (Get-FileHash -LiteralPath (Join-Path $root 'src\TramaRamo.Core\PreservingZip.cs') -Algorithm SHA256).Hash
        $result | Add-Member -NotePropertyName writer_source_sha256 -NotePropertyValue $hash -Force
        $report = if ($name -eq 'PackageWriterChecks') { 'package-writer-v024-check-results.json' } else { 'save-reliability-v024-check-results.json' }
        [System.IO.File]::WriteAllText((Join-Path $root ('docs\'+$report)),($result | ConvertTo-Json -Depth 40),[System.Text.UTF8Encoding]::new($false))
    }
    Write-Output ('Passed '+$name)
    $coreAssembly = Join-Path (Split-Path -Parent $assembly) 'TramaRamo.Core.dll'
    $suiteResults.Add([ordered]@{ name=$name; status='passed'; started_utc=$suiteStarted; ended_utc=[DateTimeOffset]::UtcNow; run_log=$log; checker_sha256=(Get-FileHash -LiteralPath $assembly -Algorithm SHA256).Hash; core_sha256=$(if (Test-Path -LiteralPath $coreAssembly) { (Get-FileHash -LiteralPath $coreAssembly -Algorithm SHA256).Hash } else { $null }) })
    Save-SuiteSummary
    }
    catch {
        $suiteResults.Add([ordered]@{ name=$name; status='failed'; stage=$stage; started_utc=$suiteStarted; ended_utc=[DateTimeOffset]::UtcNow; build_log=(Join-Path $out ($name+'.build.log')); run_log=(Join-Path $out ($name+'.run.log')); detail=$_.Exception.Message })
        Save-SuiteSummary
        if (-not $ContinueOnFailure) { throw }
        Write-Warning ($name+': '+$_.Exception.Message)
    }
}
Save-SuiteSummary
$failedSuites = @($suiteResults | Where-Object { $_.status -eq 'failed' })
if ($failedSuites.Count -gt 0) { throw (($failedSuites.Count.ToString())+' suite(s) failed; see '+(Join-Path $out 'suite-summary.json')) }
