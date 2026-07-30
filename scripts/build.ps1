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
    'C:\Program Files\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe'
)
$msbuild = $msbuildCandidates |
    Where-Object { Test-Path -LiteralPath $_ } |
    Select-Object -First 1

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
