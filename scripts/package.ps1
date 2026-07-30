[CmdletBinding()]
param(
    [switch] $SkipBuild
)

$ErrorActionPreference = 'Stop'

if (-not $SkipBuild) {
    & (Join-Path $PSScriptRoot 'build.ps1') `
        -Configuration Release
}

$sourceExe = Join-Path $PSScriptRoot `
    '..\src\IiqWorksToolbox\bin\Release\IiqWorksToolbox.exe'
$templateRoot = Join-Path $PSScriptRoot `
    '..\packaging\IiqWorksToolbox.Portable'
if (-not (Test-Path -LiteralPath $sourceExe -PathType Leaf)) {
    throw "Release executable was not found: $sourceExe"
}
if (-not (Test-Path -LiteralPath $templateRoot -PathType Container)) {
    throw "Portable template directory was not found: $templateRoot"
}

$version = (Get-Item -LiteralPath $sourceExe).VersionInfo.FileVersion
$distRoot = Join-Path $PSScriptRoot '..\dist'
$packageName = "IiqWorksToolbox-$version-portable"
$staging = [IO.Path]::GetFullPath((Join-Path $distRoot $packageName))
$zipPath = [IO.Path]::GetFullPath((Join-Path $distRoot "$packageName.zip"))
$expectedDist = [IO.Path]::GetFullPath($distRoot)
if (-not $staging.StartsWith(
    ($expectedDist + [IO.Path]::DirectorySeparatorChar),
    [StringComparison]::OrdinalIgnoreCase
)) {
    throw 'Portable staging directory failed the safety check.'
}

New-Item -ItemType Directory -Path $distRoot -Force | Out-Null
if (Test-Path -LiteralPath $staging) {
    Remove-Item -LiteralPath $staging -Recurse -Force
}
if (Test-Path -LiteralPath $zipPath) {
    Remove-Item -LiteralPath $zipPath -Force
}
New-Item -ItemType Directory -Path $staging | Out-Null

Copy-Item -LiteralPath $sourceExe `
    -Destination (Join-Path $staging 'IiqWorksToolbox.exe')
foreach ($name in @(
    'Install.ps1',
    'Uninstall.ps1',
    'Install.cmd',
    'Uninstall.cmd',
    'LicenseAutomation.cmd',
    'README.txt'
)) {
    Copy-Item -LiteralPath (Join-Path $templateRoot $name) `
        -Destination (Join-Path $staging $name)
}
Copy-Item -LiteralPath (Join-Path $templateRoot 'LicenseAutomation') `
    -Destination (Join-Path $staging 'LicenseAutomation') `
    -Recurse

# Windows PowerShell 5 treats UTF-8 without a BOM as an ANSI file.  Keep every
# packaged PowerShell entry point unambiguous so Chinese labels and warnings
# work on English and Chinese Windows installations.
$utf8WithBom = New-Object System.Text.UTF8Encoding($true)
Get-ChildItem -LiteralPath $staging -Filter '*.ps1' -File -Recurse |
    ForEach-Object {
        $scriptText = [IO.File]::ReadAllText(
            $_.FullName,
            [Text.Encoding]::UTF8
        )
        [IO.File]::WriteAllText(
            $_.FullName,
            $scriptText,
            $utf8WithBom
        )
    }

$manifest = [ordered] @{
    product = 'iiQWorks.Sim Plugin Toolbox'
    version = $version
    targetFramework = '.NET Framework 4.8'
    executableSha256 = (
        Get-FileHash `
            -LiteralPath (Join-Path $staging 'IiqWorksToolbox.exe') `
            -Algorithm SHA256
    ).Hash
    files = @(
        Get-ChildItem -LiteralPath $staging -File -Recurse |
            Sort-Object FullName |
            ForEach-Object {
                [ordered] @{
                    name = $_.FullName.Substring(
                        $staging.Length + 1
                    )
                    length = $_.Length
                    sha256 = (
                        Get-FileHash -LiteralPath $_.FullName `
                            -Algorithm SHA256
                    ).Hash
                }
            }
    )
}
$manifest |
    ConvertTo-Json -Depth 5 |
    Set-Content -LiteralPath (Join-Path $staging 'manifest.json') `
        -Encoding UTF8

Compress-Archive -LiteralPath $staging -DestinationPath $zipPath `
    -CompressionLevel Optimal

[pscustomobject] @{
    Version = $version
    Folder = $staging
    Zip = $zipPath
    ZipSha256 = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash
}
