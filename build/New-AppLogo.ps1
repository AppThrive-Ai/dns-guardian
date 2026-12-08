<#
.SYNOPSIS
    Draws the DNS Guardian logo and writes the app icon and the package logos to the app's
    Assets folder.

.DESCRIPTION
    The logo is the state mark's closed lock with the letters DNS (docs/ux-brief.md,
    section 3), in the DNS Guardian brand color rather than a state color, so the app icon
    is visibly the same family as the tray icons without claiming a state.

    The body is the brand color with a slight light-to-dark fall from top to bottom, the
    letters are white, and the shackle is a lighter tint so the lock keeps its outline on
    a dark taskbar. The light-theme taskbar image uses the body color for the shackle
    instead, because the tint is too faint on a light taskbar. The letters appear from
    32 pixels up, as on the state mark.

    A 512-pixel PNG of the logo is written to the artwork folder, which is not part of the
    app package; the app icon itself stops at 256 pixels, the largest the .ico format holds.

    Every package logo keeps its file name and size, so the manifest and the project file
    need no change. The images are written with transparent backgrounds, as the manifest's
    BackgroundColor="transparent" expects.

    The generated files are committed. Run this script only to change how they look.

.PARAMETER PreviewPath
    Also writes one PNG that shows the logo at every icon size and every package image on
    a light and on a dark background.
#>
[CmdletBinding()]
param(
    [string] $PreviewPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Loads the lock geometry, the letters, the bitmap helpers and the icon writer. Dot-sourced,
# that script writes nothing, but its parameter block resets $PreviewPath in this scope, so
# the value is kept under another name first.
$logoPreviewPath = $PreviewPath
. (Join-Path $PSScriptRoot 'New-StateIcons.ps1')

# Teal body, light teal shackle (the owner's choice, 2026-12-07). The body keeps at least
# 3:1 against a light (#F3F3F3) and a dark (#202020) taskbar; the light shackle does only
# on dark, which is why the light-taskbar image uses the body color for it.
$brandTopColor = [System.Drawing.ColorTranslator]::FromHtml('#0F9194')
$brandBottomColor = [System.Drawing.ColorTranslator]::FromHtml('#0B7880')
$shackleTintColor = [System.Drawing.ColorTranslator]::FromHtml('#5FD3CF')
$lettersColor = [System.Drawing.Color]::White

function New-LogoBitmap {
    # The lock alone, filling a square image the way the state mark does.
    param([int] $Size, [System.Drawing.Color] $ShackleColor)

    $geometry = Get-LockGeometry -Size $Size
    $bitmap = New-TransparentBitmap -Size $Size
    $graphics = New-SmoothGraphics -Bitmap $bitmap

    $shackleLeft = $geometry.ShackleCenterX - $geometry.ShackleRadius
    $shackleRight = $geometry.ShackleCenterX + $geometry.ShackleRadius
    $legBottom = $geometry.BodyTop + 1

    $shacklePath = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $shacklePath.AddLine([single]$shackleLeft, [single]$legBottom, [single]$shackleLeft, [single]$geometry.ShackleArcCenterY)
    $shacklePath.AddArc(
        [single]$shackleLeft,
        [single]($geometry.ShackleArcCenterY - $geometry.ShackleRadius),
        [single](2 * $geometry.ShackleRadius),
        [single](2 * $geometry.ShackleRadius),
        180,
        180)
    $shacklePath.AddLine([single]$shackleRight, [single]$geometry.ShackleArcCenterY, [single]$shackleRight, [single]$legBottom)

    $shacklePen = [System.Drawing.Pen]::new($ShackleColor, $geometry.StrokeWidth)
    $shacklePen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $graphics.DrawPath($shacklePen, $shacklePath)
    $shacklePen.Dispose()
    $shacklePath.Dispose()

    $bodyBounds = [System.Drawing.RectangleF]::new($geometry.BodyLeft, $geometry.BodyTop, $geometry.BodyWidth, $geometry.BodyHeight)
    $bodyPath = New-RoundedRectanglePath -Left $geometry.BodyLeft -Top $geometry.BodyTop -Width $geometry.BodyWidth -Height $geometry.BodyHeight -CornerRadius $geometry.BodyCornerRadius
    $bodyBrush = [System.Drawing.Drawing2D.LinearGradientBrush]::new($bodyBounds, $brandTopColor, $brandBottomColor, [System.Drawing.Drawing2D.LinearGradientMode]::Vertical)
    $graphics.FillPath($bodyBrush, $bodyPath)
    $bodyBrush.Dispose()
    $bodyPath.Dispose()
    $graphics.Dispose()

    if ($Size -ge $smallestSizeWithLetters) {
        $lettersPath = New-LettersPath -Geometry $geometry
        Add-PathToBitmap -Bitmap $bitmap -Path $lettersPath -Color $lettersColor
        $lettersPath.Dispose()
    }

    return $bitmap
}

function New-PackageImage {
    # A transparent image of the given size with the logo centred in it, the logo's side
    # being the given share of the image's height.
    param([int] $Width, [int] $Height, [double] $LogoShareOfHeight, [System.Drawing.Color] $ShackleColor)

    $logoSize = [int][Math]::Round($Height * $LogoShareOfHeight)
    $logo = New-LogoBitmap -Size $logoSize -ShackleColor $ShackleColor

    $image = [System.Drawing.Bitmap]::new($Width, $Height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($image)
    $graphics.Clear([System.Drawing.Color]::Transparent)
    $graphics.DrawImage($logo, [int](($Width - $logoSize) / 2), [int](($Height - $logoSize) / 2), $logoSize, $logoSize)
    $graphics.Dispose()
    $logo.Dispose()
    return $image
}

function Save-PackageImage {
    param([System.Drawing.Bitmap] $Image, [string] $FileName)

    $imagePath = Join-Path $assetsDirectory $FileName
    $Image.Save($imagePath, [System.Drawing.Imaging.ImageFormat]::Png)
    Write-Host "Wrote $imagePath"
}

# The app icon: window title bar, taskbar button, Start and Settings.
$appIconBitmaps = [System.Drawing.Bitmap[]]@(foreach ($iconSize in 16, 20, 24, 32, 40, 48, 64, 256) {
        New-LogoBitmap -Size $iconSize -ShackleColor $shackleTintColor
    })
Write-IconFile -FileName 'AppIcon.ico' -Bitmaps $appIconBitmaps

# Package logos, each at the size its file name already names. The two "unplated" taskbar
# images are drawn for a dark taskbar (tint) and a light one (body color).
$packageImages = [ordered]@{
    'Square44x44Logo.scale-200.png'                          = New-PackageImage -Width 88 -Height 88 -LogoShareOfHeight 1.0 -ShackleColor $shackleTintColor
    'Square44x44Logo.targetsize-24_altform-unplated.png'      = New-PackageImage -Width 24 -Height 24 -LogoShareOfHeight 1.0 -ShackleColor $shackleTintColor
    'Square44x44Logo.targetsize-48_altform-lightunplated.png' = New-PackageImage -Width 48 -Height 48 -LogoShareOfHeight 1.0 -ShackleColor $brandBottomColor
    'Square150x150Logo.scale-200.png'                        = New-PackageImage -Width 300 -Height 300 -LogoShareOfHeight 0.5 -ShackleColor $shackleTintColor
    'Wide310x150Logo.scale-200.png'                          = New-PackageImage -Width 620 -Height 300 -LogoShareOfHeight 0.5 -ShackleColor $shackleTintColor
    'SplashScreen.scale-200.png'                             = New-PackageImage -Width 1240 -Height 600 -LogoShareOfHeight 0.4 -ShackleColor $shackleTintColor
    'LockScreenLogo.scale-200.png'                           = New-PackageImage -Width 48 -Height 48 -LogoShareOfHeight 1.0 -ShackleColor $shackleTintColor
    'StoreLogo.png'                                          = New-PackageImage -Width 50 -Height 50 -LogoShareOfHeight 1.0 -ShackleColor $shackleTintColor
}
foreach ($fileName in $packageImages.Keys) {
    Save-PackageImage -Image $packageImages[$fileName] -FileName $fileName
}

$artworkLogo = New-LogoBitmap -Size $artworkSize -ShackleColor $shackleTintColor
$artworkLogoPath = Join-Path $artworkDirectory "Logo-$artworkSize.png"
[void][System.IO.Directory]::CreateDirectory($artworkDirectory)
$artworkLogo.Save($artworkLogoPath, [System.Drawing.Imaging.ImageFormat]::Png)
$artworkLogo.Dispose()
Write-Host "Wrote $artworkLogoPath"

if ($logoPreviewPath) {
    # Top: the icon sizes at real size, then 16 and 32 enlarged. Below: the package images
    # at half size. Left on a light background, right on a dark one.
    $panelWidth = 760
    $panelHeight = 560
    $backgroundColors = [System.Drawing.Color]::FromArgb(255, 243, 243, 243), [System.Drawing.Color]::FromArgb(255, 32, 32, 32)
    $preview = [System.Drawing.Bitmap]::new($panelWidth * 2, $panelHeight, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $previewGraphics = [System.Drawing.Graphics]::FromImage($preview)
    $previewGraphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
    $previewGraphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half

    for ($panelIndex = 0; $panelIndex -lt 2; $panelIndex++) {
        $panelLeft = $panelIndex * $panelWidth
        $panelBrush = [System.Drawing.SolidBrush]::new($backgroundColors[$panelIndex])
        $previewGraphics.FillRectangle($panelBrush, $panelLeft, 0, $panelWidth, $panelHeight)
        $panelBrush.Dispose()

        $left = $panelLeft + 20
        foreach ($bitmap in ($appIconBitmaps | Where-Object { $_.Width -le 64 })) {
            $previewGraphics.DrawImage($bitmap, $left, 20, $bitmap.Width, $bitmap.Height)
            $left += $bitmap.Width + 12
        }
        $taskbarImageName = if ($panelIndex -eq 0) { 'Square44x44Logo.targetsize-48_altform-lightunplated.png' } else { 'Square44x44Logo.targetsize-24_altform-unplated.png' }
        $taskbarImage = $packageImages[$taskbarImageName]
        $previewGraphics.DrawImage($taskbarImage, $left, 20, $taskbarImage.Width, $taskbarImage.Height)
        $left += 64
        $previewGraphics.DrawImage(($appIconBitmaps | Where-Object { $_.Width -eq 16 }), $left, 20, 128, 128)
        $previewGraphics.DrawImage(($appIconBitmaps | Where-Object { $_.Width -eq 32 }), $left + 144, 20, 128, 128)

        $previewGraphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $previewGraphics.DrawImage($packageImages['Square150x150Logo.scale-200.png'], $panelLeft + 20, 180, 150, 150)
        $previewGraphics.DrawImage($packageImages['Wide310x150Logo.scale-200.png'], $panelLeft + 190, 180, 310, 150)
        $previewGraphics.DrawImage($packageImages['SplashScreen.scale-200.png'], $panelLeft + 20, 350, 620, 300)
        $previewGraphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
    }

    $previewGraphics.Dispose()
    $preview.Save($logoPreviewPath, [System.Drawing.Imaging.ImageFormat]::Png)
    $preview.Dispose()
    Write-Host "Wrote $logoPreviewPath"
}

foreach ($bitmap in $appIconBitmaps) {
    $bitmap.Dispose()
}
foreach ($image in $packageImages.Values) {
    $image.Dispose()
}
