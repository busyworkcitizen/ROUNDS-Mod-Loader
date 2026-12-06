# Draws the app icon (a card with a plus on a blue tile) and writes:
#   src/RoundsModLoader/Assets/icon.png   window icon (256 px)
#   src/RoundsModLoader/Assets/icon.ico   Windows exe icon
#   build/mac/icon.icns                   Mac app icon
# Windows only (System.Drawing). The results are committed, so building doesn't need this.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent $PSScriptRoot

function New-Icon([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = $size / 256.0

    function RoundRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
        $p = New-Object System.Drawing.Drawing2D.GraphicsPath
        $d = 2 * $r
        $p.AddArc($x, $y, $d, $d, 180, 90)
        $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
        $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
        $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
        $p.CloseFigure()
        return $p
    }

    # Tile
    $tile = RoundRect (8 * $s) (8 * $s) (240 * $s) (240 * $s) (52 * $s)
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.PointF 0, 0), (New-Object System.Drawing.PointF $size, $size), ([System.Drawing.Color]::FromArgb(255, 46, 107, 214)), ([System.Drawing.Color]::FromArgb(255, 24, 44, 104))
    $g.FillPath($grad, $tile)

    # A card behind, tilted
    $g.TranslateTransform(128 * $s, 132 * $s)
    $g.RotateTransform(-12)
    $back = RoundRect (-58 * $s) (-80 * $s) (116 * $s) (160 * $s) (14 * $s)
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(110, 255, 255, 255))), $back)
    $g.ResetTransform()

    # The card in front
    $g.TranslateTransform(136 * $s, 128 * $s)
    $g.RotateTransform(6)
    $card = RoundRect (-58 * $s) (-80 * $s) (116 * $s) (160 * $s) (14 * $s)
    $g.FillPath([System.Drawing.Brushes]::White, $card)
    # Plus
    $orange = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 255, 138, 61))
    $g.FillPath($orange, (RoundRect (-12 * $s) (-42 * $s) (24 * $s) (84 * $s) (6 * $s)))
    $g.FillPath($orange, (RoundRect (-42 * $s) (-12 * $s) (84 * $s) (24 * $s) (6 * $s)))
    $g.ResetTransform()

    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return , $ms.ToArray()
}

$assets = Join-Path $root 'src\RoundsModLoader\Assets'
$mac = Join-Path $root 'build\mac'
New-Item -ItemType Directory -Force $assets, $mac | Out-Null

$png = @{}
foreach ($n in 16, 32, 48, 64, 128, 256, 512, 1024) { $png[$n] = New-Icon $n }
[IO.File]::WriteAllBytes((Join-Path $assets 'icon.png'), $png[256])

# .ico: a directory of PNG images (Windows Vista and later read PNG entries).
$sizes = 16, 32, 48, 64, 128, 256
$ico = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $ico
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
foreach ($n in $sizes) {
    $b = if ($n -ge 256) { 0 } else { $n }
    $w.Write([byte]$b); $w.Write([byte]$b); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$png[$n].Length); $w.Write([uint32]$offset)
    $offset += $png[$n].Length
}
foreach ($n in $sizes) { $w.Write($png[$n]) }
$w.Flush()
[IO.File]::WriteAllBytes((Join-Path $assets 'icon.ico'), $ico.ToArray())

# .icns: big-endian chunks of PNG images.
function BE([uint32]$v) { $b = [BitConverter]::GetBytes($v); [Array]::Reverse($b); return , $b }
$types = [ordered]@{ 'icp4' = 16; 'icp5' = 32; 'ic11' = 32; 'ic12' = 64; 'ic07' = 128; 'ic08' = 256; 'ic13' = 256; 'ic09' = 512; 'ic14' = 512; 'ic10' = 1024 }
$body = New-Object System.IO.MemoryStream
foreach ($t in $types.Keys) {
    $data = $png[$types[$t]]
    $body.Write([Text.Encoding]::ASCII.GetBytes($t), 0, 4)
    $len = BE ([uint32]($data.Length + 8)); $body.Write($len, 0, 4)
    $body.Write($data, 0, $data.Length)
}
$icns = New-Object System.IO.MemoryStream
$icns.Write([Text.Encoding]::ASCII.GetBytes('icns'), 0, 4)
$total = BE ([uint32]($body.Length + 8)); $icns.Write($total, 0, 4)
$bodyBytes = $body.ToArray(); $icns.Write($bodyBytes, 0, $bodyBytes.Length)
[IO.File]::WriteAllBytes((Join-Path $mac 'icon.icns'), $icns.ToArray())
'icons written'
