# Generates the Windows icons under src/Liddddd/Assets. Needs only Windows PowerShell.
#   powershell -ExecutionPolicy Bypass -File scripts/generate-icons.ps1 [-Previews <folder>]
param([string]$Previews)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$windows = Split-Path $PSScriptRoot
$assets = Join-Path $windows 'src\Liddddd\Assets'
$master = Join-Path (Split-Path $windows) 'Artwork\liddddd-appicon.png'

# The first five are the usual scales. The others fit 175%, 225% and 250%, which would be blurry.
$traySizes = 16, 20, 24, 32, 48, 28, 36, 40 | Sort-Object
$appSizes = 16, 20, 24, 32, 40, 48, 64, 128, 256

function New-Canvas([int]$size) {
    $bitmap = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = 'AntiAlias'
    $graphics.PixelOffsetMode = 'HighQuality'
    $graphics.InterpolationMode = 'HighQualityBicubic'
    return $bitmap, $graphics
}

# The Mac menu bar icon (MenuBarIcon.swift): five dots on a pentagon that points down, outlined when
# off and filled when on. Windows tray icons have no margin of their own, so it is drawn larger, and
# the filled dots are as large as the outlined ones to stay visible at 16 px.
function New-TrayBitmap([int]$size, [bool]$on, [System.Drawing.Color]$color) {
    $bitmap, $graphics = New-Canvas $size
    $unit = $size / 16 * 1.05
    $circumradius = 5.4 * $unit
    $dotRadius = 1.45 * $unit
    $lineWidth = 1.0 * $unit
    $centerX = $size / 2
    # The pentagon reaches further down than up. This centers it.
    $centerY = $size / 2 - $circumradius * (1 - [Math]::Cos([Math]::PI / 5)) / 2
    $pen = New-Object System.Drawing.Pen $color, $lineWidth
    $brush = New-Object System.Drawing.SolidBrush $color
    foreach ($index in 0..4) {
        $angle = [Math]::PI / 2 + $index * 2 * [Math]::PI / 5
        $x = $centerX + [Math]::Cos($angle) * $circumradius
        $y = $centerY + [Math]::Sin($angle) * $circumradius
        if ($on) {
            $radius = $dotRadius + $lineWidth / 2
            $graphics.FillEllipse($brush, [single]($x - $radius), [single]($y - $radius), [single](2 * $radius), [single](2 * $radius))
        } else {
            $graphics.DrawEllipse($pen, [single]($x - $dotRadius), [single]($y - $dotRadius), [single](2 * $dotRadius), [single](2 * $dotRadius))
        }
    }
    $pen.Dispose(); $brush.Dispose(); $graphics.Dispose()
    return $bitmap
}

function New-AppBitmap([int]$size, [System.Drawing.Image]$source) {
    $bitmap, $graphics = New-Canvas $size
    # Without this the edges blend with the transparent outside.
    $attributes = New-Object System.Drawing.Imaging.ImageAttributes
    $attributes.SetWrapMode('TileFlipXY')
    $target = New-Object System.Drawing.Rectangle 0, 0, $size, $size
    $graphics.DrawImage($source, $target, 0, 0, $source.Width, $source.Height, 'Pixel', $attributes)
    $attributes.Dispose(); $graphics.Dispose()
    return $bitmap
}

# An .ico is a directory followed by its images. Windows accepts PNG images at every size.
function Save-Icon([string]$path, [System.Drawing.Bitmap[]]$bitmaps) {
    $images = @(foreach ($bitmap in $bitmaps) {
        $stream = New-Object System.IO.MemoryStream
        $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        , $stream.ToArray()
    })
    $file = New-Object System.IO.MemoryStream
    $writer = New-Object System.IO.BinaryWriter $file
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$images.Count)
    $offset = 6 + 16 * $images.Count
    for ($i = 0; $i -lt $images.Count; $i++) {
        $side = [byte]($bitmaps[$i].Width % 256)   # 0 means 256
        $writer.Write($side); $writer.Write($side)
        $writer.Write([uint16]0)                   # palette size, reserved
        $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([uint32]$images[$i].Length); $writer.Write([uint32]$offset)
        $offset += $images[$i].Length
    }
    foreach ($image in $images) { $writer.Write([byte[]]$image) }
    [System.IO.File]::WriteAllBytes($path, $file.ToArray())
    Write-Output "$path ($($file.Length) bytes)"
}

New-Item -ItemType Directory -Force $assets | Out-Null
$source = [System.Drawing.Image]::FromFile($master)
Save-Icon (Join-Path $assets 'app.ico') @($appSizes | ForEach-Object { New-AppBitmap $_ $source })

$white = [System.Drawing.Color]::White
$black = [System.Drawing.Color]::Black
$variants = @(
    @{ Name = 'tray-off-dark-taskbar'; On = $false; Color = $white; Taskbar = '#1c1c1c' },
    @{ Name = 'tray-on-dark-taskbar'; On = $true; Color = $white; Taskbar = '#1c1c1c' },
    @{ Name = 'tray-off-light-taskbar'; On = $false; Color = $black; Taskbar = '#eeeeee' },
    @{ Name = 'tray-on-light-taskbar'; On = $true; Color = $black; Taskbar = '#eeeeee' }
)
foreach ($variant in $variants) {
    Save-Icon (Join-Path $assets "$($variant.Name).ico") @($traySizes | ForEach-Object { New-TrayBitmap $_ $variant.On $variant.Color })
}

if ($Previews) {
    New-Item -ItemType Directory -Force $Previews | Out-Null
    foreach ($size in 256, 48, 16) {
        $bitmap = New-AppBitmap $size $source
        $bitmap.Save((Join-Path $Previews "app-$size.png"))
    }
    foreach ($variant in $variants) {
        # Every size at 8x with hard pixels, then all sizes at 1x along the bottom.
        $scale = 8; $gap = 24
        $width = ($traySizes | ForEach-Object { $_ * $scale + $gap } | Measure-Object -Sum).Sum + $gap
        $height = 48 * $scale + 48 + 3 * $gap
        $sheet = New-Object System.Drawing.Bitmap ([int]$width), ([int]$height)
        $graphics = [System.Drawing.Graphics]::FromImage($sheet)
        $graphics.Clear([System.Drawing.ColorTranslator]::FromHtml($variant.Taskbar))
        $graphics.InterpolationMode = 'NearestNeighbor'
        $graphics.PixelOffsetMode = 'Half'
        $x = $gap
        foreach ($size in $traySizes) {
            $bitmap = New-TrayBitmap $size $variant.On $variant.Color
            $graphics.DrawImage($bitmap, [int]$x, [int]$gap, [int]($size * $scale), [int]($size * $scale))
            $graphics.DrawImage($bitmap, [int]$x, [int](48 * $scale + 2 * $gap), [int]$size, [int]$size)
            $x += $size * $scale + $gap
        }
        $graphics.Dispose()
        $sheet.Save((Join-Path $Previews "$($variant.Name).png"))
    }
}
$source.Dispose()
