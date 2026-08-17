<#
    Generates the MySystemCleaner app icon (Assets/app.ico) with a simple
    broom + sparkle design, rendered at multiple resolutions.
    Run: pwsh -File .\generate-icon.ps1
#>
Add-Type -AssemblyName System.Drawing

$ErrorActionPreference = "Stop"
$outDir = $PSScriptRoot
$icoPath = Join-Path $outDir "app.ico"

function New-StarPoints {
    param([float]$cx, [float]$cy, [float]$outerR, [float]$innerR, [int]$points = 4)
    $pts = New-Object System.Collections.Generic.List[System.Drawing.PointF]
    $step = [Math]::PI / $points
    for ($i = 0; $i -lt (2 * $points); $i++) {
        $r = if ($i % 2 -eq 0) { $outerR } else { $innerR }
        $angle = $i * $step - [Math]::PI / 2
        $x = $cx + [float]([Math]::Cos($angle) * $r)
        $y = $cy + [float]([Math]::Sin($angle) * $r)
        $pts.Add((New-Object System.Drawing.PointF($x, $y)))
    }
    return $pts.ToArray()
}

function New-RoundedRectPath {
    param([float]$x, [float]$y, [float]$w, [float]$h, [float]$radius)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $radius * 2
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-IconBitmap {
    param([int]$size)

    $bmp = New-Object System.Drawing.Bitmap($size, $size)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear([System.Drawing.Color]::Transparent)

    $margin = $size * 0.04
    $bgPath = New-RoundedRectPath -x $margin -y $margin -w ($size - 2 * $margin) -h ($size - 2 * $margin) -radius ($size * 0.22)
    $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF(0, 0)),
        (New-Object System.Drawing.PointF($size, $size)),
        [System.Drawing.Color]::FromArgb(255, 0, 180, 168),
        [System.Drawing.Color]::FromArgb(255, 0, 114, 198))
    $g.FillPath($bgBrush, $bgPath)

    # Broom handle
    $handlePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 233, 196, 106), ($size * 0.055))
    $handlePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $handlePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawLine($handlePen, ($size * 0.32), ($size * 0.30), ($size * 0.56), ($size * 0.62))

    # Broom bristles (fan of triangles)
    $bristleBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 255, 255, 255))
    $baseX = $size * 0.56
    $baseY = $size * 0.62
    $tipX = [double[]]@(($size * 0.40), ($size * 0.52), ($size * 0.64), ($size * 0.75))
    $tipY = [double[]]@(($size * 0.86), ($size * 0.90), ($size * 0.90), ($size * 0.85))
    for ($i = 0; $i -lt ($tipX.Count - 1); $i++) {
        $poly = @(
            (New-Object System.Drawing.PointF($baseX, $baseY)),
            (New-Object System.Drawing.PointF($tipX[$i], $tipY[$i])),
            (New-Object System.Drawing.PointF($tipX[$i + 1], $tipY[$i + 1]))
        )
        $g.FillPolygon($bristleBrush, $poly)
    }


    # Sparkles
    $sparkleBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(230, 255, 255, 255))
    $g.FillPolygon($sparkleBrush, (New-StarPoints -cx ($size * 0.72) -cy ($size * 0.27) -outerR ($size * 0.10) -innerR ($size * 0.045)))
    $g.FillPolygon($sparkleBrush, (New-StarPoints -cx ($size * 0.85) -cy ($size * 0.42) -outerR ($size * 0.055) -innerR ($size * 0.025)))

    $g.Dispose()
    return $bmp
}

$sizes = 16, 32, 48, 64, 128, 256
$pngStreams = New-Object System.Collections.Generic.List[System.IO.MemoryStream]

foreach ($s in $sizes) {
    $bmp = New-IconBitmap -size $s
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngStreams.Add($ms)
    $bmp.Dispose()
}

# Manually assemble a multi-resolution .ico (PNG-compressed frames, supported since Windows Vista).
$fs = New-Object System.IO.FileStream($icoPath, [System.IO.FileMode]::Create)
$bw = New-Object System.IO.BinaryWriter($fs)

$bw.Write([UInt16]0)          # reserved
$bw.Write([UInt16]1)          # type: icon
$bw.Write([UInt16]$sizes.Count)

$headerSize = 6 + (16 * $sizes.Count)
$offset = $headerSize
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $byteSize = $pngStreams[$i].Length
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]0)        # color palette
    $bw.Write([byte]0)        # reserved
    $bw.Write([UInt16]1)      # color planes
    $bw.Write([UInt16]32)     # bits per pixel
    $bw.Write([UInt32]$byteSize)
    $bw.Write([UInt32]$offset)
    $offset += $byteSize
}

foreach ($ms in $pngStreams) {
    $bytes = $ms.ToArray()
    $bw.Write($bytes)
    $ms.Dispose()
}

$bw.Flush()
$bw.Close()
$fs.Close()

Write-Host "Ikon opprettet: $icoPath"
