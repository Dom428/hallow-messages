# Draws src\hallow.ico (the app icon): a speech bubble with three dots, in Hallow Messages' green on the Hallow dark tile.
# Run once; the .ico is committed.
Add-Type -AssemblyName System.Drawing
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
function RoundRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $p.AddArc($x, $y, 2 * $r, 2 * $r, 180, 90); $p.AddArc($x + $w - 2 * $r, $y, 2 * $r, 2 * $r, 270, 90)
    $p.AddArc($x + $w - 2 * $r, $y + $h - 2 * $r, 2 * $r, 2 * $r, 0, 90); $p.AddArc($x, $y + $h - 2 * $r, 2 * $r, 2 * $r, 90, 90); $p.CloseFigure(); $p
}
$pngs = foreach ($s in $sizes) {
    $b = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.Clear([Drawing.Color]::Transparent)
    $w = [single]($s - 1)
    $dark = [Drawing.Color]::FromArgb(0x21, 0x1B, 0x2A)
    $g.FillPath((New-Object Drawing.SolidBrush $dark), (RoundRect 0 0 $w $w ([single]($s * 0.22))))
    $green = [Drawing.Color]::FromArgb(0x5C, 0xC8, 0xA0); $paper = [Drawing.Color]::FromArgb(0x21, 0x1B, 0x2A)
    # the bubble, with a small tail at the bottom left
    $g.FillPath((New-Object Drawing.SolidBrush $green), (RoundRect ([single]($s * 0.16)) ([single]($s * 0.20)) ([single]($s * 0.68)) ([single]($s * 0.48)) ([single]($s * 0.14))))
    $tail = [Drawing.PointF[]]@((New-Object Drawing.PointF ([single]($s * 0.26)), ([single]($s * 0.62))), (New-Object Drawing.PointF ([single]($s * 0.22)), ([single]($s * 0.82))), (New-Object Drawing.PointF ([single]($s * 0.44)), ([single]($s * 0.66))))
    $g.FillPolygon((New-Object Drawing.SolidBrush $green), $tail)
    if ($s -ge 20) {
        $d = [single][Math]::Max(2, $s * 0.09); $y = [single]($s * 0.44 - $d / 2)
        foreach ($x in 0.34, 0.50, 0.66) { $g.FillEllipse((New-Object Drawing.SolidBrush $paper), [single]($s * $x - $d / 2), $y, $d, $d) }
    }
    $g.Dispose(); $ms = New-Object IO.MemoryStream; $b.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose(); , $ms.ToArray()
}
$out = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter $out
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$off = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $bw.Write([byte]($s % 256)); $bw.Write([byte]($s % 256)); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$off); $off += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
$dest = Join-Path $PSScriptRoot '..\src\hallow.ico'
[IO.File]::WriteAllBytes($dest, $out.ToArray())
"Wrote $dest"
