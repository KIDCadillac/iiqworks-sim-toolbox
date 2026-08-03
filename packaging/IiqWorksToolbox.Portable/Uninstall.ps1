[CmdletBinding()]
param(
    [string] $InstallRootOverride,
    [string] $DesktopOverride,
    [string] $ProgramsOverride,
    [switch] $SkipRegistry
)

$ErrorActionPreference = 'Stop'

$localAppData = [Environment]::GetFolderPath('LocalApplicationData')
$installRoot = if ([string]::IsNullOrWhiteSpace($InstallRootOverride)) {
    [IO.Path]::GetFullPath(
        (Join-Path $localAppData 'Programs\IiqWorksToolbox')
    )
} else {
    [IO.Path]::GetFullPath($InstallRootOverride)
}
$expectedRoot = [IO.Path]::GetFullPath(
    $(if ([string]::IsNullOrWhiteSpace($InstallRootOverride)) {
        Join-Path $localAppData 'Programs\IiqWorksToolbox'
    } else {
        $InstallRootOverride
    })
)
if ($installRoot -ne $expectedRoot -or (
    [string]::IsNullOrWhiteSpace($InstallRootOverride) -and
    -not $installRoot.StartsWith(
        ([IO.Path]::GetFullPath($localAppData) + [IO.Path]::DirectorySeparatorChar),
        [StringComparison]::OrdinalIgnoreCase
    ))) {
    throw 'Resolved uninstall directory failed the safety check.'
}

$installRootPrefix = $installRoot.TrimEnd(
    [IO.Path]::DirectorySeparatorChar,
    [IO.Path]::AltDirectorySeparatorChar
) + [IO.Path]::DirectorySeparatorChar
$processes = Get-Process -ErrorAction SilentlyContinue |
    Where-Object {
        if ($_.ProcessName -notlike 'IiqWorksToolbox*') {
            return $false
        }

        $processPath = $null
        try {
            $processPath = $_.Path
        } catch {
        }

        if ([string]::IsNullOrWhiteSpace($processPath)) {
            # A normal uninstall remains fail-closed when the process path
            # cannot be inspected. An explicitly isolated install root may
            # coexist with the user's separately installed toolbox.
            return [string]::IsNullOrWhiteSpace($InstallRootOverride)
        }

        $resolvedProcessPath = [IO.Path]::GetFullPath($processPath)
        return $resolvedProcessPath.StartsWith(
            $installRootPrefix,
            [StringComparison]::OrdinalIgnoreCase
        )
    }
if ($processes) {
    throw 'Close IiqWorksToolbox before uninstalling.'
}

$shortcutName = 'iiQWorks ' + (
    -join ([char[]] @(0x63D2, 0x4EF6, 0x5DE5, 0x5177, 0x7BB1))
) + '.lnk'
$automationShortcutName = 'iiQWorks ' + (
    -join ([char[]] @(
        0x8BB8, 0x53EF, 0x8BC1, 0x81EA, 0x52A8, 0x5316
    ))
) + '.lnk'
$desktopRoot = if ([string]::IsNullOrWhiteSpace($DesktopOverride)) {
    [Environment]::GetFolderPath('Desktop')
} else {
    [IO.Path]::GetFullPath($DesktopOverride)
}
$desktopShortcut = Join-Path $desktopRoot $shortcutName
$desktopAutomationShortcut = Join-Path `
    $desktopRoot `
    $automationShortcutName
$programsRoot = if ([string]::IsNullOrWhiteSpace($ProgramsOverride)) {
    [Environment]::GetFolderPath('Programs')
} else {
    [IO.Path]::GetFullPath($ProgramsOverride)
}
$startMenuRoot = Join-Path $programsRoot 'iiQWorks Plugin Toolbox'
$startShortcut = Join-Path $startMenuRoot $shortcutName
$startAutomationShortcut = Join-Path `
    $startMenuRoot `
    $automationShortcutName

foreach ($shortcut in @(
    $desktopShortcut
    $desktopAutomationShortcut
    $startShortcut
    $startAutomationShortcut
)) {
    if (Test-Path -LiteralPath $shortcut -PathType Leaf) {
        Remove-Item -LiteralPath $shortcut -Force
    }
}
if (Test-Path -LiteralPath $startMenuRoot -PathType Container) {
    $remaining = Get-ChildItem -LiteralPath $startMenuRoot -Force
    if (-not $remaining) {
        Remove-Item -LiteralPath $startMenuRoot -Force
    }
}

if (-not $SkipRegistry) {
    $uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\IiqWorksToolbox'
    if (Test-Path -LiteralPath $uninstallKey) {
        Remove-Item -LiteralPath $uninstallKey -Recurse -Force
    }
}

if (Test-Path -LiteralPath $installRoot -PathType Container) {
    Remove-Item -LiteralPath $installRoot -Recurse -Force
}

Write-Host ''
Write-Host 'iiQWorks.Sim Plugin Toolbox has been uninstalled.' `
    -ForegroundColor Green
Write-Host 'KUKA profiles, option packages and toolbox backups were not removed.'
