Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$iconPath = Join-Path $root 'app.ico'
$pngPath = Join-Path $root 'custom.png'

function Get-SourceBitmap {
    if (Test-Path -LiteralPath $pngPath) {
        Write-Host "Источник: custom.png"
        return [System.Drawing.Image]::FromFile($pngPath)
    }

    if (Test-Path -LiteralPath $iconPath) {
        Write-Host "Источник: app.ico"
        try {
            $icon = New-Object System.Drawing.Icon($iconPath, 256, 256)
            return $icon.ToBitmap()
        }
        catch {
            return [System.Drawing.Image]::FromFile($iconPath)
        }
    }

    Write-Host "Источник не найден, рисую стандартную иконку"
    $bitmap = New-Object System.Drawing.Bitmap(256, 256, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.Clear([System.Drawing.Color]::Transparent)
    $rect = New-Object System.Drawing.Rectangle(0, 0, 256, 256)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(255, 179, 157, 219), [System.Drawing.Color]::FromArgb(255, 94, 53, 177), 45.0)
    $graphics.FillEllipse($brush, 10, 10, 236, 236)
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, 22)
    $graphics.DrawEllipse($pen, 50, 50, 108, 108)
    $graphics.DrawLine($pen, 148, 148, 205, 205)
    $pen.Dispose()
    $brush.Dispose()
    $graphics.Dispose()
    return $bitmap
}

function New-IconFrame([System.Drawing.Image] $source, [int] $size) {
    $bitmap = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.Clear([System.Drawing.Color]::Transparent)
    $graphics.DrawImage($source, 0, 0, $size, $size)
    $graphics.Dispose()

    $rect = New-Object System.Drawing.Rectangle(0, 0, $size, $size)
    $locked = $bitmap.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $pixels = New-Object byte[] ($locked.Stride * $size)
    [System.Runtime.InteropServices.Marshal]::Copy($locked.Scan0, $pixels, 0, $pixels.Length)
    $bitmap.UnlockBits($locked)
    $bitmap.Dispose()

    $maskStride = [int]([math]::Floor(($size + 31) / 32) * 4)
    $maskSize = $maskStride * $size
    $stride = $locked.Stride

    $stream = New-Object System.IO.MemoryStream
    $writer = New-Object System.IO.BinaryWriter($stream)

    $writer.Write([UInt32] 40)
    $writer.Write([Int32] $size)
    $writer.Write([Int32] ($size * 2))
    $writer.Write([UInt16] 1)
    $writer.Write([UInt16] 32)
    $writer.Write([UInt32] 0)
    $writer.Write([UInt32] ($size * $size * 4 + $maskSize))
    $writer.Write([Int32] 0)
    $writer.Write([Int32] 0)
    $writer.Write([UInt32] 0)
    $writer.Write([UInt32] 0)

    for ($row = $size - 1; $row -ge 0; $row--) {
        $writer.Write($pixels, $row * $stride, $stride)
    }

    $writer.Write((New-Object byte[] $maskSize))
    $writer.Flush()

    $bytes = $stream.ToArray()
    $writer.Dispose()
    $stream.Dispose()

    return , @($size, $bytes)
}

$source = Get-SourceBitmap
$sizes = @(16, 32, 48, 64, 128, 256)
$frames = @()

foreach ($size in $sizes) {
    $frames += , (New-IconFrame $source $size)
}

$source.Dispose()

$fileStream = [System.IO.File]::Create($iconPath)
$writer = New-Object System.IO.BinaryWriter($fileStream)

$writer.Write([UInt16] 0)
$writer.Write([UInt16] 1)
$writer.Write([UInt16] $frames.Count)

$offset = 6 + 16 * $frames.Count

foreach ($frame in $frames) {
    $size = $frame[0]
    $data = $frame[1]
    $dimension = if ($size -ge 256) { 0 } else { $size }

    $writer.Write([Byte] $dimension)
    $writer.Write([Byte] $dimension)
    $writer.Write([Byte] 0)
    $writer.Write([Byte] 0)
    $writer.Write([UInt16] 1)
    $writer.Write([UInt16] 32)
    $writer.Write([UInt32] $data.Length)
    $writer.Write([UInt32] $offset)

    $offset += $data.Length
}

foreach ($frame in $frames) {
    $writer.Write($frame[1])
}

$writer.Flush()
$writer.Dispose()
$fileStream.Dispose()

Write-Host "Готово: $iconPath перепакован в классический формат (16-256, BMP-кадры)"
