#Requires -Version 5.1
$ErrorActionPreference = 'Stop'

$root       = Split-Path -Parent $PSScriptRoot
$iconPath   = Join-Path $root 'app.ico'
$pngPath    = Join-Path $root 'custom.png'
$tempPath   = Join-Path $root 'app.ico.new'
$frameSizes = @(16, 32, 48, 64, 128, 256)

function ConvertTo-Bitmap {
    param([byte[]] $Bytes)

    $stream = [System.IO.MemoryStream]::new()
    $stream.Write($Bytes, 0, $Bytes.Length)
    $stream.Position = 0

    $image = [System.Drawing.Image]::FromStream($stream, $true, $false)
    $copy = [System.Drawing.Bitmap]::new($image)
    $image.Dispose()
    $stream.Dispose()
    return $copy
}

function Get-IcoLargestFrame {
    param([byte[]] $Bytes)

    $count = [System.BitConverter]::ToUInt16($Bytes, 4)
    if ($count -lt 1) { throw 'ICO не содержит кадров' }

    $best = $null
    for ($i = 0; $i -lt $count; $i++) {
        $entry = 6 + 16 * $i
        $width = [int] $Bytes[$entry]
        if ($width -eq 0) { $width = 256 }
        $length = [int] [System.BitConverter]::ToUInt32($Bytes, $entry + 8)
        $offset = [int] [System.BitConverter]::ToUInt32($Bytes, $entry + 12)
        if (($null -eq $best) -or ($width -gt $best.Width)) {
            $best = [pscustomobject]@{ Width = $width; Length = $length; Offset = $offset }
        }
    }

    $frame = [byte[]]::new($best.Length)
    [System.Array]::Copy($Bytes, $best.Offset, $frame, 0, $best.Length)
    return $frame
}

function Get-SourceBitmap {
    param([string] $Path)

    $bytes = [System.IO.File]::ReadAllBytes($Path)
    if ($bytes.Length -lt 8) { throw "Файл пустой или повреждён: $Path" }

    $isPng = ($bytes[0] -eq 0x89) -and ($bytes[1] -eq 0x50) -and ($bytes[2] -eq 0x4E) -and ($bytes[3] -eq 0x47)
    if ($isPng) {
        Write-Host 'Источник: PNG'
        return (ConvertTo-Bitmap $bytes)
    }

    $isIco = ($bytes[0] -eq 0) -and ($bytes[1] -eq 0) -and ($bytes[2] -eq 1) -and ($bytes[3] -eq 0)
    if ($isIco) {
        $frame = Get-IcoLargestFrame $bytes
        if (($frame.Length -gt 8) -and ($frame[0] -eq 0x89) -and ($frame[1] -eq 0x50)) {
            Write-Host 'Источник: ICO, старший кадр в PNG'
            return (ConvertTo-Bitmap $frame)
        }

        Write-Host 'Источник: ICO, старший кадр в BMP'
        $stream = [System.IO.MemoryStream]::new()
        $stream.Write($bytes, 0, $bytes.Length)
        $stream.Position = 0
        $icon = [System.Drawing.Icon]::new($stream, 256, 256)
        $bitmap = $icon.ToBitmap()
        $copy = [System.Drawing.Bitmap]::new($bitmap)
        $bitmap.Dispose()
        $icon.Dispose()
        $stream.Dispose()
        return $copy
    }

    throw "Неизвестный формат файла, ожидался PNG или ICO: $Path"
}

function New-DefaultBitmap {
    $bitmap = [System.Drawing.Bitmap]::new(256, 256, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.Clear([System.Drawing.Color]::Transparent)
    $rect = [System.Drawing.Rectangle]::new(0, 0, 256, 256)
    $brush = [System.Drawing.Drawing2D.LinearGradientBrush]::new($rect, [System.Drawing.Color]::FromArgb(255, 179, 157, 219), [System.Drawing.Color]::FromArgb(255, 94, 53, 177), 45.0)
    $graphics.FillEllipse($brush, 10, 10, 236, 236)
    $pen = [System.Drawing.Pen]::new([System.Drawing.Color]::White, 22)
    $graphics.DrawEllipse($pen, 50, 50, 108, 108)
    $graphics.DrawLine($pen, 148, 148, 205, 205)
    $pen.Dispose()
    $brush.Dispose()
    $graphics.Dispose()
    return $bitmap
}

function New-IconFrame {
    param([System.Drawing.Image] $Source, [int] $Size)

    $bitmap = [System.Drawing.Bitmap]::new($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $graphics.Clear([System.Drawing.Color]::Transparent)
    $graphics.DrawImage($Source, [System.Drawing.Rectangle]::new(0, 0, $Size, $Size))
    $graphics.Dispose()

    $rect = [System.Drawing.Rectangle]::new(0, 0, $Size, $Size)
    $locked = $bitmap.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $stride = [int] $locked.Stride
    $pixels = [byte[]]::new($stride * $Size)
    [System.Runtime.InteropServices.Marshal]::Copy($locked.Scan0, $pixels, 0, $pixels.Length)
    $bitmap.UnlockBits($locked)
    $bitmap.Dispose()

    $maskStride = [int] ([math]::Floor(($Size + 31) / 32) * 4)
    $maskSize = $maskStride * $Size

    $stream = [System.IO.MemoryStream]::new()
    $writer = [System.IO.BinaryWriter]::new($stream)

    $writer.Write([uint32] 40)
    $writer.Write([int32] $Size)
    $writer.Write([int32] ($Size * 2))
    $writer.Write([uint16] 1)
    $writer.Write([uint16] 32)
    $writer.Write([uint32] 0)
    $writer.Write([uint32] (($Size * $Size * 4) + $maskSize))
    $writer.Write([int32] 0)
    $writer.Write([int32] 0)
    $writer.Write([uint32] 0)
    $writer.Write([uint32] 0)

    for ($row = $Size - 1; $row -ge 0; $row--) {
        $writer.Write($pixels, $row * $stride, $Size * 4)
    }

    $writer.Write([byte[]]::new($maskSize))
    $writer.Flush()

    $data = $stream.ToArray()
    $writer.Dispose()
    $stream.Dispose()

    return [pscustomobject]@{ Size = $Size; Data = $data }
}

$ok = $false

try {
    Add-Type -AssemblyName System.Drawing

    if (Test-Path -LiteralPath $pngPath) {
        $source = Get-SourceBitmap $pngPath
    }
    elseif (Test-Path -LiteralPath $iconPath) {
        $source = Get-SourceBitmap $iconPath
    }
    else {
        Write-Host 'Нет ни custom.png, ни app.ico - рисую стандартную иконку'
        $source = New-DefaultBitmap
    }

    $frames = [System.Collections.Generic.List[object]]::new()
    foreach ($size in $frameSizes) {
        $frames.Add((New-IconFrame $source $size))
    }
    $source.Dispose()

    $stream = [System.IO.MemoryStream]::new()
    $writer = [System.IO.BinaryWriter]::new($stream)

    $writer.Write([uint16] 0)
    $writer.Write([uint16] 1)
    $writer.Write([uint16] $frames.Count)

    $offset = 6 + 16 * $frames.Count
    foreach ($frame in $frames) {
        $dimension = if ($frame.Size -ge 256) { 0 } else { $frame.Size }

        $writer.Write([byte] $dimension)
        $writer.Write([byte] $dimension)
        $writer.Write([byte] 0)
        $writer.Write([byte] 0)
        $writer.Write([uint16] 1)
        $writer.Write([uint16] 32)
        $writer.Write([uint32] $frame.Data.Length)
        $writer.Write([uint32] $offset)

        $offset += $frame.Data.Length
    }

    foreach ($frame in $frames) {
        $writer.Write($frame.Data)
    }

    $writer.Flush()
    $iconBytes = $stream.ToArray()
    $writer.Dispose()
    $stream.Dispose()

    [System.IO.File]::WriteAllBytes($tempPath, $iconBytes)

    $head = [System.IO.File]::ReadAllBytes($tempPath)
    if ($head[0] -ne 0 -or $head[1] -ne 0 -or $head[2] -ne 1 -or $head[3] -ne 0 -or $head[4] -ne $frames.Count) {
        throw 'Собранный файл не является корректным ICO'
    }

    if (Test-Path -LiteralPath $iconPath) {
        $item = Get-Item -LiteralPath $iconPath -Force
        $attributes = [int] $item.Attributes
        $readOnly = [int] [System.IO.FileAttributes]::ReadOnly
        if (($attributes -band $readOnly) -ne 0) {
            $item.Attributes = [System.IO.FileAttributes] ($attributes -band (-bnot $readOnly))
        }
    }

    Move-Item -LiteralPath $tempPath -Destination $iconPath -Force

    Write-Host ('Готово: {0}, кадров {1}, {2} байт' -f $iconPath, $frames.Count, $iconBytes.Length)
    Write-Host 'Пересоберите проект, чтобы иконка попала в MercuryChecker.exe'

    $ok = $true
}
catch {
    Write-Host ('ОШИБКА: ' + $_.Exception.Message)
}
finally {
    if (Test-Path -LiteralPath $tempPath) {
        Remove-Item -LiteralPath $tempPath -Force -ErrorAction SilentlyContinue
    }
}

if ($ok) { exit 0 } else { exit 1 }
