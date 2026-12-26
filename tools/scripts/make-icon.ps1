# Generates Assets\app.ico (multi-size PNG-in-ICO) without external tools.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-RoundedRectanglePath {
    param([single]$x, [single]$y, [single]$w, [single]$h, [single]$r)
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $d = $r * 2
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-IconPng {
    param([int]$size)
    $bmp = [System.Drawing.Bitmap]::new($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = [single]($size / 256.0)

    $bgPath = New-RoundedRectanglePath (8 * $s) (8 * $s) (240 * $s) (240 * $s) (58 * $s)
    $rect = [System.Drawing.RectangleF]::new(8 * $s, 8 * $s, 240 * $s, 240 * $s)
    $brush = [System.Drawing.Drawing2D.LinearGradientBrush]::new($rect, [System.Drawing.Color]::FromArgb(255, 37, 99, 235), [System.Drawing.Color]::FromArgb(255, 13, 190, 166), 55.0)
    $g.FillPath($brush, $bgPath)
    $brush.Dispose()

    # subtle top highlight
    $hlBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(28, 255, 255, 255))
    $g.FillEllipse($hlBrush, 22 * $s, -70 * $s, 300 * $s, 190 * $s)
    $hlBrush.Dispose()

    # equalizer bars (x center, height) in 256-space
    $bars = @(
        @(78, 92),
        @(116, 150),
        @(154, 116),
        @(192, 172)
    )
    $white = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(245, 255, 255, 255))
    foreach ($b in $bars) {
        $cx = [single]($b[0] * $s)
        $bh = [single]($b[1] * $s)
        $bw = [single](18 * $s)
        $by = [single](128 * $s - $bh / 2)
        $p = New-RoundedRectanglePath ($cx - $bw / 2) $by $bw $bh ($bw / 2)
        $g.FillPath($white, $p)
        $p.Dispose()
    }
    $white.Dispose()
    $g.Dispose()

    $ms = [System.IO.MemoryStream]::new()
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return $ms.ToArray()
}

$outDir = Join-Path $PSScriptRoot '..\..\src\AudioRoute.App\Assets'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$images = @()
foreach ($size in $sizes) { $images += ,@($size, (New-IconPng $size)) }

$outPath = Join-Path $outDir 'app.ico'
$fs = [System.IO.File]::Create($outPath)
$bw = [System.IO.BinaryWriter]::new($fs)
$bw.Write([uint16]0)             # reserved
$bw.Write([uint16]1)             # type: icon
$bw.Write([uint16]$images.Count) # count
$offset = 6 + 16 * $images.Count
foreach ($img in $images) {
    $size = [int]$img[0]
    $bytes = [byte[]]$img[1]
    $bw.Write([byte]($(if ($size -ge 256) { 0 } else { $size })))
    $bw.Write([byte]($(if ($size -ge 256) { 0 } else { $size })))
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$bytes.Length)
    $bw.Write([uint32]$offset)
    $offset += $bytes.Length
}
foreach ($img in $images) { $bw.Write([byte[]]$img[1]) }
$bw.Flush(); $bw.Close(); $fs.Close()
Write-Host "Icon written: $outPath ($((Get-Item $outPath).Length) bytes)"

