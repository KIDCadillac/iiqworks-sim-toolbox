[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

Add-Type -AssemblyName System.Drawing

$projectRoot = Join-Path $PSScriptRoot '..\src\IiqWorksToolbox'
$assetRoot = Join-Path $projectRoot 'Assets'
$iconPath = Join-Path $assetRoot 'IiqWorksToolbox.ico'
$previewPath = Join-Path $assetRoot 'IiqWorksToolbox-256.png'
$iconSizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$orange = [System.Drawing.Color]::FromArgb(255, 234, 105, 34)
$white = [System.Drawing.Color]::White

New-Item -ItemType Directory -Path $assetRoot -Force | Out-Null

function New-RoundedRectanglePath {
    param(
        [float] $X,
        [float] $Y,
        [float] $Width,
        [float] $Height,
        [float] $Radius
    )

    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $diameter = $Radius * 2.0
    $path.AddArc($X, $Y, $diameter, $diameter, 180, 90)
    $path.AddArc(
        $X + $Width - $diameter,
        $Y,
        $diameter,
        $diameter,
        270,
        90
    )
    $path.AddArc(
        $X + $Width - $diameter,
        $Y + $Height - $diameter,
        $diameter,
        $diameter,
        0,
        90
    )
    $path.AddArc(
        $X,
        $Y + $Height - $diameter,
        $diameter,
        $diameter,
        90,
        90
    )
    $path.CloseFigure()
    return $path
}

function New-IconPngBytes {
    param([int] $Size)

    $scale = 4
    $renderSize = $Size * $scale
    $renderBitmap = New-Object System.Drawing.Bitmap(
        $renderSize,
        $renderSize,
        [System.Drawing.Imaging.PixelFormat]::Format32bppArgb
    )
    $targetBitmap = $null
    $graphics = $null
    $targetGraphics = $null
    $backgroundBrush = $null
    $gearBrush = $null
    $holeBrush = $null
    $backgroundPath = $null
    $pngStream = $null

    try {
        $graphics = [System.Drawing.Graphics]::FromImage($renderBitmap)
        $graphics.SmoothingMode =
            [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.CompositingQuality =
            [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $graphics.PixelOffsetMode =
            [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.Clear([System.Drawing.Color]::Transparent)

        $inset = [float](0.5 * $scale)
        $backgroundPath = New-RoundedRectanglePath `
            -X $inset `
            -Y $inset `
            -Width ($renderSize - (2.0 * $inset)) `
            -Height ($renderSize - (2.0 * $inset)) `
            -Radius ([float]($renderSize * 0.16))
        $backgroundBrush = New-Object System.Drawing.SolidBrush($orange)
        $graphics.FillPath($backgroundBrush, $backgroundPath)

        $center = [float]($renderSize / 2.0)
        $smallFrame = $Size -le 24
        $outerRadius = if ($smallFrame) {
            [float]($renderSize * 0.31)
        } else {
            [float]($renderSize * 0.36)
        }
        $rootRadius = if ($smallFrame) {
            [float]($renderSize * 0.22)
        } else {
            [float]($renderSize * 0.265)
        }
        $pointList = New-Object `
            'System.Collections.Generic.List[System.Drawing.PointF]'

        for ($tooth = 0; $tooth -lt 8; $tooth++) {
            $centerAngle = (-90.0 + ($tooth * 45.0)) *
                [Math]::PI / 180.0
            foreach ($part in @(
                @{ Offset = -18.0; Radius = $rootRadius },
                @{ Offset = -12.0; Radius = $outerRadius },
                @{ Offset =  12.0; Radius = $outerRadius },
                @{ Offset =  18.0; Radius = $rootRadius }
            )) {
                $angle = $centerAngle +
                    ([double]$part.Offset * [Math]::PI / 180.0)
                $radius = [double]$part.Radius
                $pointList.Add(
                    [System.Drawing.PointF]::new(
                        [float]($center + ([Math]::Cos($angle) * $radius)),
                        [float]($center + ([Math]::Sin($angle) * $radius))
                    )
                )
            }
        }

        $gearBrush = New-Object System.Drawing.SolidBrush($white)
        $graphics.FillPolygon($gearBrush, $pointList.ToArray())

        $holeRadius = if ($smallFrame) {
            [float]($renderSize * 0.06)
        } else {
            [float]($renderSize * 0.105)
        }
        $holeBrush = New-Object System.Drawing.SolidBrush($orange)
        $graphics.FillEllipse(
            $holeBrush,
            $center - $holeRadius,
            $center - $holeRadius,
            $holeRadius * 2.0,
            $holeRadius * 2.0
        )

        $targetBitmap = New-Object System.Drawing.Bitmap(
            $Size,
            $Size,
            [System.Drawing.Imaging.PixelFormat]::Format32bppArgb
        )
        $targetGraphics = [System.Drawing.Graphics]::FromImage($targetBitmap)
        $targetGraphics.CompositingMode =
            [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
        $targetGraphics.CompositingQuality =
            [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $targetGraphics.InterpolationMode =
            [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $targetGraphics.PixelOffsetMode =
            [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $targetGraphics.SmoothingMode =
            [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $targetGraphics.DrawImage(
            $renderBitmap,
            (New-Object System.Drawing.Rectangle(0, 0, $Size, $Size)),
            0,
            0,
            $renderSize,
            $renderSize,
            [System.Drawing.GraphicsUnit]::Pixel
        )

        $pngStream = New-Object System.IO.MemoryStream
        $targetBitmap.Save(
            $pngStream,
            [System.Drawing.Imaging.ImageFormat]::Png
        )
        return $pngStream.ToArray()
    } finally {
        if ($pngStream) { $pngStream.Dispose() }
        if ($targetGraphics) { $targetGraphics.Dispose() }
        if ($targetBitmap) { $targetBitmap.Dispose() }
        if ($holeBrush) { $holeBrush.Dispose() }
        if ($gearBrush) { $gearBrush.Dispose() }
        if ($backgroundBrush) { $backgroundBrush.Dispose() }
        if ($backgroundPath) { $backgroundPath.Dispose() }
        if ($graphics) { $graphics.Dispose() }
        $renderBitmap.Dispose()
    }
}

$frames = @(
    foreach ($size in $iconSizes) {
        [pscustomobject]@{
            Size = $size
            Bytes = [byte[]](New-IconPngBytes -Size $size)
        }
    }
)

$iconStream = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter($iconStream)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$frames.Count)

    $imageOffset = 6 + (16 * $frames.Count)
    foreach ($frame in $frames) {
        $dimension = if ($frame.Size -eq 256) {
            [byte]0
        } else {
            [byte]$frame.Size
        }
        $writer.Write($dimension)
        $writer.Write($dimension)
        $writer.Write([byte]0)
        $writer.Write([byte]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$frame.Bytes.Length)
        $writer.Write([uint32]$imageOffset)
        $imageOffset += $frame.Bytes.Length
    }

    foreach ($frame in $frames) {
        $writer.Write($frame.Bytes)
    }

    [System.IO.File]::WriteAllBytes($iconPath, $iconStream.ToArray())
    [System.IO.File]::WriteAllBytes(
        $previewPath,
        ($frames | Where-Object Size -eq 256).Bytes
    )
} finally {
    $writer.Dispose()
    $iconStream.Dispose()
}

[pscustomobject]@{
    Icon = $iconPath
    Preview = $previewPath
    Sizes = ($iconSizes -join ', ')
    IconSha256 = (Get-FileHash -LiteralPath $iconPath -Algorithm SHA256).Hash
}
