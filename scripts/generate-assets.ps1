# Generates crisp multi-resolution rightport.ico and logo-256.png from vector drawing commands
# matching assets/logo.svg (USB connector + verified checkmark + upward speed arrow).
param(
    [string]$OutDir = (Join-Path $PSScriptRoot '..\assets')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

function New-RoundedRectPath {
    param([float]$X, [float]$Y, [float]$W, [float]$H, [float]$R)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $R * 2
    if ($d -gt $W) { $d = $W }
    if ($d -gt $H) { $d = $H }
    $path.AddArc($X, $Y, $d, $d, 180, 90)
    $path.AddArc($X + $W - $d, $Y, $d, $d, 270, 90)
    $path.AddArc($X + $W - $d, $Y + $H - $d, $d, $d, 0, 90)
    $path.AddArc($X, $Y + $H - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function Render-LogoBitmap {
    param([int]$Size)
    $bmp = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = $Size / 256.0

    # Tile background
    $tilePath = New-RoundedRectPath (8 * $s) (8 * $s) (240 * $s) (240 * $s) (56 * $s)
    $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        [System.Drawing.PointF]::new(0, 0),
        [System.Drawing.PointF]::new($Size, $Size),
        [System.Drawing.Color]::FromArgb(255, 20, 30, 43),
        [System.Drawing.Color]::FromArgb(255, 11, 15, 20)
    )
    $g.FillPath($bgBrush, $tilePath)

    $rimBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        [System.Drawing.PointF]::new(0, 0),
        [System.Drawing.PointF]::new(0, $Size),
        [System.Drawing.Color]::FromArgb(255, 48, 66, 88),
        [System.Drawing.Color]::FromArgb(255, 22, 32, 44)
    )
    $rimPen = New-Object System.Drawing.Pen($rimBrush, [Math]::Max(1.0, 4 * $s))
    $g.DrawPath($rimPen, $tilePath)

    # USB plug top collar
    $collarPath = New-RoundedRectPath (86 * $s) (42 * $s) (84 * $s) (38 * $s) (8 * $s)
    $collarPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 148, 163, 184), [Math]::Max(1.2, 10 * $s))
    $g.DrawPath($collarPen, $collarPath)

    # Two contact pins
    $pin1Brush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 56, 189, 248))
    $pin2Brush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 32, 214, 160))
    $p1 = New-RoundedRectPath (106 * $s) (54 * $s) (12 * $s) (14 * $s) (2 * $s)
    $p2 = New-RoundedRectPath (138 * $s) (54 * $s) (12 * $s) (14 * $s) (2 * $s)
    $g.FillPath($pin1Brush, $p1)
    $g.FillPath($pin2Brush, $p2)

    # Cable stem
    $stemBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 42, 58, 78))
    $stemPath = New-RoundedRectPath (114 * $s) (196 * $s) (28 * $s) (26 * $s) (8 * $s)
    $g.FillPath($stemBrush, $stemPath)

    # Connector body
    $bodyPath = New-RoundedRectPath (64 * $s) (76 * $s) (128 * $s) (122 * $s) (28 * $s)
    $bodyBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 18, 25, 34))
    $g.FillPath($bodyBrush, $bodyPath)

    $accentBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        [System.Drawing.PointF]::new(64 * $s, 76 * $s),
        [System.Drawing.PointF]::new(192 * $s, 198 * $s),
        [System.Drawing.Color]::FromArgb(255, 32, 214, 160),
        [System.Drawing.Color]::FromArgb(255, 56, 189, 248)
    )
    $bodyPen = New-Object System.Drawing.Pen($accentBrush, [Math]::Max(1.4, 10 * $s))
    $g.DrawPath($bodyPen, $bodyPath)

    # Checkmark + speed arrow
    $checkPen = New-Object System.Drawing.Pen($accentBrush, [Math]::Max(1.8, 16 * $s))
    $checkPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $checkPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $checkPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $checkPts = [System.Drawing.PointF[]]@(
        [System.Drawing.PointF]::new(92 * $s, 142 * $s),
        [System.Drawing.PointF]::new(117 * $s, 166 * $s),
        [System.Drawing.PointF]::new(165 * $s, 112 * $s)
    )
    $g.DrawLines($checkPen, $checkPts)

    $arrowPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 32, 214, 160), [Math]::Max(1.4, 12 * $s))
    $arrowPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $arrowPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $arrowPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $arrowPts = [System.Drawing.PointF[]]@(
        [System.Drawing.PointF]::new(141 * $s, 112 * $s),
        [System.Drawing.PointF]::new(167 * $s, 110 * $s),
        [System.Drawing.PointF]::new(165 * $s, 136 * $s)
    )
    $g.DrawLines($arrowPen, $arrowPts)

    $g.Dispose()
    return $bmp
}

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$pngStreams = @()
foreach ($sz in $sizes) {
    $bmp = Render-LogoBitmap $sz
    if ($sz -eq 256) {
        $bmp.Save((Join-Path $OutDir 'logo-256.png'), [System.Drawing.Imaging.ImageFormat]::Png)
    }
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngStreams += ,$ms.ToArray()
    $ms.Dispose()
    $bmp.Dispose()
}

# Write multi-resolution PNG-encoded ICO
$icoPath = Join-Path $OutDir 'rightport.ico'
$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0)            # reserved
$bw.Write([uint16]1)            # type: icon
$bw.Write([uint16]$sizes.Count) # image count

$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $bytes = $pngStreams[$i]
    $dim = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
    $bw.Write($dim)                 # width
    $bw.Write($dim)                 # height
    $bw.Write([byte]0)              # color count
    $bw.Write([byte]0)              # reserved
    $bw.Write([uint16]1)            # planes
    $bw.Write([uint16]32)           # bit count
    $bw.Write([uint32]$bytes.Length)
    $bw.Write([uint32]$offset)
    $offset += $bytes.Length
}
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $bw.Write($pngStreams[$i])
}
$bw.Close()
$fs.Close()
Write-Host "Generated logo-256.png and rightport.ico in $OutDir"
