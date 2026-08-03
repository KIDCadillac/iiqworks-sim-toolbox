[CmdletBinding()]
param(
    [string] $InstallRootOverride,
    [string] $DesktopOverride,
    [string] $ProgramsOverride
)

$ErrorActionPreference = 'Stop'

$source = Join-Path $PSScriptRoot 'IiqWorksToolbox-V2-Preview.exe'
$sourceConfig = $source + '.config'
$uninstallerSource = Join-Path $PSScriptRoot 'Uninstall-V2-Preview.ps1'
$packageManifestSource = Join-Path $PSScriptRoot 'manifest.json'
foreach ($required in @(
    $source,
    $sourceConfig,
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
if ($manifest.configurationFileName -ne
    'IiqWorksToolbox-V2-Preview.exe.config') {
    throw 'The package manifest has an unexpected configuration name.'
}
$sourceHash = (
    Get-FileHash -LiteralPath $source -Algorithm SHA256
).Hash
if ($sourceHash -ne $manifest.executableSha256) {
    throw 'The V2 Preview executable hash does not match manifest.json.'
}
$sourceConfigHash = (
    Get-FileHash -LiteralPath $sourceConfig -Algorithm SHA256
).Hash
if ($sourceConfigHash -ne $manifest.configurationSha256) {
    throw 'The V2 Preview configuration hash does not match manifest.json.'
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
$targetConfig = $target + '.config'
$uninstallerTarget = Join-Path $installRoot 'Uninstall-V2-Preview.ps1'
$packageManifestTarget = Join-Path $installRoot 'manifest.json'
New-Item -ItemType Directory -Path $installRoot -Force | Out-Null

$operationId = [Guid]::NewGuid().ToString('N')
$temporaryTarget = $target + '.installing.' + $operationId
$temporaryConfig = $targetConfig + '.installing.' + $operationId
$targetBackup = $target + '.install-backup.' + $operationId
$configBackup = $targetConfig + '.install-backup.' + $operationId
$hadTarget = Test-Path -LiteralPath $target -PathType Leaf
$hadConfig = Test-Path -LiteralPath $targetConfig -PathType Leaf
$targetReplacementStarted = $false
$configReplacementStarted = $false
$previousTargetHash = $null
$previousConfigHash = $null
try {
    Copy-Item -LiteralPath $source -Destination $temporaryTarget -Force
    if ((Get-FileHash -LiteralPath $temporaryTarget -Algorithm SHA256).Hash `
        -ne $sourceHash) {
        throw 'The staged V2 Preview executable failed SHA-256 verification.'
    }
    Copy-Item -LiteralPath $sourceConfig `
        -Destination $temporaryConfig `
        -Force
    if ((Get-FileHash -LiteralPath $temporaryConfig -Algorithm SHA256).Hash `
        -ne $sourceConfigHash) {
        throw 'The staged V2 Preview configuration failed SHA-256 verification.'
    }

    if ($hadTarget) {
        $previousTargetHash = (
            Get-FileHash -LiteralPath $target -Algorithm SHA256
        ).Hash
        Copy-Item -LiteralPath $target -Destination $targetBackup -Force
        if ((Get-FileHash -LiteralPath $targetBackup -Algorithm SHA256).Hash `
            -ne $previousTargetHash) {
            throw 'The existing V2 Preview executable backup is invalid.'
        }
    }
    if ($hadConfig) {
        $previousConfigHash = (
            Get-FileHash -LiteralPath $targetConfig -Algorithm SHA256
        ).Hash
        Copy-Item -LiteralPath $targetConfig -Destination $configBackup -Force
        if ((Get-FileHash -LiteralPath $configBackup -Algorithm SHA256).Hash `
            -ne $previousConfigHash) {
            throw 'The existing V2 Preview configuration backup is invalid.'
        }
    }

    $configReplacementStarted = $true
    Move-Item -LiteralPath $temporaryConfig `
        -Destination $targetConfig `
        -Force
    $targetReplacementStarted = $true
    Move-Item -LiteralPath $temporaryTarget -Destination $target -Force

    if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash `
        -ne $sourceHash -or
        (Get-FileHash -LiteralPath $targetConfig -Algorithm SHA256).Hash `
        -ne $sourceConfigHash) {
        throw 'The installed V2 Preview executable/configuration pair is invalid.'
    }
} catch {
    $installFailure = $_.Exception.Message
    $rollbackErrors = @()
    if ($targetReplacementStarted) {
        try {
            if ($hadTarget) {
                Copy-Item -LiteralPath $targetBackup `
                    -Destination $target `
                    -Force
                if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash `
                    -ne $previousTargetHash) {
                    throw 'The restored V2 Preview executable is invalid.'
                }
            } elseif (Test-Path -LiteralPath $target -PathType Leaf) {
                Remove-Item -LiteralPath $target -Force
            }
        } catch {
            $rollbackErrors += 'executable: ' + $_.Exception.Message
        }
    }
    if ($configReplacementStarted) {
        try {
            if ($hadConfig) {
                Copy-Item -LiteralPath $configBackup `
                    -Destination $targetConfig `
                    -Force
                if ((Get-FileHash -LiteralPath $targetConfig `
                    -Algorithm SHA256).Hash -ne $previousConfigHash) {
                    throw 'The restored V2 Preview configuration is invalid.'
                }
            } elseif (Test-Path -LiteralPath $targetConfig -PathType Leaf) {
                Remove-Item -LiteralPath $targetConfig -Force
            }
        } catch {
            $rollbackErrors += 'configuration: ' + $_.Exception.Message
        }
    }
    if ($rollbackErrors.Count -eq 0) {
        foreach ($backup in @($targetBackup, $configBackup)) {
            if (Test-Path -LiteralPath $backup -PathType Leaf) {
                Remove-Item -LiteralPath $backup -Force
            }
        }
        throw $installFailure
    }
    throw ($installFailure + '; rollback failed: ' +
        ($rollbackErrors -join '; '))
} finally {
    foreach ($temporary in @($temporaryTarget, $temporaryConfig)) {
        if (Test-Path -LiteralPath $temporary -PathType Leaf) {
            Remove-Item -LiteralPath $temporary -Force
        }
    }
}
foreach ($backup in @($targetBackup, $configBackup)) {
    if (Test-Path -LiteralPath $backup -PathType Leaf) {
        Remove-Item -LiteralPath $backup -Force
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
    Configuration = $targetConfig
    DesktopShortcut = $desktopShortcut
    StartMenuShortcut = $startShortcut
    Sha256 = $sourceHash
    ConfigurationSha256 = $sourceConfigHash
}
