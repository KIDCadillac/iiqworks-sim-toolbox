[CmdletBinding()]
param(
    [string] $InstallRootOverride,
    [string] $DesktopOverride,
    [string] $ProgramsOverride
)

$ErrorActionPreference = 'Stop'

$localAppData = [Environment]::GetFolderPath('LocalApplicationData')
$defaultRoot = [IO.Path]::GetFullPath(
    (Join-Path $localAppData 'Programs\IiqWorksToolbox-V2-Preview')
)
$stableRoot = [IO.Path]::GetFullPath(
    (Join-Path $localAppData 'Programs\IiqWorksToolbox')
)
$installRoot = if ([string]::IsNullOrWhiteSpace($InstallRootOverride)) {
    $defaultRoot
} else {
    [IO.Path]::GetFullPath($InstallRootOverride)
}
$installLeaf = [IO.Path]::GetFileName(
    $installRoot.TrimEnd([char[]] @(
        [IO.Path]::DirectorySeparatorChar,
        [IO.Path]::AltDirectorySeparatorChar
    ))
)
if ($installLeaf -ne 'IiqWorksToolbox-V2-Preview') {
    throw 'V2 Preview requires its dedicated installation directory name.'
}
if ($installRoot -eq $stableRoot -or
    $installRoot.StartsWith(
        $stableRoot + [IO.Path]::DirectorySeparatorChar,
        [StringComparison]::OrdinalIgnoreCase
    )) {
    throw 'V2 Preview refuses to uninstall the V1 stable directory.'
}

$desktopRoot = if ([string]::IsNullOrWhiteSpace($DesktopOverride)) {
    [Environment]::GetFolderPath('Desktop')
} else {
    [IO.Path]::GetFullPath($DesktopOverride)
}
$programsRoot = if ([string]::IsNullOrWhiteSpace($ProgramsOverride)) {
    [Environment]::GetFolderPath('Programs')
} else {
    [IO.Path]::GetFullPath($ProgramsOverride)
}
$target = Join-Path $installRoot 'IiqWorksToolbox-V2-Preview.exe'
$targetConfig = $target + '.config'

$shortcutName = 'iiQWorks ' + (
    -join ([char[]] @(0x63D2, 0x4EF6, 0x5DE5, 0x5177, 0x7BB1))
) + ' V2 ' + (
    -join ([char[]] @(0x9884, 0x89C8))
) + '.lnk'
$startMenuRoot = Join-Path $programsRoot `
    'iiQWorks Plugin Toolbox V2 Preview'
$shortcutPaths = @(
    (Join-Path $desktopRoot $shortcutName),
    (Join-Path $startMenuRoot $shortcutName)
)
foreach ($shortcutPath in $shortcutPaths) {
    if (Test-Path -LiteralPath $shortcutPath -PathType Leaf) {
        Remove-Item -LiteralPath $shortcutPath -Force
    }
}

foreach ($ownedFile in @(
    $target,
    $targetConfig,
    ($target + '.rollback'),
    ($target + '.new'),
    ($targetConfig + '.rollback'),
    ($targetConfig + '.new'),
    (Join-Path $installRoot 'manifest.json'),
    (Join-Path $installRoot 'Uninstall-V2-Preview.ps1')
)) {
    if (Test-Path -LiteralPath $ownedFile -PathType Leaf) {
        Remove-Item -LiteralPath $ownedFile -Force
    }
}
if (Test-Path -LiteralPath $installRoot -PathType Container) {
    foreach ($ownedPattern in @(
        'IiqWorksToolbox-V2-Preview.exe.rollback.*',
        'IiqWorksToolbox-V2-Preview.exe.new.*',
        'IiqWorksToolbox-V2-Preview.exe.installing.*',
        'IiqWorksToolbox-V2-Preview.exe.install-backup.*',
        'IiqWorksToolbox-V2-Preview.exe.config.rollback.*',
        'IiqWorksToolbox-V2-Preview.exe.config.new.*',
        'IiqWorksToolbox-V2-Preview.exe.config.installing.*',
        'IiqWorksToolbox-V2-Preview.exe.config.install-backup.*'
    )) {
        Get-ChildItem -LiteralPath $installRoot `
            -Filter $ownedPattern `
            -File `
            -Force |
            Remove-Item -Force
    }
}

if (Test-Path -LiteralPath $startMenuRoot -PathType Container) {
    if (@(Get-ChildItem -LiteralPath $startMenuRoot -Force).Count -eq 0) {
        Remove-Item -LiteralPath $startMenuRoot -Force
    }
}
if (Test-Path -LiteralPath $installRoot -PathType Container) {
    if (@(Get-ChildItem -LiteralPath $installRoot -Force).Count -eq 0) {
        Remove-Item -LiteralPath $installRoot -Force
    }
}

[pscustomobject] @{
    Channel = 'preview'
    InstallRoot = $installRoot
    Removed = -not (Test-Path -LiteralPath $target -PathType Leaf) -and
        -not (Test-Path -LiteralPath $targetConfig -PathType Leaf)
}
