$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$path=Join-Path $PSScriptRoot '../src/Desktop/Assets/EquityFlow.ico'
$file=[IO.BinaryWriter]::new([IO.File]::Create($path))
$sizes=16,24,32,48,64,128,256
$file.Write([uint16]0)
$file.Write([uint16]1)
$file.Write([uint16]$sizes.Count)
$offset=6+16*$sizes.Count
$images=@()
foreach($s in $sizes) {
 $bitmap=[Drawing.Bitmap]::new($s,$s)
 $g=[Drawing.Graphics]::FromImage($bitmap)
 $g.SmoothingMode='AntiAlias'
 $g.ScaleTransform($s/64,$s/64)
 $p=[Drawing.Drawing2D.GraphicsPath]::new()
 $p.AddArc(0,0,30,30,180,90)
 $p.AddArc(34,0,30,30,270,90)
 $p.AddArc(34,34,30,30,0,90)
 $p.AddArc(0,34,30,30,90,90)
 $p.CloseFigure()
 $g.FillPath([Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(37,99,235)),$p)
 foreach($poly in '13,15 43,15 35,23 13,23','13,29 29,29 21,37 13,37','13,43 25,43 43,25 37,24 53,12 52,32 48,29 26,51 13,51','35,51 43,43 52,43 52,51') {
 $points=[Drawing.Point[]]@($poly.Split(' ')|ForEach-Object { $pair=$_.Split(','); [Drawing.Point]::new($pair[0],$pair[1]) })
 $brush=if($poly.StartsWith('35')){[Drawing.Brushes]::LightSkyBlue}else{[Drawing.Brushes]::White}
 $g.FillPolygon($brush,$points)
 }
 $m=[IO.MemoryStream]::new()
 $bitmap.Save($m,[Drawing.Imaging.ImageFormat]::Png)
 $images+=,$m.ToArray()
 $file.Write([byte]($s%256));$file.Write([byte]($s%256));$file.Write([uint16]0);$file.Write([uint16]1);$file.Write([uint16]32)
 $file.Write([int]$m.Length);$file.Write([int]$offset)
 $offset+=$m.Length
 $bitmap.Dispose();$g.Dispose();$m.Dispose()
}
foreach ($data in $images){$file.Write([byte[]]$data)}
$file.Dispose()
