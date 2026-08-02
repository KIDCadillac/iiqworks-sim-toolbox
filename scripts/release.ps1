[CmdletBinding()]
param()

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

& (Join-Path $PSScriptRoot 'build.ps1') -Configuration Release

& python (Join-Path $repoRoot 'tests\test_toolbox.py') -v
if ($LASTEXITCODE -ne 0) {
    throw "Integration tests failed with exit code $LASTEXITCODE."
}

& (Join-Path $PSScriptRoot 'package.ps1') -SkipBuild | Out-Host

$executable = Get-Item -LiteralPath (
    Join-Path $repoRoot 'src\IiqWorksToolbox\bin\Release\IiqWorksToolbox.exe'
)
$version = $executable.VersionInfo.FileVersion
if ([string]::IsNullOrWhiteSpace($version)) {
    throw 'Release executable does not contain a file version.'
}

$packageName = "IiqWorksToolbox-$version-portable.zip"
$packagePath = Join-Path $repoRoot "dist\$packageName"
if (-not (Test-Path -LiteralPath $packagePath -PathType Leaf)) {
    throw "Release package was not created: $packagePath"
}

& (Join-Path $repoRoot 'tests\smoke_package.ps1') | Out-Host

$package = Get-Item -LiteralPath $packagePath
$sha256 = (Get-FileHash -LiteralPath $packagePath -Algorithm SHA256).Hash
$tag = "v$version"
if (& git -C $repoRoot tag --list $tag) {
    throw "Release tag already exists locally: $tag"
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

$manifest = [ordered] @{
    schemaVersion = 1
    channel = 'stable'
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
    notes = @(
        'Fixed Cockpit batch downloads with the official progress, submit, cancel and validation lifecycle.'
        'Added fail-closed cleanup for explicitly selected residual VisualComponents.Engine processes.'
        'Restricted KDM discovery to the official Controller Manager workspace with explicit host and instance binding.'
    )
}

$candidateManifestPath = Join-Path $repoRoot 'dist\candidate-latest.json'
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
    Tag = $tag
    Package = $package.FullName
    PackageSha256 = $sha256
    CandidateUpdateManifest = $candidateManifestPath
    Checksums = Join-Path $repoRoot 'dist\SHA256SUMS.txt'
}
