Add-Type -AssemblyName System.Drawing

$scriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$outputPath = [System.IO.Path]::GetFullPath((Join-Path $scriptRoot '..\app.ico'))

function New-IconBitmap([int] $size) {
    $bitmap = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.Clear([System.Drawing.Color]::Transparent)

    $rect = New-Object System.Drawing.Rectangle(0, 0, $size, $size)
    $background = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.Color]::FromArgb(255, 179, 157, 219),
        [System.Drawing.Color]::FromArgb(255, 94, 53, 177),
        45.0)

    $inset = [Math]::Max(1, [int]($size * 0.04))
    $graphics.FillEllipse($background, $inset, $inset, $size - 2 * $inset, $size - 2 * $inset)

    $penWidth = [Math]::Max(1.0, $size * 0.085)
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, $penWidth)
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round

    $lensDiameter = $size * 0.42
    $lensX = $size * 0.20
    $lensY = $size * 0.20
    $graphics.DrawEllipse($pen, $lensX, $lensY, $lensDiameter, $lensDiameter)

    $handleStart = New-Object System.Drawing.PointF(($lensX + $lensDiameter * 0.78), ($lensY + $lensDiameter * 0.78))
    $handleEnd = New-Object System.Drawing.PointF(($size * 0.80), ($size * 0.80))
    $graphics.DrawLine($pen, $handleStart, $handleEnd)

    $pen.Dispose()
    $background.Dispose()
    $graphics.Dispose()

    return $bitmap
}

$sizes = @(16, 32, 48, 64, 128, 256)
$frames = @()

foreach ($size in $sizes) {
    $bitmap = New-IconBitmap $size
    $stream = New-Object System.IO.MemoryStream
    $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $frames += , @($size, $stream.ToArray())
    $stream.Dispose()
    $bitmap.Dispose()
}

$fileStream = [System.IO.File]::Create($outputPath)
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

Write-Host "Иконка создана: $outputPath"
