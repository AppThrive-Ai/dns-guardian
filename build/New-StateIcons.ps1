<#
.SYNOPSIS
    Draws the five notification-area state icons and writes them to the app's Assets folder.

.DESCRIPTION
    The state mark is a padlock (docs/ux-brief.md, section 3):

        StateSecured.ico        closed lock, solid body
        StatePartlySecured.ico  closed lock, solid body, in amber, with a "!" in a round badge
        StateNotSecured.ico     open lock, empty body
        StateNoInternet.ico     closed lock, solid body, in grey, with a cross in a round badge
        StateViaVpn.ico         no lock: a square tile with the letters DNS cut out of it

    DNS via VPN (owner, 2026-12-10, request 10) is not a verdict, so it has no lock shape
    and none of the four state colors: white on a dark taskbar and near-black on a light
    one. Its mark is the DNS square (owner, 2026-12-10): a full square tile with rounded
    corners and the letters DNS cut out, the same mark that ends a row of the strip on
    Home where the app cannot see. It replaced the "Virtual Network" icon of Microsoft's
    Fluent UI System Icons. The letters stay at every size, scaled. DNS via Rule uses the
    same files.

    Each state has its own shape as well as its own color, so the state can be told apart
    without relying on color (PRD section 10). The tooltip always carries the state as text.
    The badges follow Windows Security: "!" means it works but needs a look, a cross means
    it does not work. No Internet was first drawn as Wi-Fi arcs; the owner replaced them
    with a lock (2026-12-07), because a Wi-Fi symbol beside Windows' own network icon would
    confuse. The lock is closed, not open, so that losing the connection does not look
    like losing protection: the state means "not judged". It has the same solid shape as
    DNS Secured, so its cross badge is what tells it apart by shape. To people with
    red-green color blindness teal and grey look alike, so the badge must stay.

    From 32 pixels up the lock carries the letters DNS. Below that the letters would be an
    unreadable smudge, so the small sizes, which are the ones the notification area uses at
    100% and 125% scaling, are the lock alone.

    There are two sets, because one set of mid tones looked muted on a dark taskbar
    (owner's decision, 2026-12-07):

        State<Name>.ico                bright colors, for a dark taskbar
        State<Name>OnLightTaskbar.ico  darker colors, for a light taskbar

    Each color keeps a contrast of at least 4.5:1 against its own taskbar (#202020 or
    #F3F3F3). The app has to choose the set by the taskbar's theme; until it does, it
    shows the dark-taskbar set everywhere.

    DNS Secured is the brand teal (#0F9194, the logo's color), not green: the owner's
    decision of 2026-12-07. To people with red-green color blindness teal looks close to
    grey, the No Internet color, which is one more reason the shapes differ.

    Each state has its own color (owner's decisions, 2026-12-07): teal for DNS Secured,
    with any provider; amber for DNS Partly Secured; orange, not red, for DNS Not Secured,
    because it is the ordinary state of a home network; grey for No Internet. Red is kept
    for real errors. Teal is used for no other state.

    Each mark fills its square to within one pixel on every side (owner's decision,
    2026-12-07), so that it does not look small beside other notification-area icons.

    Each .ico holds 16, 20, 24, 32, 48, 64 and 256 pixels; 256 is the largest image the
    .ico format can hold. A 512-pixel PNG of each mark is written to the artwork folder,
    for the Store listing, documentation and anywhere else a large image is needed. The
    artwork folder is not part of the app package.

    More PNGs of each mark go to the Assets folder, for the app itself:

        State<Name>Mark.png          the mark in white, 384 pixels, shown at 96 on Home: with
                                     letters, a badge on the shackle's shoulder. The window
                                     shows it with a BitmapIcon, which uses only the image's
                                     transparency and paints it in the state's brush, so the
                                     color follows the light, dark and contrast themes.
        State<Name>LineIcon.png      the same in white, 96 pixels, shown at 24 on the line
                                     from "This PC" to the provider: no letters, a badge
                                     lower right. Not written for DNS Not Secured, whose
                                     line icon is the eye glyph of Segoe Fluent Icons.
        State<Name>Notification.png  the mark in color, 256 pixels, shown as the image of a
                                     notification; Windows scales it down. One per taskbar
                                     set, so the image can match the theme it is shown in.

    The generated .ico and .png files are committed. Run this script only to change how
    they look.

.PARAMETER PreviewPath
    Also writes one PNG that shows every icon at every size on a light and on a dark
    taskbar color, with the 16-pixel and 32-pixel images enlarged. For judging a change by
    eye before the icons are committed.
#>
[CmdletBinding()]
param(
    [string] $PreviewPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Drawing

$assetsDirectory = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\DnsGuardian.App\Assets'
$artworkDirectory = Join-Path (Split-Path $PSScriptRoot -Parent) 'artwork'
$iconSizes = 16, 20, 24, 32, 48, 64, 256
$artworkSize = 512
# Four times the size each is shown at, so that it stays sharp up to a 400% display.
$windowMarkSize = 384
$windowMarkLogicalSize = 96
$lineIconSize = 96
$lineIconLogicalSize = 24
$notificationImageSize = 256

function Write-NotificationImage {
    param([pscustomobject] $StateIcon)

    $stateName = [System.IO.Path]::GetFileNameWithoutExtension($StateIcon.FileName)
    $bitmap = New-StateBitmap -Size $notificationImageSize -StateIcon $StateIcon
    $path = Join-Path $assetsDirectory "${stateName}Notification.png"
    $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    Write-Host "Wrote $path"
}

function Write-WindowImages {
    # Only the transparency of these images is used: the window paints them in a brush.
    param([pscustomobject] $StateIcon)

    $stateName = [System.IO.Path]::GetFileNameWithoutExtension($StateIcon.FileName)
    $whiteStateIcon = $StateIcon.PSObject.Copy()
    $whiteStateIcon.Color = [System.Drawing.Color]::White

    $markBitmap = New-StateBitmap -Size $windowMarkSize -StateIcon $whiteStateIcon -LogicalSize $windowMarkLogicalSize
    $markPath = Join-Path $assetsDirectory "${stateName}Mark.png"
    $markBitmap.Save($markPath, [System.Drawing.Imaging.ImageFormat]::Png)
    $markBitmap.Dispose()
    Write-Host "Wrote $markPath"

    # The plate's small form goes with DNS via VPN in a list, as the locks' do.
    if ($stateName -ne 'StateNotSecured') {
        $lineIconBitmap = New-StateBitmap -Size $lineIconSize -StateIcon $whiteStateIcon -LogicalSize $lineIconLogicalSize
        $lineIconPath = Join-Path $assetsDirectory "${stateName}LineIcon.png"
        $lineIconBitmap.Save($lineIconPath, [System.Drawing.Imaging.ImageFormat]::Png)
        $lineIconBitmap.Dispose()
        Write-Host "Wrote $lineIconPath"
    }
}
$smallestSizeWithLetters = 32

function New-StateIconList {
    # The four state icons in one set of colors.
    param([hashtable] $Colors, [string] $FileNameSuffix)

    $teal = [System.Drawing.ColorTranslator]::FromHtml($Colors.Teal)
    $amber = [System.Drawing.ColorTranslator]::FromHtml($Colors.Amber)
    $orange = [System.Drawing.ColorTranslator]::FromHtml($Colors.Orange)
    $grey = [System.Drawing.ColorTranslator]::FromHtml($Colors.Grey)

    return @(
        [pscustomobject]@{ FileName = "StateSecured$FileNameSuffix.ico"; Color = $teal; Body = 'Solid'; IsShackleOpen = $false; Badge = $null }
        [pscustomobject]@{ FileName = "StatePartlySecured$FileNameSuffix.ico"; Color = $amber; Body = 'Solid'; IsShackleOpen = $false; Badge = 'Exclamation' }
        [pscustomobject]@{ FileName = "StateNotSecured$FileNameSuffix.ico"; Color = $orange; Body = 'Empty'; IsShackleOpen = $true; Badge = $null }
        [pscustomobject]@{ FileName = "StateNoInternet$FileNameSuffix.ico"; Color = $grey; Body = 'Solid'; IsShackleOpen = $false; Badge = 'Cross' }
        [pscustomobject]@{ FileName = "StateViaVpn$FileNameSuffix.ico"; Color = [System.Drawing.ColorTranslator]::FromHtml($Colors.Neutral); Body = 'DnsSquare'; IsShackleOpen = $false; Badge = $null }
    )
}

# For a dark taskbar: bright. The owner chose these three colors on a real taskbar.
$stateIcons = New-StateIconList -FileNameSuffix '' -Colors @{ Teal = '#00CCCC'; Amber = '#FFC107'; Orange = '#D77757'; Grey = '#C8C8C8'; Neutral = '#FFFFFF' }
# For a light taskbar: the same hues, darkened until they show on a light ground.
$stateIconsOnLightTaskbar = New-StateIconList -FileNameSuffix 'OnLightTaskbar' -Colors @{ Teal = '#0B7880'; Amber = '#9D5D00'; Orange = '#A8452F'; Grey = '#5C5C5C'; Neutral = '#1B1B1B' }

function New-TransparentBitmap {
    param([int] $Size)

    $bitmap = [System.Drawing.Bitmap]::new($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.Clear([System.Drawing.Color]::Transparent)
    $graphics.Dispose()
    return $bitmap
}

function New-SmoothGraphics {
    param([System.Drawing.Bitmap] $Bitmap)

    $graphics = [System.Drawing.Graphics]::FromImage($Bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    # With this mode a whole-number coordinate is the edge between two pixels. A rectangle
    # from 2 to 14 then fills pixels 2 to 13 exactly, with no blurred edge. At 16 pixels
    # that is the difference between a crisp icon and a smudged one.
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
    return $graphics
}

function Remove-PathFromBitmap {
    # Makes the bitmap transparent where the path is, keeping smooth edges. GDI+ cannot
    # erase with anti-aliasing, so the path is drawn into a separate mask and each pixel's
    # opacity is reduced by the mask's.
    param(
        [System.Drawing.Bitmap] $Bitmap,
        [System.Drawing.Drawing2D.GraphicsPath] $Path,
        [System.Drawing.RectangleF] $OnlyInside = [System.Drawing.RectangleF]::Empty)

    $size = $Bitmap.Width
    $mask = New-TransparentBitmap -Size $size
    $maskGraphics = New-SmoothGraphics -Bitmap $mask
    if (-not $OnlyInside.IsEmpty) {
        $maskGraphics.SetClip($OnlyInside)
    }
    $maskGraphics.FillPath([System.Drawing.Brushes]::Black, $Path)
    $maskGraphics.Dispose()

    for ($y = 0; $y -lt $size; $y++) {
        for ($x = 0; $x -lt $size; $x++) {
            $maskAlpha = $mask.GetPixel($x, $y).A
            if ($maskAlpha -eq 0) {
                continue
            }
            $pixel = $Bitmap.GetPixel($x, $y)
            $remainingAlpha = [int][Math]::Round($pixel.A * (255 - $maskAlpha) / 255.0)
            $Bitmap.SetPixel($x, $y, [System.Drawing.Color]::FromArgb($remainingAlpha, $pixel.R, $pixel.G, $pixel.B))
        }
    }

    $mask.Dispose()
}

function Add-PathToBitmap {
    param(
        [System.Drawing.Bitmap] $Bitmap,
        [System.Drawing.Drawing2D.GraphicsPath] $Path,
        [System.Drawing.Color] $Color,
        [System.Drawing.RectangleF] $OnlyInside = [System.Drawing.RectangleF]::Empty)

    $graphics = New-SmoothGraphics -Bitmap $Bitmap
    if (-not $OnlyInside.IsEmpty) {
        $graphics.SetClip($OnlyInside)
    }
    $brush = [System.Drawing.SolidBrush]::new($Color)
    $graphics.FillPath($brush, $Path)
    $brush.Dispose()
    $graphics.Dispose()
}

function New-RoundedRectanglePath {
    param([single] $Left, [single] $Top, [single] $Width, [single] $Height, [single] $CornerRadius)

    $diameter = 2 * $CornerRadius
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc($Left, $Top, $diameter, $diameter, 180, 90)
    $path.AddArc($Left + $Width - $diameter, $Top, $diameter, $diameter, 270, 90)
    $path.AddArc($Left + $Width - $diameter, $Top + $Height - $diameter, $diameter, $diameter, 0, 90)
    $path.AddArc($Left, $Top + $Height - $diameter, $diameter, $diameter, 90, 90)
    $path.CloseFigure()
    return $path
}

function Get-LockGeometry {
    # Every measure is a whole number of pixels (or a half, for a centre line), so that the
    # small sizes land on the pixel grid. The lock fills the square to within one pixel:
    # one pixel is left free on the left, on the right and below. At 16 pixels: a body 14
    # wide and 8 high, under a shackle 10 wide drawn with a 2-pixel line.
    param([int] $Size)

    $padding = 1
    $strokeWidth = [int][Math]::Max(2, [Math]::Floor($Size / 8.0))
    $bodyTop = [int][Math]::Round($Size * 0.44)
    $shackleOuterWidth = 2 * [int][Math]::Round($Size * 0.3)
    $shackleRadius = ($shackleOuterWidth - $strokeWidth) / 2.0

    # One pixel is left free above the shackle too, unless the open shackle would then end
    # too close to the body to read as open. In that case, at 16 pixels, the shackle goes
    # up to the edge.
    $smallestOpenGap = [Math]::Max(2.0, [Math]::Round($Size / 10.0))
    $shackleArcCenterY = [Math]::Min($padding + ($strokeWidth / 2.0) + $shackleRadius, $bodyTop - $smallestOpenGap)

    return [pscustomobject]@{
        Size              = $Size
        StrokeWidth       = $strokeWidth
        BorderWidth       = [int][Math]::Max(2, [Math]::Floor($Size / 10.0))
        BodyLeft          = $padding
        BodyTop           = $bodyTop
        BodyWidth         = $Size - (2 * $padding)
        BodyHeight        = $Size - $padding - $bodyTop
        BodyCornerRadius  = [Math]::Max(1.0, $Size * 0.07)
        ShackleCenterX    = $Size / 2.0
        ShackleArcCenterY = $shackleArcCenterY
        ShackleRadius     = $shackleRadius
    }
}

function New-LettersPath {
    # The letters DNS as an outline, sized to fit inside the lock body with room around
    # them. Drawn as a path, not as text, so they can be cut out of the solid body.
    param([pscustomobject] $Geometry)

    $padding = [Math]::Max(1.0, $Geometry.Size / 32.0)
    $boxLeft = $Geometry.BodyLeft + $Geometry.BorderWidth + $padding
    $boxTop = $Geometry.BodyTop + $Geometry.BorderWidth + $padding
    $boxWidth = $Geometry.BodyWidth - (2 * ($Geometry.BorderWidth + $padding))
    $boxHeight = $Geometry.BodyHeight - (2 * ($Geometry.BorderWidth + $padding))

    $fontFamily = [System.Drawing.FontFamily]::new('Segoe UI')
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddString(
        'DNS',
        $fontFamily,
        [int][System.Drawing.FontStyle]::Bold,
        [single]100,
        [System.Drawing.PointF]::new(0, 0),
        [System.Drawing.StringFormat]::GenericTypographic)
    $fontFamily.Dispose()

    $lettersBounds = $path.GetBounds()
    $scale = [Math]::Min($boxWidth / $lettersBounds.Width, $boxHeight / $lettersBounds.Height)
    $scaledWidth = $lettersBounds.Width * $scale
    $scaledHeight = $lettersBounds.Height * $scale

    # Matrix steps are applied last to first: move the letters to the origin, scale them,
    # then centre them in the box.
    $matrix = [System.Drawing.Drawing2D.Matrix]::new()
    $matrix.Translate([single]($boxLeft + (($boxWidth - $scaledWidth) / 2)), [single]($boxTop + (($boxHeight - $scaledHeight) / 2)))
    $matrix.Scale([single]$scale, [single]$scale)
    $matrix.Translate([single](-$lettersBounds.X), [single](-$lettersBounds.Y))
    $path.Transform($matrix)
    $matrix.Dispose()
    return $path
}

function New-LockBitmap {
    # LogicalSize is the size the mark is shown at, in the units a person sees. It decides
    # whether the lock carries letters and where a badge sits. It differs from Size, the
    # pixel size of the image, when the image is drawn larger for sharp display scales:
    # a 24-unit icon on a 200% display is 48 pixels and must still have no letters.
    param([int] $Size, [System.Drawing.Color] $Color, [string] $Body, [bool] $IsShackleOpen, [string] $Badge, [int] $LogicalSize = $Size)

    $geometry = Get-LockGeometry -Size $Size
    $bitmap = New-TransparentBitmap -Size $Size
    $graphics = New-SmoothGraphics -Bitmap $bitmap

    # The shackle. Closed, both legs run into the body. Open, it has no right leg and its
    # arc stops well before coming level on the right, so the free end hangs high above the
    # body. A half circle that merely stopped short of the body did not look open enough at
    # 16 and 20 pixels (owner, 2026-12-07).
    $shackleLeft = $geometry.ShackleCenterX - $geometry.ShackleRadius
    $shackleRight = $geometry.ShackleCenterX + $geometry.ShackleRadius
    $legBottom = $geometry.BodyTop + 1
    $arcSweepDegrees = if ($IsShackleOpen) { 135 } else { 180 }

    $shacklePath = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $shacklePath.AddLine([single]$shackleLeft, [single]$legBottom, [single]$shackleLeft, [single]$geometry.ShackleArcCenterY)
    $shacklePath.AddArc(
        [single]$shackleLeft,
        [single]($geometry.ShackleArcCenterY - $geometry.ShackleRadius),
        [single](2 * $geometry.ShackleRadius),
        [single](2 * $geometry.ShackleRadius),
        180,
        $arcSweepDegrees)
    if (-not $IsShackleOpen) {
        $shacklePath.AddLine([single]$shackleRight, [single]$geometry.ShackleArcCenterY, [single]$shackleRight, [single]$legBottom)
    }

    $shacklePen = [System.Drawing.Pen]::new($Color, $geometry.StrokeWidth)
    $shacklePen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $graphics.DrawPath($shacklePen, $shacklePath)
    $shacklePen.Dispose()
    $shacklePath.Dispose()

    $bodyPath = New-RoundedRectanglePath -Left $geometry.BodyLeft -Top $geometry.BodyTop -Width $geometry.BodyWidth -Height $geometry.BodyHeight -CornerRadius $geometry.BodyCornerRadius
    $bodyBrush = [System.Drawing.SolidBrush]::new($Color)
    $graphics.FillPath($bodyBrush, $bodyPath)
    $bodyBrush.Dispose()
    $bodyPath.Dispose()
    $graphics.Dispose()

    # An empty body is the solid body with its inside cut out, leaving a border.
    $insidePath = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $insidePath.AddRectangle([System.Drawing.RectangleF]::new(
            $geometry.BodyLeft + $geometry.BorderWidth,
            $geometry.BodyTop + $geometry.BorderWidth,
            $geometry.BodyWidth - (2 * $geometry.BorderWidth),
            $geometry.BodyHeight - (2 * $geometry.BorderWidth)))
    if ($Body -eq 'Empty') {
        Remove-PathFromBitmap -Bitmap $bitmap -Path $insidePath
    }
    $insidePath.Dispose()

    if ($LogicalSize -ge $smallestSizeWithLetters) {
        # On a solid body the letters are cut out; on an empty one they are drawn in the
        # state color.
        $lettersPath = New-LettersPath -Geometry $geometry
        if ($Body -eq 'Empty') {
            Add-PathToBitmap -Bitmap $bitmap -Path $lettersPath -Color $Color
        }
        else {
            Remove-PathFromBitmap -Bitmap $bitmap -Path $lettersPath
        }
        $lettersPath.Dispose()
    }

    if ($Badge) {
        # Lower right, the badge would cover the letters, so where there are letters it sits
        # on the shackle's shoulder. Without letters, lower right keeps the shackle whole,
        # which matters more at 16 pixels.
        $badgeCorner = if ($LogicalSize -ge $smallestSizeWithLetters) { 'TopRight' } else { 'BottomRight' }
        Add-BadgeToBitmap -Bitmap $bitmap -Color $Color -Symbol $Badge -Corner $badgeCorner
    }

    return $bitmap
}

function Add-BadgeToBitmap {
    # A round badge in a corner, as Windows Security puts a check, "!" or cross on its
    # shield. A clear ring keeps it apart from the symbol beneath it, and its sign is cut
    # out, so the taskbar shows through on any theme. Its radius is a whole number of
    # pixels so its edge stays sharp.
    param([System.Drawing.Bitmap] $Bitmap, [System.Drawing.Color] $Color, [string] $Symbol, [string] $Corner = 'BottomRight')

    $size = $Bitmap.Width
    $badgeRadius = [int][Math]::Round($size * 0.26)
    $badgeCenterX = $size - $badgeRadius
    $badgeCenterY = if ($Corner -eq 'TopRight') { $badgeRadius } else { $size - $badgeRadius }
    $clearRingWidth = [Math]::Max(1.0, $size / 16.0)

    $clearDiscRadius = $badgeRadius + $clearRingWidth
    $clearDiscPath = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $clearDiscPath.AddEllipse([single]($badgeCenterX - $clearDiscRadius), [single]($badgeCenterY - $clearDiscRadius), [single](2 * $clearDiscRadius), [single](2 * $clearDiscRadius))
    Remove-PathFromBitmap -Bitmap $Bitmap -Path $clearDiscPath
    $clearDiscPath.Dispose()

    $badgePath = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $badgePath.AddEllipse([single]($badgeCenterX - $badgeRadius), [single]($badgeCenterY - $badgeRadius), [single](2 * $badgeRadius), [single](2 * $badgeRadius))
    Add-PathToBitmap -Bitmap $Bitmap -Path $badgePath -Color $Color
    $badgePath.Dispose()

    $signPen = [System.Drawing.Pen]::new([System.Drawing.Color]::Black, [single][Math]::Max(1.5, $size * 0.085))
    $signPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $signPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $signPath = [System.Drawing.Drawing2D.GraphicsPath]::new()

    switch ($Symbol) {
        'Cross' {
            $crossArmLength = $badgeRadius * 0.42
            foreach ($direction in 1, -1) {
                $crossLinePath = [System.Drawing.Drawing2D.GraphicsPath]::new()
                $crossLinePath.AddLine(
                    [single]($badgeCenterX - $crossArmLength),
                    [single]($badgeCenterY - ($direction * $crossArmLength)),
                    [single]($badgeCenterX + $crossArmLength),
                    [single]($badgeCenterY + ($direction * $crossArmLength)))
                $crossLinePath.Widen($signPen)
                $signPath.AddPath($crossLinePath, $false)
                $crossLinePath.Dispose()
            }
        }
        'Exclamation' {
            $barPath = [System.Drawing.Drawing2D.GraphicsPath]::new()
            $barPath.AddLine(
                [single]$badgeCenterX, [single]($badgeCenterY - ($badgeRadius * 0.52)),
                [single]$badgeCenterX, [single]($badgeCenterY + ($badgeRadius * 0.08)))
            $barPath.Widen($signPen)
            $signPath.AddPath($barPath, $false)
            $barPath.Dispose()

            $dotRadius = $signPen.Width * 0.55
            $dotCenterY = $badgeCenterY + ($badgeRadius * 0.5)
            $signPath.AddEllipse([single]($badgeCenterX - $dotRadius), [single]($dotCenterY - $dotRadius), [single](2 * $dotRadius), [single](2 * $dotRadius))
        }
    }

    # Winding fill, so where the two strokes of the cross overlap they stay cut out.
    $signPath.FillMode = [System.Drawing.Drawing2D.FillMode]::Winding
    Remove-PathFromBitmap -Bitmap $Bitmap -Path $signPath
    $signPath.Dispose()
    $signPen.Dispose()
}

function New-DnsSquareBitmap {
    # The mark of DNS via VPN and DNS via Rule (owner, 2026-12-10; it replaces the
    # Virtual Network symbol): a full square tile with rounded corners and the letters
    # DNS cut out of it, at their natural shape, filling the width with almost no
    # padding. No lock shape, because in these states the app has judged nothing. The
    # same mark ends a row of the strip on Home where the app cannot see.
    #
    # The letters stay at every size and are Segoe UI Bold, scaled to the tile's width.
    # Letters placed on the pixel grid by hand were drawn for 16 and 20 pixels and shown
    # to the owner beside the scaled ones; the owner found scaled better at both sizes.
    param([int] $Size, [System.Drawing.Color] $Color)

    $bitmap = New-TransparentBitmap -Size $Size
    $graphics = New-SmoothGraphics -Bitmap $bitmap
    $cornerRadius = [Math]::Max(2.0, [Math]::Round($Size * 0.14))
    $tilePath = New-RoundedRectanglePath -Left 0 -Top 0 -Width $Size -Height $Size -CornerRadius $cornerRadius
    $brush = [System.Drawing.SolidBrush]::new($Color)
    $graphics.FillPath($brush, $tilePath)
    $brush.Dispose()
    $tilePath.Dispose()
    $graphics.Dispose()

    # One sixteenth of the size is left free on each side: almost no padding.
    $padding = $Size / 16.0
    $fontFamily = [System.Drawing.FontFamily]::new('Segoe UI')
    $lettersPath = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $lettersPath.AddString(
        'DNS',
        $fontFamily,
        [int][System.Drawing.FontStyle]::Bold,
        [single]100,
        [System.Drawing.PointF]::new(0, 0),
        [System.Drawing.StringFormat]::GenericTypographic)
    $fontFamily.Dispose()

    # The same scale across and down, so the letters keep their natural shape.
    $lettersBounds = $lettersPath.GetBounds()
    $scale = ($Size - (2 * $padding)) / $lettersBounds.Width
    $scaledHeight = $lettersBounds.Height * $scale

    # Matrix steps are applied last to first: move the letters to the origin, scale
    # them, then centre them in the tile.
    $matrix = [System.Drawing.Drawing2D.Matrix]::new()
    $matrix.Translate([single]$padding, [single](($Size - $scaledHeight) / 2))
    $matrix.Scale([single]$scale, [single]$scale)
    $matrix.Translate([single](-$lettersBounds.X), [single](-$lettersBounds.Y))
    $lettersPath.Transform($matrix)
    $matrix.Dispose()

    Remove-PathFromBitmap -Bitmap $bitmap -Path $lettersPath
    $lettersPath.Dispose()
    return $bitmap
}

function New-StateBitmap {
    param([int] $Size, [pscustomobject] $StateIcon, [int] $LogicalSize = $Size)

    if ($StateIcon.Body -eq 'DnsSquare') {
        return New-DnsSquareBitmap -Size $Size -Color $StateIcon.Color
    }

    return New-LockBitmap -Size $Size -Color $StateIcon.Color -Body $StateIcon.Body -IsShackleOpen $StateIcon.IsShackleOpen -Badge $StateIcon.Badge -LogicalSize $LogicalSize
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

function Write-IconFile {
    param([string] $FileName, [System.Drawing.Bitmap[]] $Bitmaps)

    # A 256-pixel image is stored as PNG, which every Windows version since Vista reads,
    # and which keeps it a few kilobytes instead of a quarter of a megabyte.
    $images = @(foreach ($bitmap in $Bitmaps) {
            if ($bitmap.Width -ge 256) {
                $pngStream = [System.IO.MemoryStream]::new()
                $bitmap.Save($pngStream, [System.Drawing.Imaging.ImageFormat]::Png)
                [pscustomobject]@{ Size = $bitmap.Width; Bytes = $pngStream.ToArray() }
            }
            else {
                [pscustomobject]@{ Size = $bitmap.Width; Bytes = (ConvertTo-IconImageBytes -Bitmap $bitmap) }
            }
        })

    $stream = [System.IO.MemoryStream]::new()
    $writer = [System.IO.BinaryWriter]::new($stream)
    $writer.Write([int16]0)
    $writer.Write([int16]1)                 # type: icon
    $writer.Write([int16]$images.Count)

    $imageOffset = 6 + (16 * $images.Count)
    foreach ($image in $images) {
        # The directory stores the width and height in one byte each; 0 means 256.
        $directorySize = if ($image.Size -ge 256) { 0 } else { $image.Size }
        $writer.Write([byte]$directorySize)
        $writer.Write([byte]$directorySize)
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

function Write-PreviewImage {
    # One row per state: the light-taskbar set on a light panel and the dark-taskbar set on
    # a dark panel. Every size at its real pixel size, then the 16-pixel image eight times
    # enlarged and the 32-pixel image four times enlarged, without smoothing, so single
    # pixels can be judged.
    param([string] $Path, [object[]] $BitmapsPerState, [object[]] $BitmapsPerStateOnLightTaskbar)

    $panelWidth = 520
    $rowHeight = 152
    $panelHeight = 20 + ($rowHeight * $BitmapsPerState.Count)
    $taskbarColors = [System.Drawing.Color]::FromArgb(255, 243, 243, 243), [System.Drawing.Color]::FromArgb(255, 32, 32, 32)

    $preview = [System.Drawing.Bitmap]::new($panelWidth * $taskbarColors.Count, $panelHeight, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($preview)
    $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half

    for ($panelIndex = 0; $panelIndex -lt $taskbarColors.Count; $panelIndex++) {
        $panelLeft = $panelIndex * $panelWidth
        $panelBrush = [System.Drawing.SolidBrush]::new($taskbarColors[$panelIndex])
        $graphics.FillRectangle($panelBrush, $panelLeft, 0, $panelWidth, $panelHeight)
        $panelBrush.Dispose()

        for ($stateIndex = 0; $stateIndex -lt $BitmapsPerState.Count; $stateIndex++) {
            $bitmaps = if ($panelIndex -eq 0) { $BitmapsPerStateOnLightTaskbar[$stateIndex] } else { $BitmapsPerState[$stateIndex] }
            $rowTop = 20 + ($stateIndex * $rowHeight)
            $left = $panelLeft + 20

            foreach ($bitmap in ($bitmaps | Where-Object { $_.Width -le 48 })) {
                $graphics.DrawImage($bitmap, $left, $rowTop, $bitmap.Width, $bitmap.Height)
                $left += $bitmap.Width + 12
            }

            $smallestBitmap = $bitmaps | Where-Object { $_.Width -eq 16 }
            $graphics.DrawImage($smallestBitmap, $left, $rowTop, 128, 128)
            $left += 128 + 16

            $bitmapWithLetters = $bitmaps | Where-Object { $_.Width -eq 32 }
            $graphics.DrawImage($bitmapWithLetters, $left, $rowTop, 128, 128)
        }
    }

    $graphics.Dispose()
    $preview.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    $preview.Dispose()
    Write-Host "Wrote $Path"
}

# Dot-sourced (as New-AppLogo.ps1 does), the script only defines its drawing functions.
if ($MyInvocation.InvocationName -eq '.') {
    return
}

[void][System.IO.Directory]::CreateDirectory($artworkDirectory)

$bitmapsPerState = @(foreach ($stateIcon in $stateIcons) {
        $bitmaps = [System.Drawing.Bitmap[]]@(foreach ($iconSize in $iconSizes) {
                New-StateBitmap -Size $iconSize -StateIcon $stateIcon
            })
        Write-IconFile -FileName $stateIcon.FileName -Bitmaps $bitmaps

        $artworkBitmap = New-StateBitmap -Size $artworkSize -StateIcon $stateIcon
        $artworkPath = Join-Path $artworkDirectory ([System.IO.Path]::GetFileNameWithoutExtension($stateIcon.FileName) + "-$artworkSize.png")
        $artworkBitmap.Save($artworkPath, [System.Drawing.Imaging.ImageFormat]::Png)
        $artworkBitmap.Dispose()
        Write-Host "Wrote $artworkPath"
        Write-WindowImages -StateIcon $stateIcon
        Write-NotificationImage -StateIcon $stateIcon
        # The comma keeps each state's bitmaps together as one item of the outer list.
        , $bitmaps
    })

$bitmapsPerStateOnLightTaskbar = @(foreach ($stateIcon in $stateIconsOnLightTaskbar) {
        $bitmaps = [System.Drawing.Bitmap[]]@(foreach ($iconSize in $iconSizes) {
                New-StateBitmap -Size $iconSize -StateIcon $stateIcon
            })
        Write-IconFile -FileName $stateIcon.FileName -Bitmaps $bitmaps

        $artworkBitmap = New-StateBitmap -Size $artworkSize -StateIcon $stateIcon
        $artworkPath = Join-Path $artworkDirectory ([System.IO.Path]::GetFileNameWithoutExtension($stateIcon.FileName) + "-$artworkSize.png")
        $artworkBitmap.Save($artworkPath, [System.Drawing.Imaging.ImageFormat]::Png)
        $artworkBitmap.Dispose()
        Write-Host "Wrote $artworkPath"
        Write-NotificationImage -StateIcon $stateIcon
        , $bitmaps
    })

if ($PreviewPath) {
    Write-PreviewImage -Path $PreviewPath -BitmapsPerState $bitmapsPerState -BitmapsPerStateOnLightTaskbar $bitmapsPerStateOnLightTaskbar
}

foreach ($bitmaps in ($bitmapsPerState + $bitmapsPerStateOnLightTaskbar)) {
    foreach ($bitmap in $bitmaps) {
        $bitmap.Dispose()
    }
}
