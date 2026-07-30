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

try {
    $packageExecutable = Get-Item -LiteralPath (
        Join-Path $resolvedPackageRoot 'IiqWorksToolbox.exe'
    )
    $packageVersion = $packageExecutable.VersionInfo.FileVersion
    if ([string]::IsNullOrWhiteSpace($packageVersion)) {
        throw 'Portable executable does not contain a file version.'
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
        (Join-Path $desktopRoot 'iiQWorks 插件工具箱.lnk')
        (Join-Path $desktopRoot 'iiQWorks 许可证自动化.lnk')
        (Join-Path $programsRoot `
            'iiQWorks Plugin Toolbox\iiQWorks 插件工具箱.lnk')
        (Join-Path $programsRoot `
            'iiQWorks Plugin Toolbox\iiQWorks 许可证自动化.lnk')
    )
    foreach ($requiredFile in $requiredFiles) {
        if (-not (Test-Path -LiteralPath $requiredFile -PathType Leaf)) {
            throw "Missing installed artifact: $requiredFile"
        }
    }

    $shell = New-Object -ComObject WScript.Shell
    $mainShortcut = $shell.CreateShortcut(
        (Join-Path $desktopRoot 'iiQWorks 插件工具箱.lnk')
    )
    $automationShortcut = $shell.CreateShortcut(
        (Join-Path $desktopRoot 'iiQWorks 许可证自动化.lnk')
    )
    if ($mainShortcut.TargetPath -ne $executable.FullName) {
        throw 'Main shortcut target does not match the installed executable.'
    }
    if ($automationShortcut.TargetPath -ne (
        Join-Path $installRoot 'LicenseAutomation.cmd'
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
