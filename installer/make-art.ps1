# Generuje grafiki kreatora instalatora (BMP) z ikony programu. Uruchamiane przez build-installer.ps1.
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $PSScriptRoot "art"
New-Item -ItemType Directory -Force $out | Out-Null
# app.ico zawiera obraz PNG 256x256: wyciągamy go wprost z pliku
$bytes = [System.IO.File]::ReadAllBytes((Join-Path $root "app.ico"))
$size = [BitConverter]::ToUInt32($bytes, 14); $off = [BitConverter]::ToUInt32($bytes, 18)
$ms = New-Object System.IO.MemoryStream($bytes, [int]$off, [int]$size)
$logo = New-Object System.Drawing.Bitmap($ms)

function New-Side([int]$w, [int]$h, [string]$file) {
    $bmp = New-Object System.Drawing.Bitmap($w, $h)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'; $g.InterpolationMode = 'HighQualityBicubic'
    $rect = New-Object System.Drawing.Rectangle(0, 0, $w, $h)
    $br = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(36, 32, 96), [System.Drawing.Color]::FromArgb(12, 120, 96), 70)
    $g.FillRectangle($br, $rect)
    $s = $w / 164.0
    $ls = [int](96 * $s)
    $g.DrawImage($logo, [int](($w - $ls) / 2), [int](40 * $s), $ls, $ls)
    $f1 = New-Object System.Drawing.Font("Segoe UI", [single](15 * $s), [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $f2 = New-Object System.Drawing.Font("Segoe UI", [single](10.5 * $s), [System.Drawing.FontStyle]::Italic, [System.Drawing.GraphicsUnit]::Pixel)
    $sf = New-Object System.Drawing.StringFormat; $sf.Alignment = 'Center'; $sf.LineAlignment = 'Near'
    $white = [System.Drawing.Brushes]::White
    $soft = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(205, 235, 245))
    $g.DrawString("MrPrompt Deck", $f1, $white, (New-Object System.Drawing.RectangleF(0, [single](150 * $s), $w, [single](30 * $s))), $sf)
    $g.DrawString("Centrum Otwartych`nInnowacji", $f2, $soft, (New-Object System.Drawing.RectangleF(0, [single](178 * $s), $w, [single](40 * $s))), $sf)
    $g.Dispose()
    $bmp.Save((Join-Path $out $file), [System.Drawing.Imaging.ImageFormat]::Bmp)
    $bmp.Dispose()
}
function New-Small([int]$n, [string]$file) {
    $bmp = New-Object System.Drawing.Bitmap($n, $n)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = 'HighQualityBicubic'; $g.Clear([System.Drawing.Color]::White)
    $g.DrawImage($logo, 2, 2, $n - 4, $n - 4)
    $g.Dispose()
    $bmp.Save((Join-Path $out $file), [System.Drawing.Imaging.ImageFormat]::Bmp)
    $bmp.Dispose()
}
New-Side 164 314 "side-164.bmp"
New-Side 246 471 "side-246.bmp"
New-Side 328 628 "side-328.bmp"
New-Small 55 "small-55.bmp"
New-Small 110 "small-110.bmp"
Write-Host "Grafiki instalatora: $out"
