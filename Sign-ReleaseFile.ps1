param(
    [string[]]$Path = @(),
    [string]$Description = 'TramaRamo',
    [switch]$Ready,
    [switch]$SignToolPath
)
# Signs TramaRamo release files with Azure Artifact Signing and timestamps every signature. Build-Installer.ps1 -Sign calls it
# for TramaRamo.exe, TramaRamo.dll and TramaRamo.Core.dll before they go into the MSI, and then for the MSI.
#   Sign-ReleaseFile.ps1 -Path 'a.exe|b.dll'   sign each file that is not signed and timestamped yet, then check it
#   Sign-ReleaseFile.ps1 -Ready                say whether everything signing needs is here; signs nothing, asks Azure nothing
#   Sign-ReleaseFile.ps1 -SignToolPath         print the signtool.exe it would use
#
# A file only counts as signed when its signature is valid AND timestamped: an Artifact Signing certificate lasts three days,
# and a signature without a timestamp stops validating when it runs out.
#
# The account details come from the environment, never from the repository:
#   TRAMARAMO_SIGN_ENDPOINT   the account's regional address, such as https://eus.codesigning.azure.net/
#   TRAMARAMO_SIGN_ACCOUNT    the Artifact Signing account name
#   TRAMARAMO_SIGN_PROFILE    the certificate profile name
#   TRAMARAMO_SIGN_PUBLISHER  the signer name every signature must show
#   TRAMARAMO_SIGN_DLIB       optional: Azure.CodeSigning.Dlib.dll (x64, NuGet package Microsoft.ArtifactSigning.Client);
#                             by default %USERPROFILE%\Tools\artifact-signing\bin\x64\Azure.CodeSigning.Dlib.dll
#   TRAMARAMO_SIGNTOOL        optional: signtool.exe; by default the newest x64 one in the Windows Kits, 10.0.22621 or later
#                             (an older one, and 10.0.20348, do not work with Microsoft's signing library)
#   TRAMARAMO_SIGN_DRY_RUN=1  print the signtool commands instead of running them
# Signing in is Azure's own (DefaultAzureCredential): on a person's computer, az login first. Nothing secret is stored here.
$ErrorActionPreference = 'Stop'
$timestampUrl = 'http://timestamp.acs.microsoft.com'
$dryRun = $env:TRAMARAMO_SIGN_DRY_RUN -eq '1'

function Get-SignSettings {
    $names = [ordered]@{ Endpoint = 'TRAMARAMO_SIGN_ENDPOINT'; CodeSigningAccountName = 'TRAMARAMO_SIGN_ACCOUNT'; CertificateProfileName = 'TRAMARAMO_SIGN_PROFILE' }
    $found = [ordered]@{}
    $missing = @()
    foreach ($key in $names.Keys) {
        $value = [Environment]::GetEnvironmentVariable($names[$key])
        if ([string]::IsNullOrWhiteSpace($value)) { $missing += $names[$key] } else { $found[$key] = $value.Trim() }
    }
    if ($missing) { throw ('These are not set: ' + ($missing -join ', ') + '. They name the Artifact Signing account.') }
    if ($found.Endpoint -notmatch '^https://[a-z0-9]+\.codesigning\.azure\.net/?$') { throw ('TRAMARAMO_SIGN_ENDPOINT should look like https://eus.codesigning.azure.net/ (it is ' + $found.Endpoint + ').') }
    return $found
}

function Get-SdkVersion([string]$File) {
    foreach ($part in $File.Split('\')) { if ($part -match '^\d+\.\d+\.\d+\.\d+$') { return [version]$part } }
    return $null
}

function Find-SignTool {
    if ($env:TRAMARAMO_SIGNTOOL) {
        if (-not [IO.File]::Exists($env:TRAMARAMO_SIGNTOOL)) { throw ('TRAMARAMO_SIGNTOOL names a file that is not there: ' + $env:TRAMARAMO_SIGNTOOL) }
        return $env:TRAMARAMO_SIGNTOOL
    }
    $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    $usable = @(Get-ChildItem -Path $kits -Filter signtool.exe -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.Directory.Name -eq 'x64' } |
        ForEach-Object { [pscustomobject]@{ Path = $_.FullName; Version = (Get-SdkVersion $_.FullName) } } |
        Where-Object { $_.Version -and $_.Version -ge [version]'10.0.22621.0' -and -not ($_.Version.Major -eq 10 -and $_.Version.Minor -eq 0 -and $_.Version.Build -eq 20348) } |
        Sort-Object Version)
    if (-not $usable) { throw 'No x64 signtool.exe from Windows SDK 10.0.22621 or later is in the Windows Kits folder. Set TRAMARAMO_SIGNTOOL.' }
    return $usable[-1].Path
}

function Find-Dlib {
    $dlib = if ($env:TRAMARAMO_SIGN_DLIB) { $env:TRAMARAMO_SIGN_DLIB } else { Join-Path $env:USERPROFILE 'Tools\artifact-signing\bin\x64\Azure.CodeSigning.Dlib.dll' }
    if (-not [IO.File]::Exists($dlib)) { throw ("Microsoft's signing library is not at " + $dlib + '. Set TRAMARAMO_SIGN_DLIB.') }
    return $dlib
}

function Get-SignatureInfo([string]$File) {
    $signature = Get-AuthenticodeSignature -LiteralPath $File
    $name = $null
    if ($signature.SignerCertificate) { $name = $signature.SignerCertificate.GetNameInfo([System.Security.Cryptography.X509Certificates.X509NameType]::SimpleName, $false) }
    return [pscustomobject]@{ Status = [string]$signature.Status; Signer = $name; Timestamped = [bool]$signature.TimeStamperCertificate }
}

function Get-SignatureProblem($Info) {
    if ($Info.Status -ne 'Valid') { if ($Info.Status -eq 'NotSigned') { return 'not signed' } else { return ('signature not valid (' + $Info.Status + ')') } }
    if (-not $Info.Timestamped) { return 'signed but not timestamped' }
    if ($env:TRAMARAMO_SIGN_PUBLISHER -and $Info.Signer -cne $env:TRAMARAMO_SIGN_PUBLISHER) { return ('signed by ' + $Info.Signer + ', not ' + $env:TRAMARAMO_SIGN_PUBLISHER) }
    return $null
}

function Invoke-SignTool([string]$SignTool, [string[]]$Arguments) {
    if ($dryRun) { Write-Output ('would run: "' + $SignTool + '" ' + ($Arguments -join ' ')); return '' }
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { $text = (& $SignTool @Arguments 2>&1 | Out-String) } finally { $ErrorActionPreference = $previous }
    return $text
}

if ($SignToolPath) { Write-Output (Find-SignTool); exit 0 }

if ($Ready) {
    $ok = $true
    $lines = @()
    try { $s = Get-SignSettings; $lines += ('  ok      account ' + $s.CodeSigningAccountName + ', profile ' + $s.CertificateProfileName + ', at ' + $s.Endpoint) } catch { $ok = $false; $lines += ('  MISSING ' + $_.Exception.Message) }
    if ($env:TRAMARAMO_SIGN_PUBLISHER) { $lines += ('  ok      signer name ' + $env:TRAMARAMO_SIGN_PUBLISHER) } else { $ok = $false; $lines += '  MISSING TRAMARAMO_SIGN_PUBLISHER is not set' }
    try { $lines += ('  ok      signtool: ' + (Find-SignTool)) } catch { $ok = $false; $lines += ('  MISSING ' + $_.Exception.Message) }
    try { $lines += ("  ok      Microsoft's signing library: " + (Find-Dlib)) } catch { $ok = $false; $lines += ('  MISSING ' + $_.Exception.Message) }
    $runtimes = ''
    try { $runtimes = (& dotnet --list-runtimes | Out-String) } catch { }
    if ($runtimes -match 'Microsoft\.NETCore\.App 8\.') { $lines += '  ok      .NET 8 runtime (the signing library needs it)' } else { $ok = $false; $lines += '  MISSING .NET 8 runtime (the signing library needs it)' }
    Write-Output 'Signing needs:'
    $lines | ForEach-Object { Write-Output $_ }
    if ($ok) { exit 0 } else { exit 1 }
}

if (-not $Path) { throw 'Give -Path with the files to sign, or -Ready.' }
# Called with -File, a list arrives as one string, so several files are joined with | (never in a Windows path).
$files = foreach ($p in ($Path | ForEach-Object { $_ -split '\|' } | Where-Object { $_ })) {
    $full = [IO.Path]::GetFullPath($p)
    if (-not [IO.File]::Exists($full)) { throw ('There is no file at ' + $full) }
    $full
}
$settings = Get-SignSettings
if (-not $env:TRAMARAMO_SIGN_PUBLISHER) { throw 'TRAMARAMO_SIGN_PUBLISHER is not set, so a signature by anyone else could pass.' }
$signTool = Find-SignTool
$dlib = Find-Dlib
$metadataDir = Join-Path $PSScriptRoot 'dist\signing'
[void][IO.Directory]::CreateDirectory($metadataDir)
$metadata = Join-Path $metadataDir 'metadata.json'
[IO.File]::WriteAllText($metadata, ($settings | ConvertTo-Json), (New-Object Text.UTF8Encoding($false)))

foreach ($file in $files) {
    $name = [IO.Path]::GetFileName($file)
    if ($dryRun) {
        Invoke-SignTool $signTool @('sign', '/v', '/fd', 'SHA256', '/tr', $timestampUrl, '/td', 'SHA256', '/dlib', $dlib, '/dmdf', $metadata, '/d', $Description, $file)
        continue
    }
    $before = Get-SignatureInfo $file
    if (-not (Get-SignatureProblem $before)) { Write-Output ($name + ': already signed by ' + $before.Signer + ' and timestamped, left as it is'); continue }
    if ($before.Status -eq 'Valid' -and $before.Signer -cne $env:TRAMARAMO_SIGN_PUBLISHER) { throw ($name + ' is already signed by ' + $before.Signer + '; it is not ours to change.') }
    $log = ''
    $why = ''
    for ($attempt = 1; $attempt -le 3; $attempt++) {
        $info = Get-SignatureInfo $file
        if ($info.Status -eq 'Valid' -and -not $info.Timestamped) {
            $log += Invoke-SignTool $signTool @('timestamp', '/tr', $timestampUrl, '/td', 'SHA256', $file)
        } elseif ($info.Status -ne 'Valid') {
            $log += Invoke-SignTool $signTool @('sign', '/v', '/fd', 'SHA256', '/tr', $timestampUrl, '/td', 'SHA256', '/dlib', $dlib, '/dmdf', $metadata, '/d', $Description, $file)
        }
        $why = Get-SignatureProblem (Get-SignatureInfo $file)
        if (-not $why) { break }
        if ($attempt -lt 3) { Start-Sleep -Seconds (@(5, 15)[$attempt - 1]) }
    }
    if ($why) { throw ($name + ' was not signed: ' + $why + ".`nWhat signtool said:`n" + $log.Trim()) }
    Write-Output ($name + ': signed and timestamped')
}
