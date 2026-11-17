<#
.SYNOPSIS
Draws the app icon: src\HapticsShowcase\Assets\AppIcon.ico.

.DESCRIPTION
An original drawing, made here with System.Drawing: a vinyl record on the app's indigo tile, with haptic ripples rising off its edge,
for the DJ Scratch prototype that leads the showcase. It sets the app apart from the other demo apps on the taskbar and the desktop.
Each size is drawn on its own grid rather than shrunk from the largest, so the small ones stay sharp: the 16 and 20 pixel sizes
keep the disc, its label and one ripple; grooves, sheen and more ripples appear as the size allows.

The project embeds AppIcon.ico in the exe (Explorer, Start and shortcuts show it), and the window sets it as its title bar and
taskbar icon. -Preview writes a PNG sheet of the sizes on dark and light backgrounds, with the small ones enlarged.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\Render-Icons.ps1 -Preview $env:TEMP\icons.png
#>
[CmdletBinding()]
param([string]$Preview)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot -Parent
# Windows picks the nearest of these for each place and scale: 16 to 32 for the title bar, 24 to 48 for the taskbar, 48 to 96 for
# desktop shortcuts, 256 for large views. Up to 48 they are stored as bitmaps, above that as PNG.
$sizes = 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 128, 256
$look = @{ Top = '#7377E3'; Bottom = '#2E3176'; Label = '#F7B23B'; LabelEdge = '#B9741A'; Disc = '#18181F'; DiscEdge = '#33333F' }

function Get-Color([string]$hex, [int]$alpha = 255) {
    $c = [Drawing.ColorTranslator]::FromHtml($hex)
    [Drawing.Color]::FromArgb($alpha, $c.R, $c.G, $c.B)
}

function New-RoundedPath([single]$x, [single]$y, [single]$size, [single]$radius) {
    $d = 2 * $radius
    $path = New-Object Drawing.Drawing2D.GraphicsPath
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $size - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $size - $d, $y + $size - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $size - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $path
}

function Add-Circle([Drawing.Graphics]$g, $brush, [single]$cx, [single]$cy, [single]$r) {
    $g.FillEllipse($brush, $cx - $r, $cy - $r, 2 * $r, 2 * $r)
}

function New-IconBitmap([int]$size) {
    $bitmap = New-Object Drawing.Bitmap $size, $size, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $g.CompositingQuality = 'HighQuality'
    $g.Clear([Drawing.Color]::Transparent)

    # The tile, on whole pixels so its edges stay crisp at small sizes.
    $margin = [Math]::Round($size * 0.04)
    $tile = $size - 2 * $margin
    $tilePath = New-RoundedPath $margin $margin $tile ($tile * 0.22)
    $fill = New-Object Drawing.Drawing2D.LinearGradientBrush (New-Object Drawing.PointF 0, ($margin - 1)),
        (New-Object Drawing.PointF 0, ($margin + $tile + 1)), (Get-Color $look.Top), (Get-Color $look.Bottom)
    $g.FillPath($fill, $tilePath)

    # The record sits low and left, leaving the upper right for the ripples. Small sizes get a bigger disc and fewer ripples.
    $small = $size -le 20
    $r = [single]($tile * $(if ($small) { 0.35 } else { 0.30 }))
    $cx = [single]($margin + $tile * $(if ($small) { 0.43 } else { 0.42 }))
    $cy = [single]($margin + $tile * $(if ($small) { 0.57 } else { 0.60 }))
    if ($size -ge 30) { Add-Circle $g (New-Object Drawing.SolidBrush (Get-Color '#000000' 80)) $cx ($cy + $size * 0.025) $r }
    Add-Circle $g (New-Object Drawing.SolidBrush (Get-Color $look.Disc)) $cx $cy $r

    $labelR = [single]($r * 0.36)
    if ($size -ge 24) {
        # Grooves: fine rings between the label and the rim, a few more as the size grows.
        $rings = if ($size -ge 96) { 7 } elseif ($size -ge 48) { 5 } elseif ($size -ge 32) { 3 } else { 2 }
        $groove = New-Object Drawing.Pen (Get-Color '#FFFFFF' 34), ([single][Math]::Max(0.8, $size / 160))
        for ($i = 1; $i -le $rings; $i++) {
            $gr = [single]($labelR * 1.25 + ($r * 0.94 - $labelR * 1.25) * $i / $rings)
            $g.DrawEllipse($groove, $cx - $gr, $cy - $gr, 2 * $gr, 2 * $gr)
        }
    }
    if ($size -ge 40) {
        # Sheen: two opposite wedges of light, the way a record catches a lamp.
        $ring = New-Object Drawing.Drawing2D.GraphicsPath
        $ring.AddEllipse($cx - $r, $cy - $r, 2 * $r, 2 * $r)
        $ring.AddEllipse($cx - $labelR, $cy - $labelR, 2 * $labelR, 2 * $labelR)
        $g.SetClip($ring)
        $sheen = New-Object Drawing.SolidBrush (Get-Color '#FFFFFF' 30)
        $g.FillPie($sheen, $cx - $r, $cy - $r, 2 * $r, 2 * $r, -150, 38)
        $g.FillPie($sheen, $cx - $r, $cy - $r, 2 * $r, 2 * $r, 30, 38)
        $g.ResetClip()
    }
    $rim = New-Object Drawing.Pen (Get-Color $look.DiscEdge), ([single][Math]::Max(1, $size / 96))
    $g.DrawEllipse($rim, $cx - $r, $cy - $r, 2 * $r, 2 * $r)

    # The label and the spindle hole.
    Add-Circle $g (New-Object Drawing.SolidBrush (Get-Color $look.Label)) $cx $cy $labelR
    if ($size -ge 32) {
        $edge = New-Object Drawing.Pen (Get-Color $look.LabelEdge), ([single][Math]::Max(1, $size / 128))
        $g.DrawEllipse($edge, $cx - $labelR, $cy - $labelR, 2 * $labelR, 2 * $labelR)
    }
    Add-Circle $g (New-Object Drawing.SolidBrush (Get-Color $look.Disc)) $cx $cy ([single][Math]::Max(0.8, $labelR * 0.22))

    # Haptic ripples off the upper-right rim, fading outward, at least a pixel apart so they never merge.
    $count = if ($size -le 20) { 1 } elseif ($size -le 36) { 2 } else { 3 }
    $width = [single][Math]::Max(1.2, $tile * 0.045)
    $step = [single][Math]::Max($tile * $(if ($small) { 0.11 } else { 0.075 }), $width + 1.1)
    $alphas = 255, 190, 120
    for ($i = 0; $i -lt $count; $i++) {
        $pen = New-Object Drawing.Pen (Get-Color '#FFFFFF' $alphas[$i]), $width
        $pen.StartCap = 'Round'
        $pen.EndCap = 'Round'
        $ar = [single]($r + $step * ($i + 1))
        $g.DrawArc($pen, $cx - $ar, $cy - $ar, 2 * $ar, 2 * $ar, -76, 62)
    }
    $g.Dispose()
    $bitmap
}

# One image of the .ico: a 32-bit bitmap with its transparency mask, or for the large sizes, PNG.
function Get-IconImage([Drawing.Bitmap]$bitmap) {
    $size = $bitmap.Width
    $stream = New-Object IO.MemoryStream
    if ($size -gt 48) {
        $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
        return , $stream.ToArray()
    }
    $locked = $bitmap.LockBits((New-Object Drawing.Rectangle 0, 0, $size, $size), 'ReadOnly', ([Drawing.Imaging.PixelFormat]::Format32bppArgb))
    $pixels = New-Object byte[] ($locked.Stride * $size)
    [Runtime.InteropServices.Marshal]::Copy($locked.Scan0, $pixels, 0, $pixels.Length)
    $stride = $locked.Stride
    $bitmap.UnlockBits($locked)
    $maskStride = [int][Math]::Floor(($size + 31) / 32) * 4
    $mask = New-Object byte[] ($maskStride * $size)
    $writer = New-Object IO.BinaryWriter $stream
    foreach ($value in 40, $size, (2 * $size)) { $writer.Write([int]$value) }
    $writer.Write([int16]1)
    $writer.Write([int16]32)
    foreach ($value in 0, ($size * $size * 4 + $mask.Length), 0, 0, 0, 0) { $writer.Write([int]$value) }
    for ($y = $size - 1; $y -ge 0; $y--) {
        $writer.Write($pixels, $y * $stride, $size * 4)
        $row = ($size - 1 - $y) * $maskStride
        for ($x = 0; $x -lt $size; $x++) {
            if ($pixels[$y * $stride + $x * 4 + 3] -eq 0) { $mask[$row + [Math]::Floor($x / 8)] = $mask[$row + [Math]::Floor($x / 8)] -bor (0x80 -shr ($x % 8)) }
        }
    }
    $writer.Write($mask)
    $writer.Flush()
    , $stream.ToArray()
}

function Write-Icon([string]$path, [object[]]$bitmaps) {
    $images = @($bitmaps | ForEach-Object { , (Get-IconImage $_) })
    $stream = New-Object IO.MemoryStream
    $writer = New-Object IO.BinaryWriter $stream
    $writer.Write([int16]0)
    $writer.Write([int16]1)
    $writer.Write([int16]$bitmaps.Count)
    $offset = 6 + 16 * $bitmaps.Count
    for ($i = 0; $i -lt $bitmaps.Count; $i++) {
        $side = if ($bitmaps[$i].Width -ge 256) { 0 } else { $bitmaps[$i].Width }
        $writer.Write([byte]$side)
        $writer.Write([byte]$side)
        $writer.Write([int16]0)
        $writer.Write([int16]1)
        $writer.Write([int16]32)
        $writer.Write([int]$images[$i].Length)
        $writer.Write([int]$offset)
        $offset += $images[$i].Length
    }
    foreach ($image in $images) { $writer.Write($image) }
    $writer.Flush()
    [IO.File]::WriteAllBytes($path, $stream.ToArray())
}

$bitmaps = @($sizes | ForEach-Object { New-IconBitmap $_ })
$assets = Join-Path $root 'src\HapticsShowcase\Assets'
New-Item -ItemType Directory -Force $assets | Out-Null
$path = Join-Path $assets 'AppIcon.ico'
Write-Icon $path $bitmaps
Write-Host ("{0} ({1:N0} bytes, {2} sizes)" -f $path, (Get-Item $path).Length, $sizes.Count)

if ($Preview) {
    $shown = 16, 24, 32, 48, 64, 96, 256
    $zoomed = 16, 20, 24, 32, 48
    $rowHeight = 280
    $sheet = New-Object Drawing.Bitmap 1640, ($rowHeight * 2)
    $g = [Drawing.Graphics]::FromImage($sheet)
    $g.InterpolationMode = 'NearestNeighbor'
    $g.PixelOffsetMode = 'Half'
    $top = 0
    foreach ($background in '#202020', '#F3F3F3') {
        $g.FillRectangle((New-Object Drawing.SolidBrush (Get-Color $background)), 0, $top, $sheet.Width, $rowHeight)
        $x = 12
        foreach ($size in $shown) {
            $g.DrawImage($bitmaps[[Array]::IndexOf($sizes, $size)], $x, $top + 12, $size, $size)
            $x += $size + 12
        }
        foreach ($size in $zoomed) {
            $g.DrawImage($bitmaps[[Array]::IndexOf($sizes, $size)], $x, $top + 12, $size * 4, $size * 4)
            $x += $size * 4 + 12
        }
        $top += $rowHeight
    }
    $g.Dispose()
    $sheet.Save($Preview, [Drawing.Imaging.ImageFormat]::Png)
    Write-Host "Preview: $Preview"
}
