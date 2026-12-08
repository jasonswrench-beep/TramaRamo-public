$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot '.dotnet-cli'
$env:NUGET_PACKAGES = Join-Path $PSScriptRoot '.nuget-packages'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
& dotnet build (Join-Path $PSScriptRoot 'src\TramaRamo.App\TramaRamo.App.csproj') -c Release --no-self-contained -t:Rebuild -m:1 -nr:false -p:BuildInParallel=false -p:UseSharedCompilation=false
if ($LASTEXITCODE -ne 0) { throw 'TramaRamo clean source rebuild failed; publish was not attempted.' }
& dotnet publish (Join-Path $PSScriptRoot 'src\TramaRamo.App\TramaRamo.App.csproj') -c Release --no-build --no-self-contained -o (Join-Path $PSScriptRoot 'dist\v1.0\app') -m:1 -nr:false -p:BuildInParallel=false -p:UseSharedCompilation=false -p:CopyOutputSymbolsToPublishDirectory=false -p:AllowedReferenceRelatedFileExtensions=none
if ($LASTEXITCODE -ne 0) { throw 'TramaRamo build failed.' }
Write-Output ('Built ' + (Join-Path $PSScriptRoot 'dist\v1.0\app\TramaRamo.exe'))
