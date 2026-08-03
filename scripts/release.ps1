[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('preview')]
    [string] $Channel,

    [ValidateRange(1, 999)]
    [int] $PreviewIteration = 1,

    [switch] $LatestRelease
)

$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))

$gitStatus = @(
    & git -C $repoRoot status --porcelain --untracked-files=all
)
if ($LASTEXITCODE -ne 0) {
    throw 'Unable to verify the Git working tree before release.'
}
if ($gitStatus.Count -gt 0) {
    throw 'Release must be generated from a clean Git working tree.'
}

$currentBranch = (& git -C $repoRoot branch --show-current).Trim()
if ($LASTEXITCODE -ne 0 -or $currentBranch -ne 'main') {
    throw 'Release must be generated from the main branch.'
}
$localHead = (& git -C $repoRoot rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($localHead)) {
    throw 'Unable to resolve the local main commit.'
}
$remoteMain = @(
    & git -C $repoRoot ls-remote origin 'refs/heads/main'
)
if ($LASTEXITCODE -ne 0 -or $remoteMain.Count -ne 1) {
    throw 'Unable to resolve origin/main before release.'
}
$remoteMainFields = @($remoteMain[0] -split '\s+')
if ($remoteMainFields.Count -lt 2 -or
    $remoteMainFields[0] -ne $localHead) {
    throw 'Local main must exactly match origin/main before release.'
}

& (Join-Path $PSScriptRoot 'build.ps1') -Configuration Release

& python (Join-Path $repoRoot 'tests\test_toolbox.py') -v
if ($LASTEXITCODE -ne 0) {
    throw "Integration tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $PSScriptRoot 'package-v2-preview.ps1') `
    -SkipBuild | Out-Host

$executable = Get-Item -LiteralPath (
    Join-Path $repoRoot 'src\IiqWorksToolbox\bin\Release\IiqWorksToolbox.exe'
)
$version = $executable.VersionInfo.FileVersion
if ([string]::IsNullOrWhiteSpace($version)) {
    throw 'Release executable does not contain a file version.'
}

$packageName = "IiqWorksToolbox-V2-Preview-$version.zip"
$packagePath = Join-Path $repoRoot "dist\$packageName"
if (-not (Test-Path -LiteralPath $packagePath -PathType Leaf)) {
    throw "Release package was not created: $packagePath"
}

& (Join-Path $repoRoot 'tests\smoke_v2_preview_package.ps1') `
    -PackageZip $packagePath | Out-Host

$package = Get-Item -LiteralPath $packagePath
$sha256 = (Get-FileHash -LiteralPath $packagePath -Algorithm SHA256).Hash
$tag = if ($LatestRelease) {
    "v$version"
}
else {
    "v$version-preview.$PreviewIteration"
}
if (& git -C $repoRoot tag --list $tag) {
    throw "Release tag already exists locally: $tag"
}
$remoteTag = @(
    & git -C $repoRoot ls-remote `
        --tags `
        origin `
        "refs/tags/$tag"
)
if ($LASTEXITCODE -ne 0) {
    throw 'Unable to verify existing release tags on origin.'
}
if ($remoteTag.Count -gt 0) {
    throw "Release tag already exists on origin: $tag"
}
$releaseUrl = (
    'https://github.com/KIDCadillac/iiqworks-sim-toolbox/releases/tag/' +
    $tag
)
$packageUrl = (
    'https://github.com/KIDCadillac/iiqworks-sim-toolbox/releases/download/' +
    $tag +
    '/' +
    $packageName
)
$releaseNotes = @(
    'Refined the V2 horizontal configuration workbench and fast-switch workflow.'
    'Unified guarded actions with toolbox-themed confirmation and status feedback.'
    'Prepared the GitHub Latest bridge while retaining the V2 Preview update identity for existing clients.'
)
$candidateManifestRelativePath = 'dist\candidate-v2-preview.json'

$manifest = [ordered] @{
    schemaVersion = 1
    channel = $Channel
    version = $version
    publishedAtUtc = (Get-Date).ToUniversalTime().ToString('o')
    releaseUrl = $releaseUrl
    package = [ordered] @{
        fileName = $packageName
        url = $packageUrl
        sha256 = $sha256
        size = $package.Length
    }
    targetFramework = '.NET Framework 4.8'
    minimumWindows = 'Windows 10'
    notes = $releaseNotes
}

$candidateManifestPath = Join-Path $repoRoot `
    $candidateManifestRelativePath
$manifest |
    ConvertTo-Json -Depth 6 |
    Set-Content -LiteralPath $candidateManifestPath `
        -Encoding UTF8

$checksumLine = "$sha256  $packageName"
Set-Content -LiteralPath (Join-Path $repoRoot 'dist\SHA256SUMS.txt') `
    -Value $checksumLine `
    -Encoding ASCII

[pscustomobject] @{
    Version = $version
    Channel = $Channel
    Tag = $tag
    LatestRelease = [bool] $LatestRelease
    Package = $package.FullName
    PackageSha256 = $sha256
    CandidateUpdateManifest = $candidateManifestPath
    Checksums = Join-Path $repoRoot 'dist\SHA256SUMS.txt'
}
