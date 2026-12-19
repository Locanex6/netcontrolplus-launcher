# Gera netcontrolplus.ico (16 a 256 px) e netcontrolplus.png (512 px): quadrado arredondado escuro, "N" em turquesa e um "+".
param([string]$Saida = $PSScriptRoot)
Add-Type -AssemblyName System.Drawing
function Desenhar([int]$t) {
  $b = New-Object System.Drawing.Bitmap($t, $t, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb); $g = [System.Drawing.Graphics]::FromImage($b)
  $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $g.Clear([System.Drawing.Color]::Transparent)
  $s = $t / 256.0; $r = 56 * $s; $m = [Math]::Max(1, 8 * $s); $w = $t - 2 * $m
  $p = New-Object System.Drawing.Drawing2D.GraphicsPath; $d = 2 * $r
  $p.AddArc($m, $m, $d, $d, 180, 90); $p.AddArc($m + $w - $d, $m, $d, $d, 270, 90); $p.AddArc($m + $w - $d, $m + $w - $d, $d, $d, 0, 90); $p.AddArc($m, $m + $w - $d, $d, $d, 90, 90); $p.CloseFigure()
  $fundo = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.PointF(0, 0)), (New-Object System.Drawing.PointF($t, $t)), [System.Drawing.Color]::FromArgb(255, 22, 64, 72), [System.Drawing.Color]::FromArgb(255, 10, 26, 30))
  $g.FillPath($fundo, $p)
  $tur = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 43, 196, 196)); $bra = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 230, 241, 242))
  # "N": duas hastes e a diagonal
  $x0 = 58 * $s; $x1 = 166 * $s; $y0 = 62 * $s; $y1 = 194 * $s; $e = 30 * $s
  $g.FillRectangle($tur, $x0, $y0, $e, $y1 - $y0); $g.FillRectangle($tur, $x1 - $e, $y0, $e, $y1 - $y0)
  $diag = New-Object System.Drawing.Drawing2D.GraphicsPath; $diag.AddPolygon([System.Drawing.PointF[]]@((New-Object System.Drawing.PointF($x0, $y0)), (New-Object System.Drawing.PointF(($x0 + $e), $y0)), (New-Object System.Drawing.PointF($x1, $y1)), (New-Object System.Drawing.PointF(($x1 - $e), $y1)))); $g.FillPath($tur, $diag)
  # "+": no canto de cima, a direita
  $cx = 202 * $s; $cy = 82 * $s; $l = 40 * $s; $h = 13 * $s
  $g.FillRectangle($bra, $cx - $l / 2, $cy - $h / 2, $l, $h); $g.FillRectangle($bra, $cx - $h / 2, $cy - $l / 2, $h, $l)
  $g.Dispose(); return $b
}
$tamanhos = 16, 20, 24, 32, 40, 48, 64, 128, 256; $pngs = @()
foreach ($t in $tamanhos) { $b = Desenhar $t; $ms = New-Object System.IO.MemoryStream; $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $pngs += , $ms.ToArray(); $b.Dispose() }
$big = Desenhar 512; $big.Save((Join-Path $Saida 'netcontrolplus.png'), [System.Drawing.Imaging.ImageFormat]::Png); $big.Dispose()
$o = New-Object System.IO.MemoryStream; $w = New-Object System.IO.BinaryWriter($o)
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$tamanhos.Count); $off = 6 + 16 * $tamanhos.Count
for ($i = 0; $i -lt $tamanhos.Count; $i++) { $t = $tamanhos[$i]; $w.Write([byte]($t % 256)); $w.Write([byte]($t % 256)); $w.Write([byte]0); $w.Write([byte]0); $w.Write([UInt16]1); $w.Write([UInt16]32); $w.Write([UInt32]$pngs[$i].Length); $w.Write([UInt32]$off); $off += $pngs[$i].Length }
foreach ($x in $pngs) { $w.Write($x) }; $w.Flush(); [System.IO.File]::WriteAllBytes((Join-Path $Saida 'netcontrolplus.ico'), $o.ToArray()); 'icone gerado'
