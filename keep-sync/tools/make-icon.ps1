# KeepSync 아이콘 생성 (노란 둥근 사각형 + 흰색 K, PNG-in-ICO)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$sz = 256
$bmp = New-Object System.Drawing.Bitmap $sz, $sz
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAlias
$g.Clear([System.Drawing.Color]::Transparent)

# 둥근 사각형 배경
$radius = 56
$path = New-Object System.Drawing.Drawing2D.GraphicsPath
$path.AddArc(0, 0, $radius * 2, $radius * 2, 180, 90)
$path.AddArc($sz - $radius * 2, 0, $radius * 2, $radius * 2, 270, 90)
$path.AddArc($sz - $radius * 2, $sz - $radius * 2, $radius * 2, $radius * 2, 0, 90)
$path.AddArc(0, $sz - $radius * 2, $radius * 2, $radius * 2, 90, 90)
$path.CloseFigure()
$bg = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 26, 115, 232))
$g.FillPath($bg, $path)

# 흰색 K
$font = New-Object System.Drawing.Font('Segoe UI', 140, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
$fmt = New-Object System.Drawing.StringFormat
$fmt.Alignment = [System.Drawing.StringAlignment]::Center
$fmt.LineAlignment = [System.Drawing.StringAlignment]::Center
$rect = New-Object System.Drawing.RectangleF 0, -6, $sz, $sz
$fg = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
$g.DrawString('K', $font, $fg, $rect, $fmt)
$g.Dispose(); $font.Dispose(); $bg.Dispose(); $fg.Dispose(); $path.Dispose()

$ms = New-Object System.IO.MemoryStream
$bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
$png = $ms.ToArray(); $ms.Dispose()

# ICO 컨테이너 (PNG 페이로드 1개)
$ico = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $ico
$w.Write([uint16]0)          # reserved
$w.Write([uint16]1)          # type: icon
$w.Write([uint16]1)          # count
$w.Write([byte]0)            # width 256 -> 0
$w.Write([byte]0)            # height 256 -> 0
$w.Write([byte]0)            # color count
$w.Write([byte]0)            # reserved
$w.Write([uint16]1)          # planes
$w.Write([uint16]32)         # bit count
$w.Write([uint32]$png.Length)
$w.Write([uint32]22)         # data offset
$w.Write($png)
$w.Dispose(); $ico.Dispose()
[IO.File]::WriteAllBytes('C:\Users\zerow\AppData\Local\Temp\opencode\keep-sync\icon.ico', $ico.ToArray())
Write-Output "icon.ico written: $((Get-Item 'C:\Users\zerow\AppData\Local\Temp\opencode\keep-sync\icon.ico').Length) bytes"