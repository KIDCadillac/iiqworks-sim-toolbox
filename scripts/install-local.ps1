[CmdletBinding()]
param(
    [switch] $SkipBuild
)

$ErrorActionPreference = 'Stop'

if (-not $SkipBuild) {
    & (Join-Path $PSScriptRoot 'build.ps1') -Configuration Release
}

$source = Join-Path `
    $PSScriptRoot `
    '..\src\IiqWorksToolbox\bin\Release\IiqWorksToolbox.exe'
if (-not (Test-Path -LiteralPath $source)) {
    throw "Toolbox executable was not found: $source"
}

$installRoot = Join-Path `
    ([Environment]::GetFolderPath('LocalApplicationData')) `
    'Programs\IiqWorksToolbox'
New-Item -ItemType Directory -Path $installRoot -Force | Out-Null

$fileVersion = (Get-Item -LiteralPath $source).VersionInfo.FileVersion
if ([string]::IsNullOrWhiteSpace($fileVersion)) {
    throw 'Toolbox build does not contain a file version.'
}
$target = Join-Path $installRoot "IiqWorksToolbox-$fileVersion.exe"
Copy-Item -LiteralPath $source -Destination $target -Force
$portableRoot = Join-Path $PSScriptRoot `
    '..\packaging\IiqWorksToolbox.Portable'
$automationSource = Join-Path $portableRoot 'LicenseAutomation'
$automationTarget = Join-Path $installRoot 'LicenseAutomation'
$automationLauncherSource = Join-Path $portableRoot 'LicenseAutomation.cmd'
$automationLauncherTarget = Join-Path $installRoot 'LicenseAutomation.cmd'
if (-not (Test-Path -LiteralPath $automationSource -PathType Container) -or
    -not (Test-Path -LiteralPath $automationLauncherSource -PathType Leaf)) {
    throw 'License automation template files were not found.'
}
New-Item -ItemType Directory -Path $automationTarget -Force | Out-Null
Copy-Item -Path (Join-Path $automationSource '*') `
    -Destination $automationTarget `
    -Recurse `
    -Force
Copy-Item -LiteralPath $automationLauncherSource `
    -Destination $automationLauncherTarget `
    -Force

$desktop = [Environment]::GetFolderPath('Desktop')
$shortcutName = 'iiQWorks ' + (
    -join ([char[]] @(0x63D2, 0x4EF6, 0x5DE5, 0x5177, 0x7BB1))
) + '.lnk'
$shortcutPath = Join-Path $desktop $shortcutName
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $target
$shortcut.WorkingDirectory = $installRoot
$shortcut.IconLocation = "$target,0"
$shortcut.Description = 'iiQWorks.Sim license and KOP profile toolbox'
$shortcut.Save()

$automationShortcutName = 'iiQWorks ' + (
    -join ([char[]] @(
        0x8BB8, 0x53EF, 0x8BC1, 0x81EA, 0x52A8, 0x5316
    ))
) + '.lnk'
$automationShortcutPath = Join-Path $desktop $automationShortcutName
$automationShortcut = $shell.CreateShortcut($automationShortcutPath)
$automationShortcut.TargetPath = $automationLauncherTarget
$automationShortcut.WorkingDirectory = $installRoot
$automationShortcut.IconLocation = "$target,0"
$automationShortcut.Description =
    'iiQWorks.Sim license mode and cache automation'
$automationShortcut.Save()

$sourceHash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
$targetHash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
if ($sourceHash -ne $targetHash) {
    throw 'Installed executable hash does not match the build output.'
}

$obsoleteExecutables = @(
    Get-ChildItem -LiteralPath $installRoot -File |
        Where-Object {
            (
                $_.Name -like 'IiqWorksToolbox-*.exe' -or
                $_.Name -eq 'IiqWorksToolbox.exe'
            ) -and
            $_.FullName -ne $target
        }
)
$deferredObsoleteExecutables = @()
foreach ($obsolete in $obsoleteExecutables) {
    $resolvedObsolete = [IO.Path]::GetFullPath($obsolete.FullName)
    if ([IO.Path]::GetDirectoryName($resolvedObsolete) -ne $installRoot) {
        throw "Obsolete executable escaped install root: $resolvedObsolete"
    }

    try {
        Remove-Item -LiteralPath $resolvedObsolete -Force
    } catch [System.IO.IOException] {
        $deferredObsoleteExecutables += $resolvedObsolete
    } catch [System.UnauthorizedAccessException] {
        $deferredObsoleteExecutables += $resolvedObsolete
    }
}

[pscustomobject]@{
    Executable = $target
    Shortcut = $shortcutPath
    LicenseAutomationShortcut = $automationShortcutPath
    LicenseAutomation = $automationLauncherTarget
    Sha256 = $targetHash
    RemovedOldVersions =
        $obsoleteExecutables.Count - $deferredObsoleteExecutables.Count
    DeferredOldVersions = $deferredObsoleteExecutables.Count
}
