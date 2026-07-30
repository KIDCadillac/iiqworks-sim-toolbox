[CmdletBinding()]
param(
    [string] $InstallRootOverride,
    [string] $DesktopOverride,
    [string] $ProgramsOverride,
    [switch] $SkipRegistry
)

$ErrorActionPreference = 'Stop'

$source = Join-Path $PSScriptRoot 'IiqWorksToolbox.exe'
$uninstallerSource = Join-Path $PSScriptRoot 'Uninstall.ps1'
$automationSource = Join-Path $PSScriptRoot 'LicenseAutomation'
$automationLauncherSource = Join-Path $PSScriptRoot 'LicenseAutomation.cmd'
if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
    throw "Missing portable executable: $source"
}
if (-not (Test-Path -LiteralPath $uninstallerSource -PathType Leaf)) {
    throw "Missing uninstaller: $uninstallerSource"
}
if (-not (Test-Path -LiteralPath $automationSource -PathType Container) -or
    -not (Test-Path -LiteralPath $automationLauncherSource -PathType Leaf)) {
    throw 'Missing license automation scripts.'
}

$framework = Get-ItemProperty `
    -LiteralPath 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' `
    -ErrorAction SilentlyContinue
if (-not $framework -or [int] $framework.Release -lt 528040) {
    throw '.NET Framework 4.8 or later is required.'
}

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
if ($installRoot -ne $expectedRoot) {
    throw 'Resolved install directory failed the safety check.'
}

New-Item -ItemType Directory -Path $installRoot -Force | Out-Null
$fileVersion = (Get-Item -LiteralPath $source).VersionInfo.FileVersion
if ([string]::IsNullOrWhiteSpace($fileVersion)) {
    throw 'Portable executable has no file version.'
}

$target = Join-Path $installRoot "IiqWorksToolbox-$fileVersion.exe"
$uninstallerTarget = Join-Path $installRoot 'Uninstall.ps1'
$automationTarget = Join-Path $installRoot 'LicenseAutomation'
$automationLauncherTarget = Join-Path $installRoot 'LicenseAutomation.cmd'
Copy-Item -LiteralPath $source -Destination $target -Force
Copy-Item -LiteralPath $uninstallerSource -Destination $uninstallerTarget -Force
New-Item -ItemType Directory -Path $automationTarget -Force | Out-Null
Copy-Item -Path (Join-Path $automationSource '*') `
    -Destination $automationTarget `
    -Recurse `
    -Force
Copy-Item -LiteralPath $automationLauncherSource `
    -Destination $automationLauncherTarget `
    -Force

function New-ToolboxShortcut {
    param(
        [Parameter(Mandatory = $true)]
        [object] $Shell,
        [Parameter(Mandatory = $true)]
        [string] $Path,
        [Parameter(Mandatory = $true)]
        [string] $TargetPath,
        [Parameter(Mandatory = $true)]
        [string] $WorkingDirectory,
        [Parameter(Mandatory = $true)]
        [string] $IconLocation,
        [Parameter(Mandatory = $true)]
        [string] $Description
    )

    $shortcutDirectory = [IO.Path]::GetDirectoryName($Path)
    New-Item -ItemType Directory -Path $shortcutDirectory -Force |
        Out-Null
    $temporaryShortcut = Join-Path $shortcutDirectory (
        'iiqworks-shortcut-' +
        [Guid]::NewGuid().ToString('N') +
        '.lnk'
    )
    try {
        $shortcut = $Shell.CreateShortcut($temporaryShortcut)
        $shortcut.TargetPath = $TargetPath
        $shortcut.WorkingDirectory = $WorkingDirectory
        $shortcut.IconLocation = $IconLocation
        $shortcut.Description = $Description
        $shortcut.Save()

        if (Test-Path -LiteralPath $Path -PathType Leaf) {
            Remove-Item -LiteralPath $Path -Force
        }
        Move-Item -LiteralPath $temporaryShortcut `
            -Destination $Path `
            -Force
    } finally {
        if (Test-Path -LiteralPath $temporaryShortcut -PathType Leaf) {
            Remove-Item -LiteralPath $temporaryShortcut -Force
        }
    }
}

$shell = New-Object -ComObject WScript.Shell
$shortcutName = 'iiQWorks ' + (
    -join ([char[]] @(0x63D2, 0x4EF6, 0x5DE5, 0x5177, 0x7BB1))
) + '.lnk'
$desktopRoot = if ([string]::IsNullOrWhiteSpace($DesktopOverride)) {
    [Environment]::GetFolderPath('Desktop')
} else {
    [IO.Path]::GetFullPath($DesktopOverride)
}
New-Item -ItemType Directory -Path $desktopRoot -Force | Out-Null
$desktopShortcut = Join-Path $desktopRoot $shortcutName
New-ToolboxShortcut `
    -Shell $shell `
    -Path $desktopShortcut `
    -TargetPath $target `
    -WorkingDirectory $installRoot `
    -IconLocation "$target,0" `
    -Description 'iiQWorks.Sim license, profile and KOP package toolbox'

$automationShortcutName = 'iiQWorks ' + (
    -join ([char[]] @(
        0x8BB8, 0x53EF, 0x8BC1, 0x81EA, 0x52A8, 0x5316
    ))
) + '.lnk'
$desktopAutomationShortcut = Join-Path `
    $desktopRoot `
    $automationShortcutName
New-ToolboxShortcut `
    -Shell $shell `
    -Path $desktopAutomationShortcut `
    -TargetPath $automationLauncherTarget `
    -WorkingDirectory $installRoot `
    -IconLocation "$target,0" `
    -Description 'iiQWorks.Sim license mode and cache automation'

$programsRoot = if ([string]::IsNullOrWhiteSpace($ProgramsOverride)) {
    [Environment]::GetFolderPath('Programs')
} else {
    [IO.Path]::GetFullPath($ProgramsOverride)
}
$startMenuRoot = Join-Path $programsRoot 'iiQWorks Plugin Toolbox'
New-Item -ItemType Directory -Path $startMenuRoot -Force | Out-Null
$startShortcut = Join-Path $startMenuRoot $shortcutName
New-ToolboxShortcut `
    -Shell $shell `
    -Path $startShortcut `
    -TargetPath $target `
    -WorkingDirectory $installRoot `
    -IconLocation "$target,0" `
    -Description 'iiQWorks.Sim license, profile and KOP package toolbox'

$startAutomationShortcut = Join-Path `
    $startMenuRoot `
    $automationShortcutName
New-ToolboxShortcut `
    -Shell $shell `
    -Path $startAutomationShortcut `
    -TargetPath $automationLauncherTarget `
    -WorkingDirectory $installRoot `
    -IconLocation "$target,0" `
    -Description 'iiQWorks.Sim license mode and cache automation'

if (-not $SkipRegistry) {
    $uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\IiqWorksToolbox'
    New-Item -Path $uninstallKey -Force | Out-Null
    $quotedUninstaller = [char] 34 + $uninstallerTarget + [char] 34
    $uninstallCommand =
        'powershell.exe -NoProfile -ExecutionPolicy Bypass -File ' +
        $quotedUninstaller
    $displayName = 'iiQWorks.Sim ' + (
        -join ([char[]] @(
            0x63D2, 0x4EF6, 0x5DE5, 0x5177, 0x7BB1
        ))
    )
    Set-ItemProperty -Path $uninstallKey -Name DisplayName `
        -Value $displayName
    Set-ItemProperty -Path $uninstallKey -Name DisplayVersion `
        -Value $fileVersion
    Set-ItemProperty -Path $uninstallKey -Name Publisher `
        -Value 'RAP Simulation Workbench'
    Set-ItemProperty -Path $uninstallKey -Name InstallLocation `
        -Value $installRoot
    Set-ItemProperty -Path $uninstallKey -Name DisplayIcon -Value $target
    Set-ItemProperty -Path $uninstallKey -Name UninstallString `
        -Value $uninstallCommand
    New-ItemProperty -Path $uninstallKey -Name NoModify `
        -PropertyType DWord -Value 1 -Force | Out-Null
    New-ItemProperty -Path $uninstallKey -Name NoRepair `
        -PropertyType DWord -Value 1 -Force | Out-Null
}

$sourceHash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
$targetHash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
if ($sourceHash -ne $targetHash) {
    throw 'Installed executable hash does not match the portable source.'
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
$rollbackExecutable = $obsoleteExecutables |
    Sort-Object -Property @{
        Expression = {
            try {
                [version] $_.VersionInfo.FileVersion
            } catch {
                [version] '0.0.0.0'
            }
        }
        Descending = $true
    } |
    Select-Object -First 1
$executablesToRemove = @(
    $obsoleteExecutables |
        Where-Object {
            $null -eq $rollbackExecutable -or
            $_.FullName -ne $rollbackExecutable.FullName
        }
)
$deferredObsoleteExecutables = @()
foreach ($obsolete in $executablesToRemove) {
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

Write-Host ''
Write-Host 'Installation completed.' -ForegroundColor Green
Write-Host "Version: $fileVersion"
Write-Host "Executable: $target"
Write-Host "Desktop shortcut: $desktopShortcut"
Write-Host "License automation: $desktopAutomationShortcut"
Write-Host "SHA-256: $targetHash"
$removedObsoleteCount =
    $executablesToRemove.Count - $deferredObsoleteExecutables.Count
if ($removedObsoleteCount -gt 0) {
    Write-Host "Removed old executables: $removedObsoleteCount"
}
if ($null -ne $rollbackExecutable) {
    Write-Host (
        'Rollback executable retained: ' +
        $rollbackExecutable.Name
    )
}
if ($deferredObsoleteExecutables.Count -gt 0) {
    Write-Host (
        'Old executables still in use and retained until a later install: ' +
        $deferredObsoleteExecutables.Count
    ) -ForegroundColor Yellow
}
