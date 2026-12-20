# Generates assets/app.ico (a gradient rounded square with an eye-off symbol).
# Requires Windows PowerShell 5.1 with System.Drawing. No third-party modules.
param(
    [string]$OutputPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'assets\app.ico')
)

Add-Type -AssemblyName System.Drawing

function New-RoundedRectPath([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-IconBitmap([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap($s, $s, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $margin = [single]($s * 0.035)
    $size = [single]($s - 2 * $margin)
    $radius = [single]($s * 0.22)
    $bgPath = New-RoundedRectPath $margin $margin $size $size $radius
    $rect = New-Object System.Drawing.RectangleF($margin, $margin, $size, $size)
    $gradient = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(255, 79, 70, 229), [System.Drawing.Color]::FromArgb(255, 124, 58, 237), 45.0)
    $g.FillPath($gradient, $bgPath)
    $gradient.Dispose()
    $bgPath.Dispose()

    # Eye silhouette.
    $eye = New-Object System.Drawing.Drawing2D.GraphicsPath
    $cx = [single]($s * 0.5)
    $cy = [single]($s * 0.5)
    $left = [single]($s * 0.17)
    $right = [single]($s * 0.83)
    $eye.AddBezier($left, $cy, [single]($s * 0.30), [single]($s * 0.25), [single]($s * 0.70), [single]($s * 0.25), $right, $cy)
    $eye.AddBezier($right, $cy, [single]($s * 0.70), [single]($s * 0.75), [single]($s * 0.30), [single]($s * 0.75), $left, $cy)
    $eye.CloseFigure()
    $white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    $g.FillPath($white, $eye)
    $eye.Dispose()

    # Pupil.
    $pupilColor = [System.Drawing.Color]::FromArgb(255, 49, 46, 129)
    $pupil = New-Object System.Drawing.SolidBrush($pupilColor)
    $pr = [single]($s * 0.115)
    $g.FillEllipse($pupil, [single]($cx - $pr), [single]($cy - $pr), [single]($pr * 2), [single]($pr * 2))
    $pupil.Dispose()
    if ($s -ge 24) {
        $glint = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(235, 255, 255, 255))
        $gr = [single]($s * 0.034)
        $g.FillEllipse($glint, [single]($cx - $pr * 0.45 - $gr), [single]($cy - $pr * 0.45 - $gr), [single]($gr * 2), [single]($gr * 2))
        $glint.Dispose()
    }

    # Diagonal slash, with a dark gap cut through the eye for contrast.
    $x1 = [single]($s * 0.215); $y1 = [single]($s * 0.815)
    $x2 = [single]($s * 0.785); $y2 = [single]($s * 0.185)
    $cutPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 67, 56, 202), [single]($s * 0.185))
    $cutPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $cutPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawLine($cutPen, $x1, $y1, $x2, $y2)
    $cutPen.Dispose()
    $slashPen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, [single]($s * 0.078))
    $slashPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $slashPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawLine($slashPen, $x1, $y1, $x2, $y2)
    $slashPen.Dispose()
    $white.Dispose()

    $g.Dispose()
    return $bmp
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$frames = @()
foreach ($size in $sizes) {
    $bmp = New-IconBitmap $size
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $frames += ,@($size, $ms.ToArray())
    $ms.Dispose()
    $bmp.Dispose()
}

$dir = Split-Path -Parent $OutputPath
if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
$fs = [System.IO.File]::Open($OutputPath, [System.IO.FileMode]::Create)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($frame in $frames) {
    $size = [int]$frame[0]
    $bytes = [byte[]]$frame[1]
    if ($size -ge 256) { $bw.Write([byte]0) } else { $bw.Write([byte]$size) }
    if ($size -ge 256) { $bw.Write([byte]0) } else { $bw.Write([byte]$size) }
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$bytes.Length)
    $bw.Write([uint32]$offset)
    $offset += $bytes.Length
}
foreach ($frame in $frames) {
    $bytes = [byte[]]$frame[1]
    $bw.Write($bytes)
}
$bw.Dispose()
$fs.Dispose()
Write-Host "Wrote $OutputPath ($($frames.Count) sizes)"
