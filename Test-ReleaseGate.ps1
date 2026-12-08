param(
    [ValidateSet('Before', 'After')][string]$Phase = 'Before',
    [string]$ExpectedCommit = ''
)
# Security review T-L5: the owner's release rule as a gate. Run it with -Phase Before before building, packaging or
# signing a release, and with -Phase After -ExpectedCommit <the commit it printed> once the build is done. It refuses an
# uncommitted tree (git status --porcelain must print nothing), an untagged HEAD (git describe --exact-match --tags HEAD
# must name a tag) and, after the build, a HEAD that moved. Build outputs (bin, obj, dist, check-results) are ignored by
# git, so building does not dirty the tree. It changes nothing. Exit codes: 0 passed, 2 not a repository, 3 uncommitted
# changes, 4 untagged HEAD, 5 -ExpectedCommit missing, 6 HEAD moved.
$ErrorActionPreference = 'Continue'
$root = $PSScriptRoot
function Invoke-Git([string[]]$Arguments) {
    $output = & git -C $root @Arguments 2>$null
    return [pscustomobject]@{ Code = $LASTEXITCODE; Text = (($output | Out-String).Trim()) }
}
function Stop-Gate([int]$Code, [string]$Message) { [Console]::Error.WriteLine("Release gate: $Message"); exit $Code }
$status = Invoke-Git @('status', '--porcelain')
if ($status.Code -ne 0) { Stop-Gate 2 'this folder is not a readable git repository.' }
if ($status.Text.Length -gt 0) { Stop-Gate 3 "the tree has uncommitted changes. Commit everything first.`n$($status.Text)" }
$tag = Invoke-Git @('describe', '--exact-match', '--tags', 'HEAD')
if ($tag.Code -ne 0 -or $tag.Text.Length -eq 0) { Stop-Gate 4 'HEAD carries no tag. Tag the release commit before building or signing.' }
$head = Invoke-Git @('rev-parse', 'HEAD')
if ($Phase -eq 'After') {
    if ($ExpectedCommit.Length -eq 0) { Stop-Gate 5 '-Phase After needs -ExpectedCommit, the commit -Phase Before printed.' }
    if ($head.Text -ne $ExpectedCommit) { Stop-Gate 6 "HEAD moved during the build ($ExpectedCommit to $($head.Text))." }
}
Write-Output "Release gate passed ($Phase): tag $($tag.Text) at commit $($head.Text)."
exit 0
