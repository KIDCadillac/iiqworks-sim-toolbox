[CmdletBinding()]
param(
    [string] $PackageRoot,
    [string] $PackageZip
)

$ErrorActionPreference = 'Stop'

$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$allowedScratchRoot = [IO.Path]::GetFullPath(
    (Join-Path $repoRoot '.smoke')
)
$scratchRoot = [IO.Path]::GetFullPath(
    (Join-Path $allowedScratchRoot 'v2-preview-package')
)
if (-not $scratchRoot.StartsWith(
    $allowedScratchRoot + [IO.Path]::DirectorySeparatorChar,
    [StringComparison]::OrdinalIgnoreCase
)) {
    throw "Scratch path escaped its allowed root: $scratchRoot"
}

if (-not [string]::IsNullOrWhiteSpace($PackageRoot) -and
    -not [string]::IsNullOrWhiteSpace($PackageZip)) {
    throw 'Specify either PackageRoot or PackageZip, not both.'
}

$resolvedPackageRoot = $null
$resolvedPackageZip = $null
if (-not [string]::IsNullOrWhiteSpace($PackageRoot)) {
    $resolvedPackageRoot = (
        Resolve-Path -LiteralPath $PackageRoot
    ).Path
} else {
    $distRoot = Join-Path $repoRoot 'dist'
    $packageZipCandidate = if (
        [string]::IsNullOrWhiteSpace($PackageZip)
    ) {
        $latest = Get-ChildItem -LiteralPath $distRoot `
                -File `
                -Filter 'IiqWorksToolbox-V2-Preview-*.zip' `
                -ErrorAction Stop |
            Sort-Object LastWriteTimeUtc -Descending |
            Select-Object -First 1
        if ($null -eq $latest) {
            throw "No V2 Preview ZIP was found under: $distRoot"
        }
        $latest.FullName
    } else {
        $PackageZip
    }
    $resolvedPackageZip = (
        Resolve-Path -LiteralPath $packageZipCandidate
    ).Path
    if (-not (Test-Path -LiteralPath $resolvedPackageZip -PathType Leaf)) {
        throw "V2 Preview ZIP was not found: $resolvedPackageZip"
    }
}

function Get-FileSnapshot {
    param(
        [Parameter(Mandatory = $true)]
        [string[]] $Roots
    )

    $snapshot = @{}
    foreach ($root in $Roots) {
        if (Test-Path -LiteralPath $root -PathType Leaf) {
            $fullPath = [IO.Path]::GetFullPath($root)
            $snapshot[$fullPath] = (
                Get-FileHash -LiteralPath $fullPath -Algorithm SHA256
            ).Hash
            continue
        }
        if (-not (Test-Path -LiteralPath $root -PathType Container)) {
            continue
        }
        foreach ($file in Get-ChildItem -LiteralPath $root `
            -Recurse `
            -File `
            -Force) {
            $snapshot[$file.FullName] = (
                Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256
            ).Hash
        }
    }
    return $snapshot
}

function Assert-SnapshotEqual {
    param(
        [Parameter(Mandatory = $true)]
        [hashtable] $Expected,
        [Parameter(Mandatory = $true)]
        [hashtable] $Actual,
        [Parameter(Mandatory = $true)]
        [string] $Label
    )

    if ($Expected.Count -ne $Actual.Count) {
        throw "$Label file count changed."
    }
    foreach ($key in $Expected.Keys) {
        if (-not $Actual.ContainsKey($key) -or
            $Expected[$key] -ne $Actual[$key]) {
            throw "$Label changed: $key"
        }
    }
}

function New-TestShortcut {
    param(
        [Parameter(Mandatory = $true)]
        [object] $Shell,
        [Parameter(Mandatory = $true)]
        [string] $Path,
        [Parameter(Mandatory = $true)]
        [string] $TargetPath
    )

    New-Item -ItemType Directory `
        -Path ([IO.Path]::GetDirectoryName($Path)) `
        -Force | Out-Null
    $shortcut = $Shell.CreateShortcut($Path)
    $shortcut.TargetPath = $TargetPath
    $shortcut.WorkingDirectory = [IO.Path]::GetDirectoryName($TargetPath)
    $shortcut.IconLocation = "$TargetPath,0"
    $shortcut.Save()
}

function Get-ShortcutTarget {
    param(
        [Parameter(Mandatory = $true)]
        [object] $Shell,
        [Parameter(Mandatory = $true)]
        [string] $Path
    )

    $inspectionPath = Join-Path ([IO.Path]::GetTempPath()) (
        'iiqworks-v2-preview-shortcut-inspect-' +
        [Guid]::NewGuid().ToString('N') +
        '.lnk'
    )
    try {
        Copy-Item -LiteralPath $Path -Destination $inspectionPath -Force
        $targetPath = $Shell.CreateShortcut($inspectionPath).TargetPath
        if ([string]::IsNullOrWhiteSpace($targetPath)) {
            throw "Shortcut target is empty: $Path"
        }
        return [IO.Path]::GetFullPath($targetPath)
    } finally {
        if (Test-Path -LiteralPath $inspectionPath -PathType Leaf) {
            Remove-Item -LiteralPath $inspectionPath -Force
        }
    }
}

if (Test-Path -LiteralPath $scratchRoot) {
    Remove-Item -LiteralPath $scratchRoot -Recurse -Force
}
if ($null -ne $resolvedPackageZip) {
    $archiveRoot = Join-Path $scratchRoot 'Archive'
    New-Item -ItemType Directory -Path $archiveRoot -Force |
        Out-Null
    Expand-Archive -LiteralPath $resolvedPackageZip `
        -DestinationPath $archiveRoot
    $archiveFilesAtRoot = @(
        Get-ChildItem -LiteralPath $archiveRoot -File -Force
    )
    $archiveDirectories = @(
        Get-ChildItem -LiteralPath $archiveRoot -Directory -Force
    )
    if ($archiveFilesAtRoot.Count -ne 0 -or
        $archiveDirectories.Count -ne 1) {
        throw 'V2 Preview ZIP must contain exactly one package directory.'
    }
    $resolvedPackageRoot = $archiveDirectories[0].FullName
}
if (-not (Test-Path -LiteralPath $resolvedPackageRoot -PathType Container)) {
    throw "V2 Preview package root was not found: $resolvedPackageRoot"
}

$localPrograms = Join-Path $scratchRoot 'LocalAppData\Programs'
$v1Root = Join-Path $localPrograms 'IiqWorksToolbox'
$v2Root = Join-Path $localPrograms 'IiqWorksToolbox-V2-Preview'
$desktopRoot = Join-Path $scratchRoot 'Desktop'
$programsRoot = Join-Path $scratchRoot 'Programs'
$stableStartRoot = Join-Path $programsRoot 'iiQWorks Plugin Toolbox'
New-Item -ItemType Directory `
    -Path $v1Root, $desktopRoot, $stableStartRoot `
    -Force | Out-Null

$stableExecutable = Join-Path $v1Root 'IiqWorksToolbox-1.12.2.0.exe'
$stableUninstaller = Join-Path $v1Root 'Uninstall.ps1'
[IO.File]::WriteAllBytes(
    $stableExecutable,
    [Text.Encoding]::UTF8.GetBytes('frozen-v1-stable-executable')
)
[IO.File]::WriteAllText(
    $stableUninstaller,
    '# frozen V1 uninstaller',
    [Text.Encoding]::UTF8
)

$stableShortcutName = 'iiQWorks ' + (
    -join ([char[]] @(0x63D2, 0x4EF6, 0x5DE5, 0x5177, 0x7BB1))
) + '.lnk'
$stableDesktopShortcut = Join-Path $desktopRoot $stableShortcutName
$stableStartShortcut = Join-Path $stableStartRoot $stableShortcutName
$shell = New-Object -ComObject WScript.Shell
[IO.File]::WriteAllBytes(
    $stableDesktopShortcut,
    [Text.Encoding]::UTF8.GetBytes('frozen-v1-desktop-shortcut')
)
[IO.File]::WriteAllBytes(
    $stableStartShortcut,
    [Text.Encoding]::UTF8.GetBytes('frozen-v1-start-shortcut')
)

$stableRoots = @(
    $v1Root,
    $stableDesktopShortcut,
    $stableStartRoot
)
$stableBefore = Get-FileSnapshot -Roots $stableRoots

try {
    $manifestPath = Join-Path $resolvedPackageRoot 'manifest.json'
    $manifest = Get-Content -LiteralPath $manifestPath -Raw |
        ConvertFrom-Json
    if ($manifest.schemaVersion -ne 1 -or
        $manifest.channel -ne 'preview' -or
        $manifest.product -ne 'iiQWorks.Sim Plugin Toolbox V2 Preview' -or
        $manifest.executableFileName -ne
            'IiqWorksToolbox-V2-Preview.exe') {
        throw 'V2 Preview package manifest identity is invalid.'
    }

    if (@(Get-ChildItem -LiteralPath $resolvedPackageRoot `
            -Directory -Recurse -Force).Count -ne 0) {
        throw 'V2 Preview package contains an unexpected nested directory.'
    }
    $actualPackageFiles = @(
        Get-ChildItem -LiteralPath $resolvedPackageRoot -File -Force
    )
    $manifestFiles = @($manifest.files)
    if ($manifestFiles.Count + 1 -ne $actualPackageFiles.Count) {
        throw 'V2 Preview package file count does not match manifest.json.'
    }
    $manifestNames = @{}
    foreach ($fileEntry in $manifestFiles) {
        $fileName = [string] $fileEntry.name
        if ([string]::IsNullOrWhiteSpace($fileName) -or
            [IO.Path]::GetFileName($fileName) -ne $fileName -or
            $manifestNames.ContainsKey($fileName)) {
            throw 'V2 Preview manifest contains an unsafe or duplicate file.'
        }
        $manifestNames[$fileName] = $true
        $listedPath = Join-Path $resolvedPackageRoot $fileName
        if (-not (Test-Path -LiteralPath $listedPath -PathType Leaf)) {
            throw "V2 Preview manifest file is missing: $fileName"
        }
        $listedFile = Get-Item -LiteralPath $listedPath
        $listedHash = (Get-FileHash -LiteralPath $listedPath `
            -Algorithm SHA256).Hash
        if ($listedFile.Length -ne [long] $fileEntry.length -or
            $listedHash -ne [string] $fileEntry.sha256) {
            throw "V2 Preview manifest file verification failed: $fileName"
        }
    }
    foreach ($actualFile in $actualPackageFiles) {
        if ($actualFile.Name -ne 'manifest.json' -and
            -not $manifestNames.ContainsKey($actualFile.Name)) {
            throw "V2 Preview ZIP contains an unlisted file: $($actualFile.Name)"
        }
    }

    $packageExecutable = Join-Path $resolvedPackageRoot `
        'IiqWorksToolbox-V2-Preview.exe'
    $packageConfig = Join-Path $resolvedPackageRoot `
        'IiqWorksToolbox-V2-Preview.exe.config'
    $packageInstall = Join-Path $resolvedPackageRoot `
        'Install-V2-Preview.ps1'
    $packageUninstall = Join-Path $resolvedPackageRoot `
        'Uninstall-V2-Preview.ps1'
    foreach ($required in @(
        $packageExecutable,
        $packageConfig,
        $packageInstall,
        $packageUninstall
    )) {
        if (-not (Test-Path -LiteralPath $required -PathType Leaf)) {
            throw "V2 Preview package is missing: $required"
        }
    }
    if (Test-Path -LiteralPath (
        Join-Path $resolvedPackageRoot 'Install.ps1'
    )) {
        throw 'V2 Preview package contains the V1 stable Install.ps1.'
    }

    foreach ($packageScript in @($packageInstall, $packageUninstall)) {
        $bytes = [IO.File]::ReadAllBytes($packageScript)
        if ($bytes.Length -lt 3 -or
            $bytes[0] -ne 0xEF -or
            $bytes[1] -ne 0xBB -or
            $bytes[2] -ne 0xBF) {
            throw "Packaged script is not UTF-8 with BOM: $packageScript"
        }
    }

    $packageHash = (
        Get-FileHash -LiteralPath $packageExecutable -Algorithm SHA256
    ).Hash
    if ($packageHash -ne $manifest.executableSha256) {
        throw 'Package executable hash does not match preview manifest.'
    }
    $configEntries = @(
        $manifestFiles |
            Where-Object {
                [string] $_.name -eq
                    'IiqWorksToolbox-V2-Preview.exe.config'
            }
    )
    $packageConfigHash = (
        Get-FileHash -LiteralPath $packageConfig -Algorithm SHA256
    ).Hash
    if ($manifest.configurationFileName -ne
            'IiqWorksToolbox-V2-Preview.exe.config' -or
        $manifest.configurationSha256 -ne $packageConfigHash -or
        $configEntries.Count -ne 1 -or
        [long] $configEntries[0].length -ne
            (Get-Item -LiteralPath $packageConfig).Length -or
        [string] $configEntries[0].sha256 -ne $packageConfigHash) {
        throw 'Package config metadata does not match preview manifest.'
    }

    $stableNestedRoot = Join-Path (
        Join-Path (
            [Environment]::GetFolderPath('LocalApplicationData')
        ) 'Programs\IiqWorksToolbox'
    ) 'PreviewAttempt'
    $stableInstallRejected = $false
    try {
        & $packageInstall `
            -InstallRootOverride $stableNestedRoot `
            -DesktopOverride $desktopRoot `
            -ProgramsOverride $programsRoot | Out-Null
    } catch {
        $stableInstallRejected = $true
    }
    if (-not $stableInstallRejected) {
        throw 'V2 Preview installer accepted a path under the V1 root.'
    }
    $stableUninstallRejected = $false
    try {
        & $packageUninstall `
            -InstallRootOverride $stableNestedRoot `
            -DesktopOverride $desktopRoot `
            -ProgramsOverride $programsRoot | Out-Null
    } catch {
        $stableUninstallRejected = $true
    }
    if (-not $stableUninstallRejected) {
        throw 'V2 Preview uninstaller accepted a path under the V1 root.'
    }
    Assert-SnapshotEqual `
        -Expected $stableBefore `
        -Actual (Get-FileSnapshot -Roots $stableRoots) `
        -Label 'V1 stable assets after rejected nested-root operations'

    & $packageInstall `
        -InstallRootOverride $v2Root `
        -DesktopOverride $desktopRoot `
        -ProgramsOverride $programsRoot | Out-Null

    $installedExecutable = Join-Path $v2Root `
        'IiqWorksToolbox-V2-Preview.exe'
    $installedConfig = Join-Path $v2Root `
        'IiqWorksToolbox-V2-Preview.exe.config'
    $installedUninstaller = Join-Path $v2Root `
        'Uninstall-V2-Preview.ps1'
    foreach ($required in @(
        $installedExecutable,
        $installedConfig,
        $installedUninstaller,
        (Join-Path $v2Root 'manifest.json')
    )) {
        if (-not (Test-Path -LiteralPath $required -PathType Leaf)) {
            throw "V2 Preview installation is missing: $required"
        }
    }
    if ((Get-FileHash -LiteralPath $installedExecutable `
        -Algorithm SHA256).Hash -ne $packageHash) {
        throw 'Installed V2 Preview executable hash changed.'
    }
    if ((Get-FileHash -LiteralPath $installedConfig `
        -Algorithm SHA256).Hash -ne $packageConfigHash) {
        throw 'Installed V2 Preview config hash changed.'
    }

    $previewShortcutName = 'iiQWorks ' + (
        -join ([char[]] @(0x63D2, 0x4EF6, 0x5DE5, 0x5177, 0x7BB1))
    ) + ' V2 ' + (
        -join ([char[]] @(0x9884, 0x89C8))
    ) + '.lnk'
    $previewDesktopShortcut = Join-Path $desktopRoot $previewShortcutName
    $previewStartShortcut = Join-Path (
        Join-Path $programsRoot 'iiQWorks Plugin Toolbox V2 Preview'
    ) $previewShortcutName
    foreach ($shortcut in @(
        $previewDesktopShortcut,
        $previewStartShortcut
    )) {
        if (-not (Test-Path -LiteralPath $shortcut -PathType Leaf)) {
            throw "V2 Preview shortcut is missing: $shortcut"
        }
        if ((Get-ShortcutTarget -Shell $shell -Path $shortcut) -ne
            [IO.Path]::GetFullPath($installedExecutable)) {
            throw "V2 Preview shortcut target is incorrect: $shortcut"
        }
    }

    $stableAfterInstall = Get-FileSnapshot -Roots $stableRoots
    Assert-SnapshotEqual `
        -Expected $stableBefore `
        -Actual $stableAfterInstall `
        -Label 'V1 stable assets after V2 install'

    [IO.File]::WriteAllText(
        $installedExecutable + '.rollback',
        'owned-preview-rollback',
        [Text.Encoding]::UTF8
    )
    [IO.File]::WriteAllText(
        $installedExecutable + '.new',
        'owned-preview-staging',
        [Text.Encoding]::UTF8
    )
    [IO.File]::WriteAllText(
        $installedConfig + '.rollback',
        'owned-preview-config-rollback',
        [Text.Encoding]::UTF8
    )
    [IO.File]::WriteAllText(
        $installedConfig + '.new',
        'owned-preview-config-staging',
        [Text.Encoding]::UTF8
    )

    & $packageUninstall `
        -InstallRootOverride $v2Root `
        -DesktopOverride $desktopRoot `
        -ProgramsOverride $programsRoot | Out-Null

    foreach ($ownedExecutable in @(
        $installedExecutable,
        ($installedExecutable + '.rollback'),
        ($installedExecutable + '.new'),
        $installedConfig,
        ($installedConfig + '.rollback'),
        ($installedConfig + '.new')
    )) {
        if (Test-Path -LiteralPath $ownedExecutable -PathType Leaf) {
            throw "V2 Preview uninstall left an executable: $ownedExecutable"
        }
    }
    foreach ($shortcut in @(
        $previewDesktopShortcut,
        $previewStartShortcut
    )) {
        if (Test-Path -LiteralPath $shortcut -PathType Leaf) {
            throw "V2 Preview uninstall left a shortcut: $shortcut"
        }
    }

    $stableAfterUninstall = Get-FileSnapshot -Roots $stableRoots
    Assert-SnapshotEqual `
        -Expected $stableBefore `
        -Actual $stableAfterUninstall `
        -Label 'V1 stable assets after V2 uninstall'

    $builtExecutable = Join-Path $repoRoot `
        'src\IiqWorksToolbox\bin\Release\IiqWorksToolbox.exe'
    $assembly = [Reflection.Assembly]::LoadFile(
        [IO.Path]::GetFullPath($builtExecutable)
    )
    $updateType = $assembly.GetType(
        'IiqWorksToolbox.ToolboxUpdateService',
        $true
    )
    $scriptMethod = $updateType.GetMethod(
        'BuildInstallerScript',
        [Reflection.BindingFlags]::NonPublic -bor
            [Reflection.BindingFlags]::Static
    )
    if ($null -eq $scriptMethod) {
        throw 'Unable to inspect the V2 Preview update apply script.'
    }
    $updateApplyScript = Join-Path $scratchRoot 'apply-update.ps1'
    [IO.File]::WriteAllText(
        $updateApplyScript,
        [string] $scriptMethod.Invoke($null, @()),
        (New-Object Text.UTF8Encoding($true))
    )
    $updateApplyRoot = Join-Path $scratchRoot 'UpdateApply'
    New-Item -ItemType Directory -Path $updateApplyRoot -Force |
        Out-Null
    $updateSource = Join-Path $updateApplyRoot 'verified-preview.exe'
    $updateSourceConfig = Join-Path $updateApplyRoot `
        'verified-preview.exe.config'
    $updateTarget = Join-Path $updateApplyRoot `
        'IiqWorksToolbox-V2-Preview.exe'
    $updateTargetConfig = $updateTarget + '.config'
    $updateLog = Join-Path $updateApplyRoot 'apply-update.log'
    $oldBytes = [Text.Encoding]::UTF8.GetBytes('old-preview-build')
    $newBytes = [Text.Encoding]::UTF8.GetBytes('new-preview-build')
    $oldConfigBytes = [Text.Encoding]::UTF8.GetBytes(
        '<configuration><old /></configuration>'
    )
    $newConfigBytes = [Text.Encoding]::UTF8.GetBytes(
        '<configuration><new /></configuration>'
    )
    [IO.File]::WriteAllBytes($updateSource, $newBytes)
    [IO.File]::WriteAllBytes($updateSourceConfig, $newConfigBytes)
    [IO.File]::WriteAllBytes($updateTarget, $oldBytes)
    [IO.File]::WriteAllBytes($updateTargetConfig, $oldConfigBytes)
    $oldHash = (Get-FileHash -LiteralPath $updateTarget `
        -Algorithm SHA256).Hash
    $newHash = (Get-FileHash -LiteralPath $updateSource `
        -Algorithm SHA256).Hash
    $oldConfigHash = (Get-FileHash -LiteralPath $updateTargetConfig `
        -Algorithm SHA256).Hash
    $newConfigHash = (Get-FileHash -LiteralPath $updateSourceConfig `
        -Algorithm SHA256).Hash

    & powershell.exe -NoProfile -ExecutionPolicy Bypass `
        -File $updateApplyScript `
        -SourceExecutable $updateSource `
        -TargetExecutable $updateTarget `
        -ExpectedSha256 $newHash `
        -SourceConfig $updateSourceConfig `
        -TargetConfig $updateTargetConfig `
        -ExpectedConfigSha256 $newConfigHash `
        -WaitForPid ([int]::MaxValue) `
        -PreviousExecutable $updateTarget `
        -LogPath $updateLog `
        -SkipRestart | Out-Null
    $verifiedBackups = @(
        Get-ChildItem -LiteralPath $updateApplyRoot `
            -Filter 'IiqWorksToolbox-V2-Preview.exe.rollback.*' `
            -File |
            Where-Object {
                (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash `
                    -eq $oldHash
            }
    )
    $verifiedConfigBackups = @(
        Get-ChildItem -LiteralPath $updateApplyRoot `
            -Filter 'IiqWorksToolbox-V2-Preview.exe.config.rollback.*' `
            -File |
            Where-Object {
                (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash `
                    -eq $oldConfigHash
            }
    )
    if ($LASTEXITCODE -ne 0 -or
        (Get-FileHash -LiteralPath $updateTarget -Algorithm SHA256).Hash `
            -ne $newHash -or
        (Get-FileHash -LiteralPath $updateTargetConfig -Algorithm SHA256).Hash `
            -ne $newConfigHash -or
        $verifiedBackups.Count -ne 1 -or
        $verifiedConfigBackups.Count -ne 1 -or
        @(Get-ChildItem -LiteralPath $updateApplyRoot `
            -Filter '*.new.*' -File).Count -ne 0) {
        throw 'V2 Preview update apply success path failed.'
    }

    @($verifiedBackups) + @($verifiedConfigBackups) |
        Remove-Item -Force
    [IO.File]::WriteAllBytes($updateTarget, $oldBytes)
    [IO.File]::WriteAllBytes($updateTargetConfig, $oldConfigBytes)
    & powershell.exe -NoProfile -ExecutionPolicy Bypass `
        -File $updateApplyScript `
        -SourceExecutable $updateSource `
        -TargetExecutable $updateTarget `
        -ExpectedSha256 $newHash `
        -SourceConfig $updateSourceConfig `
        -TargetConfig $updateTargetConfig `
        -ExpectedConfigSha256 $newConfigHash `
        -WaitForPid ([int]::MaxValue) `
        -PreviousExecutable $updateTarget `
        -LogPath $updateLog `
        -SkipRestart `
        -ForcePostReplaceFailure | Out-Null
    $rollbackExitCode = $LASTEXITCODE
    if ($rollbackExitCode -eq 0 -or
        (Get-FileHash -LiteralPath $updateTarget -Algorithm SHA256).Hash `
            -ne $oldHash -or
        (Get-FileHash -LiteralPath $updateTargetConfig -Algorithm SHA256).Hash `
            -ne $oldConfigHash -or
        @(Get-ChildItem -LiteralPath $updateApplyRoot `
            -Filter '*.new.*' `
            -File).Count -ne 0 -or
        @(Get-ChildItem -LiteralPath $updateApplyRoot `
            -Filter '*.rollback.*' `
            -File).Count -ne 0) {
        throw 'V2 Preview update apply rollback path failed.'
    }
    $global:LASTEXITCODE = 0

    [pscustomobject] @{
        Channel = $manifest.channel
        Version = $manifest.version
        ExecutableSha256 = $packageHash
        ConfigSha256 = $packageConfigHash
        V1StableHashPreserved = $true
        StableNestedRootRejected = $true
        InstallVerified = $true
        ConfigInstallVerified = $true
        ShortcutIsolationVerified = $true
        UninstallVerified = $true
        UpdateExeAndConfigRollbackVerified = $true
        FinalZipVerified = $null -ne $resolvedPackageZip
        ZipSha256 = if ($null -eq $resolvedPackageZip) {
            $null
        } else {
            (Get-FileHash -LiteralPath $resolvedPackageZip `
                -Algorithm SHA256).Hash
        }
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
