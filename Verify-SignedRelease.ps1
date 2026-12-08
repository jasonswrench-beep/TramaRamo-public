param(
    [Parameter(Mandatory = $true)][string]$PublishedDirectory,
    [Parameter(Mandatory = $true)][string]$InstallerPath,
    [Parameter(Mandatory = $true)][string]$ExpectedSignerSubject
)
$ErrorActionPreference = 'Stop'
if ([System.Environment]::OSVersion.Platform -ne [System.PlatformID]::Win32NT) { throw 'TramaRamo signature verification must run on Windows.' }
if ([string]::IsNullOrWhiteSpace($ExpectedSignerSubject) -or $ExpectedSignerSubject -ne $ExpectedSignerSubject.Trim()) { throw 'Supply the exact nonblank signer certificate subject.' }
$releaseRoot = [System.IO.Path]::GetFullPath($PublishedDirectory).TrimEnd('\')
if (-not [System.IO.Directory]::Exists($releaseRoot)) { throw 'The published directory does not exist.' }
$installer = [System.IO.Path]::GetFullPath($InstallerPath)
if (-not [System.IO.File]::Exists($installer)) { throw 'The installer does not exist.' }
$signTool = Get-Command 'signtool.exe' -CommandType Application -ErrorAction Stop
$paths = @(
    [System.IO.Path]::Combine($releaseRoot, 'TramaRamo.exe'),
    [System.IO.Path]::Combine($releaseRoot, 'TramaRamo.dll'),
    [System.IO.Path]::Combine($releaseRoot, 'TramaRamo.Core.dll'),
    $installer
)
if (($paths | Select-Object -Unique).Count -ne 4) { throw 'The installer must be separate from the three published TramaRamo binaries.' }
$evidence = foreach ($path in $paths) {
    if (-not [System.IO.File]::Exists($path)) { throw ('Required signed file is missing: ' + $path) }
    $item = Get-Item -LiteralPath $path -Force
    if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) { throw ('Signed files cannot be links or reparse points: ' + $path) }
    $signature = Get-AuthenticodeSignature -LiteralPath $path
    if ($signature.Status -ne [System.Management.Automation.SignatureStatus]::Valid) { throw ('Authenticode status is not Valid: ' + $path + ' | ' + $signature.StatusMessage) }
    if ($null -eq $signature.SignerCertificate -or $signature.SignerCertificate.Subject -cne $ExpectedSignerSubject) { throw ('Signer subject does not match exactly: ' + $path) }
    if ($null -eq $signature.TimeStamperCertificate) { throw ('A trusted timestamp is missing: ' + $path) }
    & $signTool.Source verify /pa /all /v $path | Out-Null
    if ($LASTEXITCODE -ne 0) { throw ('signtool trust verification failed: ' + $path) }
    $hash = Get-FileHash -LiteralPath $path -Algorithm SHA256
    [ordered]@{
        path = $item.FullName
        size = $item.Length
        sha256 = $hash.Hash
        status = $signature.Status.ToString()
        signerSubject = $signature.SignerCertificate.Subject
        signerThumbprint = $signature.SignerCertificate.Thumbprint
        signerNotBeforeUtc = $signature.SignerCertificate.NotBefore.ToUniversalTime().ToString('O')
        signerNotAfterUtc = $signature.SignerCertificate.NotAfter.ToUniversalTime().ToString('O')
        timestampSubject = $signature.TimeStamperCertificate.Subject
        timestampThumbprint = $signature.TimeStamperCertificate.Thumbprint
        signtoolPolicy = 'pa/all'
    }
}
[ordered]@{
    status = 'passed'
    verifiedUtc = [System.DateTimeOffset]::UtcNow.ToString('O')
    expectedSignerSubject = $ExpectedSignerSubject
    files = @($evidence)
    limitations = @(
        'Read-only signature/trust evidence only; rerun after any byte or installer change.',
        'Release inventory, installer behavior, malware/vulnerability review and SmartScreen reputation remain separate gates.'
    )
} | ConvertTo-Json -Depth 6
