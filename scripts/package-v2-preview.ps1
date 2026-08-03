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
$sourceConfig = $sourceExe + '.config'
$templateRoot = Join-Path $PSScriptRoot `
    '..\packaging\IiqWorksToolbox.V2Preview'
if (-not (Test-Path -LiteralPath $sourceExe -PathType Leaf)) {
    throw "Release executable was not found: $sourceExe"
}
if (-not (Test-Path -LiteralPath $sourceConfig -PathType Leaf)) {
    throw "Release executable configuration was not found: $sourceConfig"
}
if (-not (Test-Path -LiteralPath $templateRoot -PathType Container)) {
    throw "V2 Preview template directory was not found: $templateRoot"
}

$version = (Get-Item -LiteralPath $sourceExe).VersionInfo.FileVersion
if ([string]::IsNullOrWhiteSpace($version)) {
    throw 'Release executable does not contain a file version.'
}
$distRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\dist'))
$packageName = "IiqWorksToolbox-V2-Preview-$version"
$staging = [IO.Path]::GetFullPath((Join-Path $distRoot $packageName))
$zipPath = [IO.Path]::GetFullPath((Join-Path $distRoot "$packageName.zip"))
$distPrefix = $distRoot.TrimEnd(
    [IO.Path]::DirectorySeparatorChar,
    [IO.Path]::AltDirectorySeparatorChar
) + [IO.Path]::DirectorySeparatorChar
foreach ($target in @($staging, $zipPath)) {
    if (-not $target.StartsWith(
        $distPrefix,
        [StringComparison]::OrdinalIgnoreCase
    )) {
        throw "V2 Preview package path escaped dist: $target"
    }
}

New-Item -ItemType Directory -Path $distRoot -Force | Out-Null
if (Test-Path -LiteralPath $staging) {
    Remove-Item -LiteralPath $staging -Recurse -Force
}
if (Test-Path -LiteralPath $zipPath) {
    Remove-Item -LiteralPath $zipPath -Force
}
New-Item -ItemType Directory -Path $staging | Out-Null

$packagedExecutable = Join-Path $staging `
    'IiqWorksToolbox-V2-Preview.exe'
$packagedConfiguration = $packagedExecutable + '.config'
Copy-Item -LiteralPath $sourceExe -Destination $packagedExecutable
Copy-Item -LiteralPath $sourceConfig -Destination $packagedConfiguration
foreach ($name in @(
    'Install-V2-Preview.ps1',
    'Uninstall-V2-Preview.ps1',
    'README.txt'
)) {
    Copy-Item -LiteralPath (Join-Path $templateRoot $name) `
        -Destination (Join-Path $staging $name)
}

# Windows PowerShell 5 treats UTF-8 without a BOM as ANSI. Package scripts
# with a BOM while keeping tracked source files as ordinary UTF-8 text.
$utf8WithBom = New-Object System.Text.UTF8Encoding($true)
foreach ($script in Get-ChildItem -LiteralPath $staging `
    -Filter '*.ps1' `
    -File) {
    $scriptText = [IO.File]::ReadAllText(
        $script.FullName,
        [Text.Encoding]::UTF8
    )
    [IO.File]::WriteAllText(
        $script.FullName,
        $scriptText,
        $utf8WithBom
    )
}

$manifest = [ordered] @{
    schemaVersion = 1
    product = 'iiQWorks.Sim Plugin Toolbox V2 Preview'
    channel = 'preview'
    version = $version
    targetFramework = '.NET Framework 4.8'
    executableFileName = 'IiqWorksToolbox-V2-Preview.exe'
    executableSha256 = (
        Get-FileHash -LiteralPath $packagedExecutable -Algorithm SHA256
    ).Hash
    configurationFileName = 'IiqWorksToolbox-V2-Preview.exe.config'
    configurationSha256 = (
        Get-FileHash -LiteralPath $packagedConfiguration -Algorithm SHA256
    ).Hash
    files = @(
        Get-ChildItem -LiteralPath $staging -File |
            Sort-Object Name |
            ForEach-Object {
                [ordered] @{
                    name = $_.Name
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

Compress-Archive -LiteralPath $staging `
    -DestinationPath $zipPath `
    -CompressionLevel Optimal

[pscustomobject] @{
    Channel = 'preview'
    Version = $version
    Folder = $staging
    Zip = $zipPath
    ZipSha256 = (
        Get-FileHash -LiteralPath $zipPath -Algorithm SHA256
    ).Hash
}
