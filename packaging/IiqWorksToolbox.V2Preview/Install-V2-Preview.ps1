[CmdletBinding()]
param(
    [string] $InstallRootOverride,
    [string] $DesktopOverride,
    [string] $ProgramsOverride
)

$ErrorActionPreference = 'Stop'

$source = Join-Path $PSScriptRoot 'IiqWorksToolbox-V2-Preview.exe'
$uninstallerSource = Join-Path $PSScriptRoot 'Uninstall-V2-Preview.ps1'
$packageManifestSource = Join-Path $PSScriptRoot 'manifest.json'
foreach ($required in @(
    $source,
    $uninstallerSource,
    $packageManifestSource
)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) {
        throw "Missing V2 Preview package artifact: $required"
    }
}

$manifest = Get-Content -LiteralPath $packageManifestSource -Raw |
    ConvertFrom-Json
if ($manifest.channel -ne 'preview') {
    throw 'The package manifest is not a V2 Preview package.'
}
if ($manifest.executableFileName -ne 'IiqWorksToolbox-V2-Preview.exe') {
    throw 'The package manifest has an unexpected executable name.'
}
$sourceHash = (
    Get-FileHash -LiteralPath $source -Algorithm SHA256
).Hash
if ($sourceHash -ne $manifest.executableSha256) {
    throw 'The V2 Preview executable hash does not match manifest.json.'
}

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
    throw 'V2 Preview refuses to install into the V1 stable directory.'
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
$uninstallerTarget = Join-Path $installRoot 'Uninstall-V2-Preview.ps1'
$packageManifestTarget = Join-Path $installRoot 'manifest.json'
New-Item -ItemType Directory -Path $installRoot -Force | Out-Null

$temporaryTarget = Join-Path $installRoot (
    'IiqWorksToolbox-V2-Preview.installing.' +
    [Guid]::NewGuid().ToString('N') +
    '.exe'
)
try {
    Copy-Item -LiteralPath $source -Destination $temporaryTarget -Force
    if ((Get-FileHash -LiteralPath $temporaryTarget -Algorithm SHA256).Hash `
        -ne $sourceHash) {
        throw 'The staged V2 Preview executable failed SHA-256 verification.'
    }
    Move-Item -LiteralPath $temporaryTarget -Destination $target -Force
} finally {
    if (Test-Path -LiteralPath $temporaryTarget -PathType Leaf) {
        Remove-Item -LiteralPath $temporaryTarget -Force
    }
}
Copy-Item -LiteralPath $uninstallerSource `
    -Destination $uninstallerTarget `
    -Force
Copy-Item -LiteralPath $packageManifestSource `
    -Destination $packageManifestTarget `
    -Force

function New-PreviewShortcut {
    param(
        [Parameter(Mandatory = $true)]
        [object] $Shell,
        [Parameter(Mandatory = $true)]
        [string] $Path,
        [Parameter(Mandatory = $true)]
        [string] $TargetPath,
        [Parameter(Mandatory = $true)]
        [string] $WorkingDirectory
    )

    $shortcutDirectory = [IO.Path]::GetDirectoryName($Path)
    New-Item -ItemType Directory -Path $shortcutDirectory -Force |
        Out-Null
    $temporaryShortcut = Join-Path $shortcutDirectory (
        'iiqworks-v2-preview-shortcut-' +
        [Guid]::NewGuid().ToString('N') +
        '.lnk'
    )
    try {
        $shortcut = $Shell.CreateShortcut($temporaryShortcut)
        $shortcut.TargetPath = $TargetPath
        $shortcut.WorkingDirectory = $WorkingDirectory
        $shortcut.IconLocation = "$TargetPath,0"
        $shortcut.Description = 'iiQWorks Plugin Toolbox V2 Preview'
        $shortcut.Save()
        Move-Item -LiteralPath $temporaryShortcut `
            -Destination $Path `
            -Force
    } finally {
        if (Test-Path -LiteralPath $temporaryShortcut -PathType Leaf) {
            Remove-Item -LiteralPath $temporaryShortcut -Force
        }
    }
}

$shortcutName = 'iiQWorks ' + (
    -join ([char[]] @(0x63D2, 0x4EF6, 0x5DE5, 0x5177, 0x7BB1))
) + ' V2 ' + (
    -join ([char[]] @(0x9884, 0x89C8))
) + '.lnk'
$startMenuRoot = Join-Path $programsRoot `
    'iiQWorks Plugin Toolbox V2 Preview'
$desktopShortcut = Join-Path $desktopRoot $shortcutName
$startShortcut = Join-Path $startMenuRoot $shortcutName
$shell = New-Object -ComObject WScript.Shell
New-PreviewShortcut `
    -Shell $shell `
    -Path $desktopShortcut `
    -TargetPath $target `
    -WorkingDirectory $installRoot
New-PreviewShortcut `
    -Shell $shell `
    -Path $startShortcut `
    -TargetPath $target `
    -WorkingDirectory $installRoot

[pscustomobject] @{
    Channel = 'preview'
    Version = $manifest.version
    InstallRoot = $installRoot
    Executable = $target
    DesktopShortcut = $desktopShortcut
    StartMenuShortcut = $startShortcut
    Sha256 = $sourceHash
}
