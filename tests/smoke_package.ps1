[CmdletBinding()]
param(
    [string] $PackageRoot
)

$ErrorActionPreference = 'Stop'

$packageRootCandidate = if ([string]::IsNullOrWhiteSpace($PackageRoot)) {
    $distRoot = [IO.Path]::GetFullPath(
        (Join-Path $PSScriptRoot '..\dist')
    )
    $latestPackage = Get-ChildItem -LiteralPath $distRoot `
            -Directory `
            -Filter 'IiqWorksToolbox-*-portable' |
        Sort-Object LastWriteTimeUtc -Descending |
        Select-Object -First 1
    if ($null -eq $latestPackage) {
        throw "No portable toolbox package was found under: $distRoot"
    }
    $latestPackage.FullName
} else {
    $PackageRoot
}
$resolvedPackageRoot = (
    Resolve-Path -LiteralPath $packageRootCandidate
).Path
$pluginRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$allowedScratchRoot = [IO.Path]::GetFullPath(
    (Join-Path $pluginRoot '.smoke')
)
$scratchRoot = [IO.Path]::GetFullPath(
    (Join-Path $allowedScratchRoot 'toolbox-package-install')
)

if (-not $scratchRoot.StartsWith(
    $allowedScratchRoot + [IO.Path]::DirectorySeparatorChar,
    [StringComparison]::OrdinalIgnoreCase
)) {
    throw "Scratch path escaped its allowed root: $scratchRoot"
}

if (Test-Path -LiteralPath $scratchRoot) {
    Remove-Item -LiteralPath $scratchRoot -Recurse -Force
}

$installRoot = Join-Path $scratchRoot 'Install'
$desktopRoot = Join-Path $scratchRoot 'Desktop'
$programsRoot = Join-Path $scratchRoot 'Programs'
New-Item -ItemType Directory -Path $desktopRoot, $programsRoot `
    -Force | Out-Null
$mainShortcutName = 'iiQWorks ' + (
    -join ([char[]] @(0x63D2, 0x4EF6, 0x5DE5, 0x5177, 0x7BB1))
) + '.lnk'
$automationShortcutName = 'iiQWorks ' + (
    -join ([char[]] @(
        0x8BB8, 0x53EF, 0x8BC1, 0x81EA, 0x52A8, 0x5316
    ))
) + '.lnk'

function Test-SameFileContent {
    param(
        [Parameter(Mandatory = $true)]
        [string] $FirstPath,
        [Parameter(Mandatory = $true)]
        [string] $SecondPath
    )

    if (
        -not (Test-Path -LiteralPath $FirstPath -PathType Leaf) -or
        -not (Test-Path -LiteralPath $SecondPath -PathType Leaf)
    ) {
        return $false
    }

    $first = Get-Item -LiteralPath $FirstPath
    $second = Get-Item -LiteralPath $SecondPath
    if ($first.Length -ne $second.Length) {
        return $false
    }

    $firstHash = (
        Get-FileHash -LiteralPath $first.FullName -Algorithm SHA256
    ).Hash
    $secondHash = (
        Get-FileHash -LiteralPath $second.FullName -Algorithm SHA256
    ).Hash
    return $firstHash -eq $secondHash
}

function Get-ShortcutTargetPath {
    param(
        [Parameter(Mandatory = $true)]
        [object] $Shell,
        [Parameter(Mandatory = $true)]
        [string] $ShortcutPath,
        [Parameter(Mandatory = $true)]
        [string] $ScratchDirectory
    )

    $temporaryShortcut = Join-Path $ScratchDirectory (
        'shortcut-check-' +
        [Guid]::NewGuid().ToString('N') +
        '.lnk'
    )
    try {
        Copy-Item -LiteralPath $ShortcutPath `
            -Destination $temporaryShortcut `
            -Force
        return $Shell.CreateShortcut($temporaryShortcut).TargetPath
    } finally {
        if (Test-Path -LiteralPath $temporaryShortcut -PathType Leaf) {
            Remove-Item -LiteralPath $temporaryShortcut -Force
        }
    }
}

try {
    $packageExecutable = Get-Item -LiteralPath (
        Join-Path $resolvedPackageRoot 'IiqWorksToolbox.exe'
    )
    $packageVersion = $packageExecutable.VersionInfo.FileVersion
    if ([string]::IsNullOrWhiteSpace($packageVersion)) {
        throw 'Portable executable does not contain a file version.'
    }

    foreach ($packageScript in @(
        Get-ChildItem -LiteralPath $resolvedPackageRoot `
            -Filter '*.ps1' `
            -File `
            -Recurse
    )) {
        $scriptBytes = [IO.File]::ReadAllBytes($packageScript.FullName)
        if (
            $scriptBytes.Length -lt 3 -or
            $scriptBytes[0] -ne 0xEF -or
            $scriptBytes[1] -ne 0xBB -or
            $scriptBytes[2] -ne 0xBF
        ) {
            throw (
                'Packaged PowerShell script is not UTF-8 with BOM: ' +
                $packageScript.FullName
            )
        }
    }

    & (Join-Path $resolvedPackageRoot 'Install.ps1') `
        -InstallRootOverride $installRoot `
        -DesktopOverride $desktopRoot `
        -ProgramsOverride $programsRoot `
        -SkipRegistry

    $executable = Get-Item -LiteralPath (
        Join-Path $installRoot "IiqWorksToolbox-$packageVersion.exe"
    )
    $requiredFiles = @(
        (Join-Path $installRoot 'LicenseAutomation.cmd')
        (Join-Path $installRoot `
            'LicenseAutomation\Invoke-IiqWorksLicenseAutomation.ps1')
        (Join-Path $desktopRoot $mainShortcutName)
        (Join-Path $desktopRoot $automationShortcutName)
        (Join-Path $programsRoot `
            (Join-Path 'iiQWorks Plugin Toolbox' $mainShortcutName))
        (Join-Path $programsRoot `
            (Join-Path 'iiQWorks Plugin Toolbox' $automationShortcutName))
    )
    foreach ($requiredFile in $requiredFiles) {
        if (-not (Test-Path -LiteralPath $requiredFile -PathType Leaf)) {
            throw "Missing installed artifact: $requiredFile"
        }
    }

    $shell = New-Object -ComObject WScript.Shell
    $mainShortcutTarget = Get-ShortcutTargetPath `
        -Shell $shell `
        -ShortcutPath (Join-Path $desktopRoot $mainShortcutName) `
        -ScratchDirectory $scratchRoot
    $automationShortcutTarget = Get-ShortcutTargetPath `
        -Shell $shell `
        -ShortcutPath (Join-Path $desktopRoot $automationShortcutName) `
        -ScratchDirectory $scratchRoot
    if (-not (Test-SameFileContent `
        -FirstPath $mainShortcutTarget `
        -SecondPath $executable.FullName
    )) {
        throw 'Main shortcut target does not match the installed executable.'
    }
    if (-not (Test-SameFileContent `
        -FirstPath $automationShortcutTarget `
        -SecondPath (Join-Path $installRoot 'LicenseAutomation.cmd')
    )) {
        throw 'License automation shortcut target is incorrect.'
    }

    $sourceHash = (
        Get-FileHash -LiteralPath (
            Join-Path $resolvedPackageRoot 'IiqWorksToolbox.exe'
        ) -Algorithm SHA256
    ).Hash
    $installedHash = (
        Get-FileHash -LiteralPath $executable.FullName -Algorithm SHA256
    ).Hash
    $installedVersion = $executable.VersionInfo.FileVersion
    if ($sourceHash -ne $installedHash) {
        throw 'Installed executable hash does not match the package.'
    }

    & (Join-Path $resolvedPackageRoot 'Uninstall.ps1') `
        -InstallRootOverride $installRoot `
        -DesktopOverride $desktopRoot `
        -ProgramsOverride $programsRoot `
        -SkipRegistry

    if (Test-Path -LiteralPath $installRoot) {
        throw 'The isolated uninstall did not remove its install root.'
    }
    foreach ($shortcutPath in $requiredFiles |
        Where-Object { $_ -like '*.lnk' }) {
        if (Test-Path -LiteralPath $shortcutPath) {
            throw "The isolated uninstall left a shortcut: $shortcutPath"
        }
    }

    [pscustomobject]@{
        Version = $installedVersion
        Sha256 = $installedHash
        InstallVerified = $true
        UninstallVerified = $true
    }
} finally {
    if (Test-Path -LiteralPath $scratchRoot) {
        if (-not $scratchRoot.StartsWith(
            $allowedScratchRoot + [IO.Path]::DirectorySeparatorChar,
            [StringComparison]::OrdinalIgnoreCase
        )) {
            throw "Cleanup path escaped its allowed root: $scratchRoot"
        }
        Remove-Item -LiteralPath $scratchRoot -Recurse -Force
    }
}
