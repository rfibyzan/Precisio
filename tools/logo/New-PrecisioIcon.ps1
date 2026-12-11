<#
.SYNOPSIS
    Draws Precisio's logo into src/Precisio.App/Resources/Precisio.ico.

.DESCRIPTION
    The same shape as the title bar's logo (src/Precisio.App/Ui/Logo.cs), in units of an 18-unit square: a square
    with corners of 5, a ring 9 across and 1.5 thick, and a dot 2 across. Light-mode colours, with a thin lighter
    edge inside the square so the dark square still stands out on a dark taskbar.

    GDI+ (System.Drawing) with anti-aliasing and half-pixel offset, as Canvas draws. Each size is a PNG inside the
    ICO, which Windows reads from Vista on. Run it again whenever the logo changes, and commit the result.

.PARAMETER Preview
    Also writes each size over a light and a dark background into this folder, to look at.
#>
param(
    [string]$Output = (Join-Path $PSScriptRoot '..\..\src\Precisio.App\Resources\Precisio.ico'),
    [string]$Preview
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$tile = [System.Drawing.Color]::FromArgb(255, 0x18, 0x18, 0x1B)  # Primary (light)
$mark = [System.Drawing.Color]::FromArgb(255, 0xFA, 0xFA, 0xFA)  # PrimaryForeground (light)
$edge = [System.Drawing.Color]::FromArgb(255, 0x52, 0x52, 0x5B)  # zinc-600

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

    $unit = $size / 18.0
    $path = New-RoundedPath 0 0 $size $size (5 * $unit)
    $brush = New-Object System.Drawing.SolidBrush($tile)
    $g.FillPath($brush, $path)

    # The edge: a stroke inside the square, like Canvas.StrokeRounded.
    $edgeWidth = [Math]::Max(1.0, $size / 48.0)
    $inset = $edgeWidth / 2
    $edgePath = New-RoundedPath $inset $inset ($size - $inset) ($size - $inset) (5 * $unit - $inset)
    $edgePen = New-Object System.Drawing.Pen($edge, $edgeWidth)
    $g.DrawPath($edgePen, $edgePath)

    # The ring and the dot, like Canvas.StrokeCircle and FillCircle.
    $center = $size / 2.0
    # Below 18 px the mark keeps its 18 px size and the ring is 2 px thick: thinner turns grey. Logo.cs does the same.
    $markUnit = [Math]::Max(1.0, $unit)
    $ringWidth = if ($size -lt 18) { 2.0 } else { 1.5 * $unit }
    $r = 4.5 * $markUnit - $ringWidth / 2
    $ringPen = New-Object System.Drawing.Pen($mark, $ringWidth)
    $g.DrawEllipse($ringPen, $center - $r, $center - $r, $r * 2, $r * 2)
    $dot = 1 * $markUnit
    $markBrush = New-Object System.Drawing.SolidBrush($mark)
    $g.FillEllipse($markBrush, $center - $dot, $center - $dot, $dot * 2, $dot * 2)

    $g.Dispose(); $brush.Dispose(); $edgePen.Dispose(); $ringPen.Dispose(); $markBrush.Dispose()
    $path.Dispose(); $edgePath.Dispose()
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
