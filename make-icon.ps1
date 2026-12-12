Add-Type -AssemblyName System.Drawing
$b = New-Object System.Drawing.Bitmap 256,256
$g = [System.Drawing.Graphics]::FromImage($b)
$g.SmoothingMode = 'AntiAlias'
$path = New-Object System.Drawing.Drawing2D.GraphicsPath
$r=56; $path.AddArc(8,8,$r,$r,180,90); $path.AddArc(248-$r,8,$r,$r,270,90); $path.AddArc(248-$r,248-$r,$r,$r,0,90); $path.AddArc(8,248-$r,$r,$r,90,90); $path.CloseFigure()
$br = New-Object System.Drawing.Drawing2D.LinearGradientBrush ([System.Drawing.Point]::new(0,0)),([System.Drawing.Point]::new(256,256)),([System.Drawing.Color]::FromArgb(255,99,102,241)),([System.Drawing.Color]::FromArgb(255,16,185,129))
$g.FillPath($br,$path)
$w = [System.Drawing.Brushes]::White
$k=0
foreach ($x in 52,108,164) { foreach ($y in 70,126) { $g.FillEllipse((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(235,255,255,255))),$x,$y,40,40) } }
$g.FillRectangle((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(200,255,255,255))),40,194,176,14)
$ms = New-Object System.IO.MemoryStream; $b.Save($ms,[System.Drawing.Imaging.ImageFormat]::Png); $png=$ms.ToArray()
$fs=[System.IO.File]::Create("$PSScriptRoot\app.ico"); $bw=New-Object System.IO.BinaryWriter $fs
$bw.Write([uint16]0);$bw.Write([uint16]1);$bw.Write([uint16]1)
$bw.Write([byte]0);$bw.Write([byte]0);$bw.Write([byte]0);$bw.Write([byte]0);$bw.Write([uint16]1);$bw.Write([uint16]32);$bw.Write([uint32]$png.Length);$bw.Write([uint32]22)
$bw.Write($png); $bw.Close()
