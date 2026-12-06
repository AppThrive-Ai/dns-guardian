<#
.SYNOPSIS
    Draws the four notification-area state icons and writes them to the app's Assets folder.

.DESCRIPTION
    The icons are plain and functional: a colored disc with a symbol. The symbol is white,
    except on the yellow disc, where white would be too faint and a dark symbol is used.

        StateSecured.ico      green disc, check mark
        StatePartlySecured.ico  yellow disc, dark hollow ring
        StateNotSecured.ico   red disc, exclamation mark
        StateNoInternet.ico   gray disc, horizontal bar

    Each state has its own symbol as well as its own color, so the state can be told apart
    without relying on color (PRD section 10). The tooltip always carries the state as text.

    The generated .ico files are committed. Run this script only to change how they look.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Drawing

$assetsDirectory = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\DnsGuardian.App\Assets'
$iconSizes = 16, 20, 24, 32, 48

function New-StateBitmap {
    param([int] $Size, [System.Drawing.Color] $DiscColor, [string] $Symbol, [System.Drawing.Color] $SymbolColor)

    $bitmap = [System.Drawing.Bitmap]::new($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.Clear([System.Drawing.Color]::Transparent)

    $discBrush = [System.Drawing.SolidBrush]::new($DiscColor)
    $graphics.FillEllipse($discBrush, 0.5, 0.5, $Size - 1, $Size - 1)

    $symbolPen = [System.Drawing.Pen]::new($SymbolColor, [Math]::Max(1.6, $Size / 8.0))
    $symbolPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $symbolPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $symbolPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round

    switch ($Symbol) {
        'Check' {
            $points = [System.Drawing.PointF[]]@(
                [System.Drawing.PointF]::new($Size * 0.27, $Size * 0.53),
                [System.Drawing.PointF]::new($Size * 0.44, $Size * 0.69),
                [System.Drawing.PointF]::new($Size * 0.74, $Size * 0.34))
            $graphics.DrawLines($symbolPen, $points)
        }
        'Exclamation' {
            $graphics.DrawLine($symbolPen, $Size * 0.5, $Size * 0.24, $Size * 0.5, $Size * 0.56)
            $dotSize = [Math]::Max(1.8, $Size / 7.0)
            $dotBrush = [System.Drawing.SolidBrush]::new($SymbolColor)
            $graphics.FillEllipse($dotBrush, ($Size * 0.5) - ($dotSize / 2), ($Size * 0.76) - ($dotSize / 2), $dotSize, $dotSize)
            $dotBrush.Dispose()
        }
        'Ring' {
            $ringInset = $Size * 0.3
            $graphics.DrawEllipse($symbolPen, $ringInset, $ringInset, $Size - (2 * $ringInset), $Size - (2 * $ringInset))
        }
        'Bar' {
            $graphics.DrawLine($symbolPen, $Size * 0.28, $Size * 0.5, $Size * 0.72, $Size * 0.5)
        }
    }

    $symbolPen.Dispose()
    $discBrush.Dispose()
    $graphics.Dispose()
    return $bitmap
}

function ConvertTo-IconImageBytes {
    # One icon image in the classic uncompressed form every version of Windows reads:
    # a bitmap header, 32-bit pixels stored bottom row first, then a one-bit mask.
    param([System.Drawing.Bitmap] $Bitmap)

    $size = $Bitmap.Width
    $stream = [System.IO.MemoryStream]::new()
    $writer = [System.IO.BinaryWriter]::new($stream)

    $writer.Write([int]40)              # header size
    $writer.Write([int]$size)           # width
    $writer.Write([int]($size * 2))     # height, doubled because the mask follows
    $writer.Write([int16]1)             # planes
    $writer.Write([int16]32)            # bits per pixel
    $writer.Write([int]0)               # no compression
    $writer.Write([int]0)
    $writer.Write([int]0)
    $writer.Write([int]0)
    $writer.Write([int]0)
    $writer.Write([int]0)

    for ($y = $size - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $size; $x++) {
            $pixel = $Bitmap.GetPixel($x, $y)
            $writer.Write([byte]$pixel.B)
            $writer.Write([byte]$pixel.G)
            $writer.Write([byte]$pixel.R)
            $writer.Write([byte]$pixel.A)
        }
    }

    # The mask is all zero: transparency comes from the alpha values above.
    $maskRowBytes = [int]([Math]::Ceiling($size / 32.0) * 4)
    $writer.Write([byte[]]::new($maskRowBytes * $size))

    $writer.Flush()
    return $stream.ToArray()
}

function Write-StateIcon {
    param(
        [string] $FileName,
        [System.Drawing.Color] $DiscColor,
        [string] $Symbol,
        [System.Drawing.Color] $SymbolColor = [System.Drawing.Color]::White)

    $images = foreach ($iconSize in $iconSizes) {
        $bitmap = New-StateBitmap -Size $iconSize -DiscColor $DiscColor -Symbol $Symbol -SymbolColor $SymbolColor
        [pscustomobject]@{ Size = $iconSize; Bytes = (ConvertTo-IconImageBytes -Bitmap $bitmap) }
        $bitmap.Dispose()
    }

    $stream = [System.IO.MemoryStream]::new()
    $writer = [System.IO.BinaryWriter]::new($stream)
    $writer.Write([int16]0)
    $writer.Write([int16]1)                 # type: icon
    $writer.Write([int16]$images.Count)

    $imageOffset = 6 + (16 * $images.Count)
    foreach ($image in $images) {
        $writer.Write([byte]$image.Size)
        $writer.Write([byte]$image.Size)
        $writer.Write([byte]0)
        $writer.Write([byte]0)
        $writer.Write([int16]1)
        $writer.Write([int16]32)
        $writer.Write([int]$image.Bytes.Length)
        $writer.Write([int]$imageOffset)
        $imageOffset += $image.Bytes.Length
    }

    foreach ($image in $images) {
        $writer.Write([byte[]]$image.Bytes)
    }

    $writer.Flush()
    $iconPath = Join-Path $assetsDirectory $FileName
    [System.IO.File]::WriteAllBytes($iconPath, $stream.ToArray())
    Write-Host "Wrote $iconPath"
}

Write-StateIcon -FileName 'StateSecured.ico' -DiscColor ([System.Drawing.Color]::FromArgb(255, 16, 124, 16)) -Symbol 'Check'
Write-StateIcon -FileName 'StatePartlySecured.ico' -DiscColor ([System.Drawing.Color]::FromArgb(255, 255, 185, 0)) -Symbol 'Ring' -SymbolColor ([System.Drawing.Color]::FromArgb(255, 32, 32, 32))
Write-StateIcon -FileName 'StateNotSecured.ico' -DiscColor ([System.Drawing.Color]::FromArgb(255, 196, 43, 28)) -Symbol 'Exclamation'
Write-StateIcon -FileName 'StateNoInternet.ico' -DiscColor ([System.Drawing.Color]::FromArgb(255, 110, 110, 110)) -Symbol 'Bar'
