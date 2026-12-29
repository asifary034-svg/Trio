using namespace System.Drawing
using namespace System.Drawing.Drawing2D
using namespace System.IO

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

# The 32-unit logo in UI.xaml sits inside a 40-unit square.
$art = [Bitmap]::new(1024, 1024)
$g = [Graphics]::FromImage($art)
$tile = [GraphicsPath]::new()
$brush = [SolidBrush]::new([ColorTranslator]::FromHtml('#14171B'))
try {
    $g.SmoothingMode = [SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [PixelOffsetMode]::Half
    $g.ScaleTransform($art.Width / 40, $art.Height / 40)
    $tile.AddArc(0, 0, 20, 20, 180, 90)
    $tile.AddArc(20, 0, 20, 20, 270, 90)
    $tile.AddArc(20, 20, 20, 20, 0, 90)
    $tile.AddArc(0, 20, 20, 20, 90, 90)
    $tile.CloseFigure()
    $g.FillPath($brush, $tile)
    $g.TranslateTransform(4, 4)
    foreach ($layer in @(@(22,'#488F84'), @(18,'#14171B'), @(16,'#78C5B6'), @(12,'#14171B'), @(10,'#A2F6DE'))) {
        $y, $fill = $layer
        $brush.Color = [ColorTranslator]::FromHtml($fill)
        $g.FillPolygon($brush, [Point[]]@(
            [Point]::new(1, $y), [Point]::new(16, ($y - 8)),
            [Point]::new(31, $y), [Point]::new(16, ($y + 8))
        ))
    }
} finally {
    $g.Dispose()
    $brush.Dispose()
    $tile.Dispose()
}

# ICO directory followed by 32-bit PNG frames. A zero dimension denotes 256.
$sizes = 16, 20, 24, 32, 40, 48, 64, 96, 128, 256
$ico = [MemoryStream]::new()
$writer = [BinaryWriter]::new($ico)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    foreach ($size in $sizes) {
        $frame = [Bitmap]::new($size, $size)
        $g = [Graphics]::FromImage($frame)
        try {
            $g.InterpolationMode = [InterpolationMode]::HighQualityBicubic
            $g.PixelOffsetMode = [PixelOffsetMode]::Half
            $g.DrawImage($art, 0, 0, $size, $size)
            $writer.Write([byte]($size % 256))
            $writer.Write([byte]($size % 256))
            $writer.Write([uint16]0)
            $writer.Write([uint16]1)
            $writer.Write([uint16]32)
            $entry = $ico.Position
            $ico.Position = $offset
            $frame.Save($ico, [Imaging.ImageFormat]::Png)
            $length = $ico.Position - $offset
            $ico.Position = $entry
            $writer.Write([uint32]$length)
            $writer.Write([uint32]$offset)
            $offset += $length
        } finally {
            $g.Dispose()
            $frame.Dispose()
        }
    }
    [File]::WriteAllBytes((Join-Path $PSScriptRoot 'Trio.ico'), $ico.ToArray())
} finally {
    $writer.Dispose()
    $ico.Dispose()
    $art.Dispose()
}
