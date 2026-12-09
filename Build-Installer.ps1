param(
    [string]$ProductCode = '',
    [switch]$Sign,
    [string]$ExpectedSignerSubject = ''
)
# Builds the TramaRamo MSI from the tagged commit with the WiX Toolset (installer\TramaRamo.Installer.wixproj).
# It installs nothing, and it signs only with -Sign. Order:
#   1. Release gate, Before: a clean tree and a tagged HEAD. With -Sign, Sign-ReleaseFile.ps1 -Ready too.
#   2. Build.ps1. With -Sign, Sign-ReleaseFile.ps1 signs TramaRamo.exe, TramaRamo.dll and TramaRamo.Core.dll, so the MSI
#      carries signed program files. Then Inspect-Release.ps1 on the published folder.
#   3. The MSI, with a fresh ProductCode (a new GUID unless one is given) into dist\installer.
#   4. Reads the MSI back: version, UpgradeCode and ProductCode must be what was asked for.
#   5. Inspect-InstallerPlan.ps1 with the MSI's ProductCode and PackageCode against installer\identity-ledger.json.
#   6. Writes dist\installer\ledger-entry.json, the record to add to the ledger once this build is released.
#      With -Sign, Sign-ReleaseFile.ps1 then signs the MSI, and Verify-SignedRelease.ps1 checks all four files against
#      -ExpectedSignerSubject (the exact certificate subject); its report is dist\installer\signature-verification.json.
#   7. Release gate, After: HEAD did not move and the tree is still clean.
# Restoring the WiX SDK downloads the WixToolset.Sdk package from NuGet. Run this only with the owner's yes.
$ErrorActionPreference = 'Stop'
if ([System.Environment]::OSVersion.Platform -ne [System.PlatformID]::Win32NT) { throw 'The TramaRamo installer must be built on Windows.' }
$root = $PSScriptRoot
function Invoke-Child([string]$Script, [string[]]$Arguments) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root $Script) @Arguments
    if ($LASTEXITCODE -ne 0) { throw ($Script + ' failed with exit code ' + $LASTEXITCODE + '.') }
}

$gate = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'Test-ReleaseGate.ps1') -Phase Before
if ($LASTEXITCODE -ne 0) { throw 'The release gate refused this tree; the installer was not built.' }
Write-Output $gate
$commit = (& git -C $root rev-parse HEAD).Trim()
if ($Sign) {
    if ([string]::IsNullOrWhiteSpace($ExpectedSignerSubject)) { throw '-Sign needs -ExpectedSignerSubject, the exact certificate subject every signature must show.' }
    Invoke-Child 'Sign-ReleaseFile.ps1' @('-Ready')
}

$csproj = [xml](Get-Content -LiteralPath (Join-Path $root 'src\TramaRamo.App\TramaRamo.App.csproj') -Raw)
$version = @($csproj.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ })[0]
if ($version -notmatch '^(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,4})$') { throw 'The app project version is not a three-part MSI version.' }
$parts = $version.Split('.')
$payload = Join-Path $root ('dist\v' + $parts[0] + '.' + $parts[1] + '\app')

if ($ProductCode -eq '') { $ProductCode = [guid]::NewGuid().ToString('D').ToUpperInvariant() }
if ($ProductCode -notmatch '^[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}$') { throw 'Use a canonical ProductCode GUID.' }
$ProductCode = $ProductCode.ToUpperInvariant()

Invoke-Child 'Build.ps1' @()
if ($Sign) {
    $binaries = @('TramaRamo.exe', 'TramaRamo.dll', 'TramaRamo.Core.dll') | ForEach-Object { Join-Path $payload $_ }
    Invoke-Child 'Sign-ReleaseFile.ps1' (@('-Description', 'TramaRamo', '-Path') + ($binaries -join '|'))
}
Invoke-Child 'Inspect-Release.ps1' @('-PublishedDirectory', $payload, '-Version', $version)

$env:DOTNET_CLI_HOME = Join-Path $root '.dotnet-cli'
$env:NUGET_PACKAGES = Join-Path $root '.nuget-packages'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$out = Join-Path $root 'dist\installer'
# WiX validates the MSI through the Windows Installer service, which starts on demand; when it cannot be reached in time every ICE
# fails with WIX0217 and error 1719 (seen 2026-12-08, and the same build passed straight after). Only that failure is tried again.
for ($try = 1; $try -le 3; $try++) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $wixOutput = & dotnet build (Join-Path $root 'installer\TramaRamo.Installer.wixproj') -c Release -m:1 -nr:false -p:BuildInParallel=false `
        "-p:PayloadDir=$payload" "-p:ProductVersion=$version" "-p:ProductCode=$ProductCode" -o $out 2>&1
    $wixCode = $LASTEXITCODE
    $ErrorActionPreference = $previous
    $wixOutput | ForEach-Object { Write-Output "$_" }
    if ($wixCode -eq 0) { break }
    $serviceBusy = ($wixOutput | Out-String) -match 'WIX0217' -and ($wixOutput | Out-String) -match 'Windows Installer Service could not be accessed'
    if (-not $serviceBusy -or $try -eq 3) { throw 'The WiX build failed.' }
    Write-Output ('The Windows Installer service could not be reached for the MSI checks; trying the WiX build again (' + ($try + 1) + ' of 3) in 20 seconds.')
    Start-Sleep -Seconds 20
}
# Join-Path returns a PowerShell-wrapped string, which Windows Installer COM rejects (DISP_E_TYPEMISMATCH).
$msi = [string](Join-Path $out ('TramaRamo-' + $version + '-x64.msi'))
if (-not [System.IO.File]::Exists($msi)) { throw ('The MSI was not produced: ' + $msi) }

function Invoke-Com($Target, [string]$Name, [string]$Kind, [object[]]$Arguments) {
    return $Target.GetType().InvokeMember($Name, [System.Reflection.BindingFlags]$Kind, $null, $Target, $Arguments)
}
$installer = New-Object -ComObject WindowsInstaller.Installer
$database = Invoke-Com $installer 'OpenDatabase' 'InvokeMethod' @($msi, 0)
function Get-MsiProperty([string]$Name) {
    $view = Invoke-Com $database 'OpenView' 'InvokeMethod' @("SELECT ``Value`` FROM ``Property`` WHERE ``Property`` = '$Name'")
    [void](Invoke-Com $view 'Execute' 'InvokeMethod' $null)
    $record = Invoke-Com $view 'Fetch' 'InvokeMethod' $null
    $value = if ($null -eq $record) { '' } else { Invoke-Com $record 'StringData' 'GetProperty' @(1) }
    [void](Invoke-Com $view 'Close' 'InvokeMethod' $null)
    if ($null -ne $record) { [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($record) }
    [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($view)
    return $value
}
$msiVersion = Get-MsiProperty 'ProductVersion'
$msiProductCode = (Get-MsiProperty 'ProductCode').Trim('{', '}').ToUpperInvariant()
$msiUpgradeCode = (Get-MsiProperty 'UpgradeCode').Trim('{', '}').ToUpperInvariant()
$summary = Invoke-Com $installer 'SummaryInformation' 'GetProperty' @($msi, 0)
$packageCode = ([string](Invoke-Com $summary 'Property' 'GetProperty' @(9))).Trim('{', '}').ToUpperInvariant()
[void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($summary)
[void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($database)
[void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($installer)
# Every view and record above holds the MSI open until it is released; a held file cannot be signed (2026-12-08: signtool
# "The file is being used by another process"). Let go of all of them before anything writes to the MSI.
$summary = $null; $database = $null; $installer = $null
[GC]::Collect(); [GC]::WaitForPendingFinalizers(); [GC]::Collect()
if ($msiVersion -ne $version) { throw ('MSI ProductVersion ' + $msiVersion + ' is not ' + $version + '.') }
if ($msiProductCode -ne $ProductCode) { throw 'The MSI ProductCode is not the one requested.' }
if ($msiUpgradeCode -ne 'E6D17F93-2B57-4426-943D-3BB7775FDF60') { throw 'The MSI UpgradeCode is not the permanent TramaRamo family code.' }
if ($packageCode -notmatch '^[0-9A-F]{8}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{12}$' -or $packageCode -eq $ProductCode) { throw 'The MSI PackageCode is missing or reuses the ProductCode.' }

$planJson = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'Inspect-InstallerPlan.ps1') `
    -PublishedDirectory $payload -Version $version -ProductCode $ProductCode -PackageCode $packageCode `
    -IdentityLedger (Join-Path $root 'installer\identity-ledger.json')
if ($LASTEXITCODE -ne 0) { throw 'The installer plan inspection refused this build.' }
$planText = ($planJson | Out-String)
$jsonStart = $planText.IndexOf('{')
if ($jsonStart -lt 0) { throw 'The installer plan inspection printed no JSON.' }
$planText = $planText.Substring($jsonStart)
[System.IO.File]::WriteAllText((Join-Path $out 'installer-plan.json'), $planText, (New-Object System.Text.UTF8Encoding($false)))
$plan = $planText | ConvertFrom-Json
$entry = [ordered]@{
    version = $version
    product_code = $ProductCode.ToLowerInvariant()
    package_code = $packageCode.ToLowerInvariant()
    payload_inventory_sha256 = $plan.componentPlan.PayloadInventorySha256
    component_manifest_sha256 = $plan.componentManifest.Utf8Sha256
}
[System.IO.File]::WriteAllText((Join-Path $out 'ledger-entry.json'), ($entry | ConvertTo-Json), (New-Object System.Text.UTF8Encoding($false)))
if ($Sign) {
    $free = $false
    for ($wait = 0; $wait -lt 30 -and -not $free; $wait++) {
        try { $handle = [System.IO.File]::Open($msi, 'Open', 'ReadWrite', 'None'); $handle.Close(); $free = $true } catch { Start-Sleep -Seconds 1 }
    }
    if (-not $free) { throw ('Another program still has the MSI open after 30 seconds, so it cannot be signed: ' + $msi) }
    Invoke-Child 'Sign-ReleaseFile.ps1' @('-Description', ('TramaRamo ' + $version + ' installer'), '-Path', $msi)
    $signTool = (& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'Sign-ReleaseFile.ps1') -SignToolPath | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or -not [System.IO.File]::Exists($signTool)) { throw 'signtool.exe was not found for the signature check.' }
    $env:Path = [System.IO.Path]::GetDirectoryName($signTool) + ';' + $env:Path
    $verified = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'Verify-SignedRelease.ps1') `
        -PublishedDirectory $payload -InstallerPath $msi -ExpectedSignerSubject $ExpectedSignerSubject
    if ($LASTEXITCODE -ne 0) { throw 'Verify-SignedRelease.ps1 refused the signed files.' }
    $verifiedText = ($verified | Out-String)
    [System.IO.File]::WriteAllText((Join-Path $out 'signature-verification.json'), $verifiedText.Substring($verifiedText.IndexOf('{')), (New-Object System.Text.UTF8Encoding($false)))
    Write-Output 'Verify-SignedRelease.ps1 passed: all four files are signed by the expected signer and timestamped.'
}
$msiHash = (Get-FileHash -LiteralPath $msi -Algorithm SHA256).Hash

$after = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'Test-ReleaseGate.ps1') -Phase After -ExpectedCommit $commit
if ($LASTEXITCODE -ne 0) { throw 'The release gate refused the tree after the build; do not sign this MSI.' }
Write-Output $after
Write-Output ('Built ' + $msi)
Write-Output ('MSI SHA-256 ' + $msiHash + '; ProductCode ' + $ProductCode + '; PackageCode ' + $packageCode + '; version ' + $version + $(if ($Sign) { '. Signed and verified.' } else { '. Not signed.' }))
