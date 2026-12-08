param(
    [Parameter(Mandatory = $true)][string]$PublishedDirectory,
    [Parameter(Mandatory = $true)][string]$Version,
    [Parameter(Mandatory = $true)][string]$ProductCode,
    [Parameter(Mandatory = $true)][string]$PackageCode,
    [Parameter(Mandatory = $true)][string]$IdentityLedger
)
$ErrorActionPreference = 'Stop'
if ([System.Environment]::OSVersion.Platform -ne [System.PlatformID]::Win32NT) { throw 'StoryCanvas installer planning inspection must run on Windows.' }
if ($Version -notmatch '^(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})$') { throw 'Use a canonical three-part numeric version.' }
if ($ProductCode -notmatch '^[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}$') { throw 'Use a canonical ProductCode GUID.' }
if ($PackageCode -notmatch '^[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}$') { throw 'Use a canonical PackageCode GUID.' }
$releaseRoot = [System.IO.Path]::GetFullPath($PublishedDirectory)
$ledgerPath = [System.IO.Path]::GetFullPath($IdentityLedger)
if (-not [System.IO.Directory]::Exists($releaseRoot)) { throw 'The published directory does not exist.' }
if (-not [System.IO.File]::Exists($ledgerPath)) { throw 'The identity ledger does not exist.' }

$env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot '.dotnet-cli'
$env:NUGET_PACKAGES = Join-Path $PSScriptRoot '.nuget-packages'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$project = Join-Path $PSScriptRoot 'tests\release-inventory\ReleaseInventoryChecks.csproj'
& dotnet build $project -c Release -m:1 -nr:false -p:BuildInParallel=false -p:UseSharedCompilation=false
if ($LASTEXITCODE -ne 0) { throw 'StoryCanvas installer planning inspection build failed.' }
$checker = Join-Path $PSScriptRoot 'tests\release-inventory\bin\Release\net10.0\ReleaseInventoryChecks.dll'
& dotnet $checker --inspect-installer-plan $releaseRoot $Version $ProductCode $PackageCode $ledgerPath
if ($LASTEXITCODE -ne 0) { throw 'StoryCanvas installer planning evidence did not pass the closed inspection.' }
