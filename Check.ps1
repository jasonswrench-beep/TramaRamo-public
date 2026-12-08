param([Parameter(Mandatory=$true)][string]$Corpus)
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot '.dotnet-cli'
$env:NUGET_PACKAGES = Join-Path $PSScriptRoot '.nuget-packages'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
& dotnet build (Join-Path $PSScriptRoot 'tests\StoryCanvas.Checks\StoryCanvas.Checks.csproj') -c Release -m:1 -nr:false -p:UseSharedCompilation=false -p:BuildInParallel=false
if ($LASTEXITCODE -ne 0) { throw 'StoryCanvas check build failed.' }
& dotnet (Join-Path $PSScriptRoot 'tests\StoryCanvas.Checks\bin\Release\net10.0\StoryCanvas.Checks.dll') --corpus $Corpus --output (Join-Path $PSScriptRoot 'check-results')
if ($LASTEXITCODE -ne 0) { throw 'StoryCanvas checks failed.' }
