# Creates BlackScreen.ico (a monitor with a black screen) and ..\linux\black_screen.png
Add-Type -AssemblyName System.Drawing
$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = @()
foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $k = $s / 256.0
    function New-Rect($x, $y, $w, $h) { New-Object System.Drawing.RectangleF ($x * $k), ($y * $k), ($w * $k), ($h * $k) }
    function New-RoundPath($r, $rad) {
        $p = New-Object System.Drawing.Drawing2D.GraphicsPath
        $d = $rad * 2 * $k
        $p.AddArc($r.X, $r.Y, $d, $d, 180, 90); $p.AddArc($r.Right - $d, $r.Y, $d, $d, 270, 90)
        $p.AddArc($r.Right - $d, $r.Bottom - $d, $d, $d, 0, 90); $p.AddArc($r.X, $r.Bottom - $d, $d, $d, 90, 90)
        $p.CloseFigure(); $p
    }
    # stand
    $stand = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(150, 155, 165))
    $g.FillRectangle($stand, (New-Rect 108 180 40 40))
    $g.FillPath($stand, (New-RoundPath (New-Rect 64 214 128 22) 8))
    # bezel
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(200, 205, 215))), (New-RoundPath (New-Rect 12 28 232 162) 18))
    # black screen
    $g.FillPath([System.Drawing.Brushes]::Black, (New-RoundPath (New-Rect 26 42 204 134) 8))
    # small shine
    $shine = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(45, 255, 255, 255))
    $pts = [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF (40 * $k), (56 * $k)), (New-Object System.Drawing.PointF (110 * $k), (56 * $k)), (New-Object System.Drawing.PointF (40 * $k), (126 * $k)))
    $g.FillPolygon($shine, $pts)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += , $ms.ToArray()
    $bmp.Dispose()
}
$ico = Join-Path $PSScriptRoot "BlackScreen.ico"
$fs = [System.IO.File]::Create($ico)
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
$png = Join-Path $PSScriptRoot "..\linux\black_screen.png"
[System.IO.File]::WriteAllBytes($png, $pngs[$pngs.Count - 1])
