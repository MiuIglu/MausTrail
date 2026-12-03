# Creates MouseTrail.ico (mouse pointer with a rainbow trail) in several sizes
Add-Type -AssemblyName System.Drawing
$target = Join-Path $PSScriptRoot "MouseTrail.ico"
$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = @()

foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $k = $s / 256.0

    # Rainbow trail (dots at the bottom right)
    $colors = '#FF3B30', '#FF9500', '#FFCC00', '#34C759', '#007AFF', '#AF52DE'
    for ($i = 0; $i -lt 6; $i++) {
        $r = (34 - $i * 4) * $k
        $cx = (150 + $i * 18) * $k
        $cy = (160 + $i * 16) * $k
        $b = New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml($colors[$i]))
        $g.FillEllipse($b, [float]($cx - $r), [float]($cy - $r), [float](2 * $r), [float](2 * $r))
        $b.Dispose()
    }

    # Mouse pointer arrow
    $p = @(@(40,16), @(40,196), @(84,154), @(116,224), @(148,210), @(116,142), @(174,142)) | ForEach-Object {
        New-Object System.Drawing.PointF ([float]($_[0] * $k)), ([float]($_[1] * $k))
    }
    $g.FillPolygon([System.Drawing.Brushes]::White, $p)
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::Black), ([float][Math]::Max(1, 10 * $k))
    $pen.LineJoin = 'Round'
    $g.DrawPolygon($pen, $p)
    $pen.Dispose(); $g.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $pngs += , $ms.ToArray()
}

# Assemble the ICO file (PNG entries)
$fs = [System.IO.File]::Create($target)
$w = New-Object System.IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $d = $pngs[$i]
    $w.Write([byte]($s % 256)); $w.Write([byte]($s % 256))
    $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$d.Length); $w.Write([uint32]$offset)
    $offset += $d.Length
}
foreach ($d in $pngs) { $w.Write($d) }
$w.Close()
"Icon created: $target"

# The biggest size also as PNG for the Linux version
$png = Join-Path $PSScriptRoot "..\linux\mouse_trail.png"
[System.IO.File]::WriteAllBytes($png, $pngs[$pngs.Count - 1])
"PNG created: $png"
