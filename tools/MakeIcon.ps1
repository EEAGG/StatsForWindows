# Generate the scalable four-stroke Stats mark as a multi-resolution Windows icon.
Add-Type -AssemblyName System.Drawing
$sizes = @(16,20,24,32,40,48,64,128,256)
$images = foreach ($size in $sizes) {
    $bitmap = [Drawing.Bitmap]::new($size,$size)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = 'AntiAlias'
    $graphics.ScaleTransform(($size / 64.0), ($size / 64.0))
    $shape = [Drawing.Drawing2D.GraphicsPath]::new()
    $shape.AddArc(1,1,30,30,180,90)
    $shape.AddArc(33,1,30,30,270,90)
    $shape.AddArc(33,33,30,30,0,90)
    $shape.AddArc(1,33,30,30,90,90)
    $shape.CloseFigure()
    $fill = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(0,0,64,64),[Drawing.Color]::FromArgb(116,246,214),[Drawing.Color]::FromArgb(46,197,169),70.0)
    $graphics.FillPath($fill, $shape)
    $stroke = [Drawing.Pen]::new([Drawing.Color]::FromArgb(15,37,40),6.2)
    $stroke.StartCap = $stroke.EndCap = 'Round'
    $graphics.DrawLine($stroke,15,29,15,38)
    $graphics.DrawLine($stroke,26,17,26,47)
    $graphics.DrawLine($stroke,37,24,37,41)
    $graphics.DrawLine($stroke,48,20,48,32)
    $stream = [IO.MemoryStream]::new()
    $bitmap.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
    [pscustomobject]@{Size=$size; Bytes=$stream.ToArray()}
    $stroke.Dispose(); $shape.Dispose(); $fill.Dispose(); $graphics.Dispose(); $bitmap.Dispose(); $stream.Dispose()
}
$writer = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot '..\assets\Stats.ico')))
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Length)
    $pos = 6 + 16 * $sizes.Length
    foreach ($image in $images) {
        $writer.Write([byte]($image.Size % 256)); $writer.Write([byte]($image.Size % 256))
        $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([uint32]$image.Bytes.Length); $writer.Write([uint32]$pos)
        $pos += $image.Bytes.Length
    }
    foreach ($image in $images) { $writer.Write([byte[]]$image.Bytes) }
} finally { $writer.Dispose() }
