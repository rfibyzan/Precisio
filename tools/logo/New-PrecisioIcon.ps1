<#
.SYNOPSIS
    Draws Precisio's logo into crates/precisio/resources/Precisio.ico.

.DESCRIPTION
    The same shape as the title bar's logo (draw_logo in crates/precisio/src/ui/icons.rs), in units of a 256-unit square: a blue tile, a
    "P" with a square corner and an open bowl, and a target's dot inside the bowl. Every edge of the "P" is rounded to
    whole pixels, so its strokes stay sharp at 16 px.

    GDI+ (System.Drawing) with anti-aliasing and half-pixel offset, as Canvas draws. Each size is a PNG inside the
    ICO, which Windows reads from Vista on. Run it again whenever the logo changes, and commit the result.

.PARAMETER Preview
    Also writes each size over a light and a dark background into this folder, to look at.
#>
param(
    [string]$Output = (Join-Path $PSScriptRoot '..\..\crates\precisio\resources\Precisio.ico'),
    [string]$Preview
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$tileTop = [System.Drawing.Color]::FromArgb(255, 0x3B, 0x82, 0xF6)
$tileBottom = [System.Drawing.Color]::FromArgb(255, 0x1D, 0x4E, 0xD8)
$mark = [System.Drawing.Color]::FromArgb(255, 0xFF, 0xFF, 0xFF)

function New-RoundedPath([float]$left, [float]$top, [float]$right, [float]$bottom, [float]$radius) {
    $d = [Math]::Max(0, [Math]::Min($radius * 2, [Math]::Min($right - $left, $bottom - $top)))
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($left, $top, $d, $d, 180, 90)
    $path.AddArc($right - $d, $top, $d, $d, 270, 90)
    $path.AddArc($right - $d, $bottom - $d, $d, $d, 0, 90)
    $path.AddArc($left, $bottom - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-LogoBitmap([int]$size) {
    $bitmap = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
    $g.Clear([System.Drawing.Color]::Transparent)

    $unit = $size / 256.0
    $path = New-RoundedPath 0 0 $size $size (62 * $unit)
    $from = New-Object System.Drawing.PointF(0, 0)
    $to = New-Object System.Drawing.PointF(0, $size)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($from, $to, $tileTop, $tileBottom)
    $brush.WrapMode = [System.Drawing.Drawing2D.WrapMode]::TileFlipXY
    $g.FillPath($brush, $path)

    # The "P", like Logo.Paint: [Math]::Round here and MathF.Round there both round a half to the even number.
    $stroke = [Math]::Max(2, [Math]::Round(24 * $unit))
    $width = 2 * [Math]::Round(69 * $unit)
    $height = 2 * [Math]::Round(90 * $unit)
    $bowl = 2 * [Math]::Round(62 * $unit)
    $left = [Math]::Floor(($size - $width) / 2)
    $top = [Math]::Floor(($size - $height) / 2)
    $half = $stroke / 2.0
    $stem = $left + $half
    $upper = $top + $half
    $lower = $top + $bowl - $half
    $radius = ($lower - $upper) / 2
    $turn = $left + $width - $half - $radius
    $open = [Math]::Min($turn, $left + $stroke + [Math]::Max(1, [Math]::Round(18 * $unit)) + $half)

    $pen = New-Object System.Drawing.Pen($mark, $stroke)
    $pen.StartCap = $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawLine($pen, [float]$stem, [float]($top + $height - $half), [float]$stem, [float]$upper)
    $g.DrawLine($pen, [float]$stem, [float]$upper, [float]$turn, [float]$upper)
    $g.DrawArc($pen, [float]($turn - $radius), [float]$upper, [float](2 * $radius), [float](2 * $radius), [float]270, [float]180)
    $g.DrawLine($pen, [float]$turn, [float]$lower, [float]$open, [float]$lower)
    $dot = [Math]::Max(1, [Math]::Round(18 * $unit))
    $markBrush = New-Object System.Drawing.SolidBrush($mark)
    $g.FillEllipse($markBrush, [float]($left + $width / 2.0 - $dot), [float]($top + $bowl / 2.0 - $dot), [float](2 * $dot), [float](2 * $dot))

    $g.Dispose(); $brush.Dispose(); $pen.Dispose(); $markBrush.Dispose(); $path.Dispose()
    return $bitmap
}

$images = @()
foreach ($size in $sizes) {
    $bitmap = New-LogoBitmap $size
    $stream = New-Object System.IO.MemoryStream
    $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $images += , @($size, $stream.ToArray())

    if ($Preview) {
        New-Item -ItemType Directory -Force $Preview | Out-Null
        foreach ($background in @(@('light', 0xF3, 0xF3, 0xF3), @('dark', 0x1C, 0x1C, 0x1C))) {
            $pad = [Math]::Max(4, $size / 4)
            $canvas = New-Object System.Drawing.Bitmap(($size + 2 * $pad), ($size + 2 * $pad))
            $g = [System.Drawing.Graphics]::FromImage($canvas)
            $g.Clear([System.Drawing.Color]::FromArgb(255, $background[1], $background[2], $background[3]))
            $g.DrawImageUnscaled($bitmap, $pad, $pad)
            $g.Dispose()
            $canvas.Save((Join-Path $Preview "logo-$size-$($background[0]).png"), [System.Drawing.Imaging.ImageFormat]::Png)
            $canvas.Dispose()
        }
    }

    $bitmap.Dispose()
}

# ICONDIR, then one ICONDIRENTRY per image, then the PNGs.
$file = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter($file)
$writer.Write([uint16]0)
$writer.Write([uint16]1)
$writer.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($image in $images) {
    $size = $image[0]
    $bytes = $image[1]
    $side = if ($size -ge 256) { 0 } else { $size }
    $writer.Write([byte]$side)
    $writer.Write([byte]$side)
    $writer.Write([byte]0)       # no palette
    $writer.Write([byte]0)       # reserved
    $writer.Write([uint16]1)     # planes
    $writer.Write([uint16]32)    # bits per pixel
    $writer.Write([uint32]$bytes.Length)
    $writer.Write([uint32]$offset)
    $offset += $bytes.Length
}

foreach ($image in $images) {
    $writer.Write([byte[]]$image[1])
}

$writer.Flush()
$target = [System.IO.Path]::GetFullPath($Output)
[System.IO.File]::WriteAllBytes($target, $file.ToArray())
$writer.Dispose()
"Wrote $target ($((Get-Item $target).Length) bytes)"
