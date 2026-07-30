[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$iconGenerator = Join-Path $PSScriptRoot 'generate-icon.ps1'
$project = Join-Path $PSScriptRoot '..\src\IiqWorksToolbox\IiqWorksToolbox.csproj'
$msbuildCandidates = @(
    'C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe'
    'C:\Program Files\Microsoft Visual Studio\2022\Professional\MSBuild\Current\Bin\MSBuild.exe'
    'C:\Program Files\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\MSBuild.exe'
    'C:\Program Files\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe'
)
$msbuild = $null
$vswhere = Join-Path ${env:ProgramFiles(x86)} `
    'Microsoft Visual Studio\Installer\vswhere.exe'
if (Test-Path -LiteralPath $vswhere -PathType Leaf) {
    $discovered = & $vswhere `
        -latest `
        -products '*' `
        -requires Microsoft.Component.MSBuild `
        -find 'MSBuild\**\Bin\MSBuild.exe' |
        Select-Object -First 1
    if ($discovered) {
        $msbuild = [IO.Path]::GetFullPath($discovered)
    }
}

if (-not $msbuild) {
    $pathCommand = Get-Command MSBuild.exe -ErrorAction SilentlyContinue
    if ($pathCommand) {
        $msbuild = $pathCommand.Source
    }
}

if (-not $msbuild) {
    $msbuild = $msbuildCandidates |
    Where-Object { Test-Path -LiteralPath $_ } |
    Select-Object -First 1
}

if (-not $msbuild) {
    throw 'Visual Studio 2022 MSBuild was not found.'
}

& $iconGenerator | Out-Host

& $msbuild `
    $project `
    /nologo `
    /m `
    /t:Rebuild `
    /p:Configuration=$Configuration `
    /p:Platform=AnyCPU

if ($LASTEXITCODE -ne 0) {
    throw "IiqWorksToolbox build failed with exit code $LASTEXITCODE."
}

$output = Join-Path `
    $PSScriptRoot `
    "..\src\IiqWorksToolbox\bin\$Configuration\IiqWorksToolbox.exe"
if (-not (Test-Path -LiteralPath $output)) {
    throw "Build output was not created: $output"
}

Get-Item -LiteralPath $output |
    Select-Object FullName, Length, LastWriteTime
